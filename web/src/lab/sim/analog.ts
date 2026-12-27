import type { TransistorDto } from '../../net/protocol';

/**
 * Voltages inside one gate while an input changes. The process is that of the server's timing model (docs/hardware/timing.md):
 * a channel of 10 kiloohms, 4 femtofarads per gate electrode, 2 per channel end, 30 per reader outside with its wire.
 *
 * It is a simplified transistor. Its channel opens evenly over the first volt above the threshold and is a resistor beyond that. A
 * real one also saturates, couples its gate to its channel, and is never quite the same as its neighbour.
 *
 * A device also closes again when its own end is not far enough from the gate, so high thresholds in series let little through.
 * The server's table of delays comes from the same computation (VoltageSimulator.cs), but counts until the output is within
 * 2.5 V of its goal and also tries slow edges at the input. So it is never below the delay shown here, which ends half way.
 */
const OPEN = 1 / 10;
const GATE = 4;
const CHANNEL = 2;
const READER = 30;
const THRESHOLD = { low: 2.5, high: 7.5 } as const;
/** Volts above the threshold at which the channel is fully open. */
const OPENING = 1;
/** Picoseconds shown before the input begins to change. */
const BEFORE = 100;
const LONGEST = 150_000;
const SAMPLES = 480;
/** Volts per picosecond below which nothing happens any more. The slowest node has some 20 ns to go, so that is some hundredths of a volt. */
const SETTLED = 2e-6;

export interface Change {
  /** Levels at all inputs before the change, 0 to 2. */
  pins: Readonly<Record<string, number>>;
  /** The input that changes, and to which level. */
  pin: string;
  to: number;
  /** Time the input takes from one level to the other. */
  rampPs: number;
  /** Inputs of other gates at the output. */
  readers: number;
}

export interface Trace {
  /** Picoseconds; the input begins to change at 0. */
  times: number[];
  /** For each time the volts at every node. */
  volts: Float32Array[];
  /** From half of the change at the input to half of the change at the output. Null when the output stays. */
  delayPs: number | null;
  /** From a tenth to nine tenths of the change at the output. */
  edgePs: number | null;
  /** What the channels turn into heat. */
  heatFj: number;
}

export const voltsOf = (level: number): number => (level > 2 ? 0 : (level - 1) * 5);

/**
 * Every way one input can change between two settled states.
 * @param binary Inputs that are never at 0. A gate made for two levels has no answer to that.
 */
export function changesOf(cell: TransistorDto, binary: readonly string[] = []): { pins: Record<string, number>; pin: string; to: number }[] {
  const inputs = cell.nodes.filter((node) => node.kind === 'input');
  const states = cell.states.filter((state) => inputs.every((node) => state.levels[node.id] !== 1 || !binary.includes(node.name)));
  return states.flatMap((from) =>
    states.flatMap((to) => {
      const changed = inputs.filter((node) => from.levels[node.id] !== to.levels[node.id]);
      const pins = Object.fromEntries(inputs.map((node) => [node.name, from.levels[node.id]!]));
      return changed.length === 1 ? [{ pins, pin: changed[0]!.name, to: to.levels[changed[0]!.id]! }] : [];
    }),
  );
}

type Device = TransistorDto['devices'][number];

/** How far a channel is open, from 0 to 1. The end that the gate has to be away from is the lower one of an N, the higher one of a P device. */
function opening(device: Device, volts: ArrayLike<number>): number {
  const [gate, drain, source] = [volts[device.gate]!, volts[device.drain]!, volts[device.source]!];
  const over = (device.type === 'n' ? gate - Math.min(drain, source) : Math.max(drain, source) - gate) - THRESHOLD[device.threshold];
  return Math.min(1, Math.max(0, over / OPENING));
}

export function simulate(cell: TransistorDto, change: Change, stepPs = 2): Trace {
  const { nodes, devices } = cell;
  const input = nodes.find((node) => node.name === change.pin)!.id;
  const output = nodes.find((node) => node.kind === 'output')!.id;
  const free = nodes.filter((node) => node.kind !== 'rail' && node.kind !== 'input').map((node) => node.id);
  const farads = nodes.map(() => 0);
  for (const device of devices) {
    farads[device.gate]! += GATE;
    farads[device.drain]! += CHANNEL;
    farads[device.source]! += CHANNEL;
  }
  farads[output]! += READER * change.readers;

  const state = cell.states.find((other) => nodes.every((node) => node.kind !== 'input' || other.levels[node.id] === change.pins[node.name])) ?? cell.states[0]!;
  const volts = Float64Array.from(state.levels, voltsOf);
  const conductance = new Float64Array(nodes.length);
  const current = new Float64Array(nodes.length);
  /** One step in time. Returns the heat, and how far the fastest node moved. */
  const advance = (): { heat: number; moved: number } => {
    conductance.fill(0);
    current.fill(0);
    let heat = 0;
    for (const device of devices) {
      const open = OPEN * opening(device, volts);
      if (open > 0) {
        const { drain, source } = device;
        conductance[drain]! += open;
        conductance[source]! += open;
        current[drain]! += open * volts[source]!;
        current[source]! += open * volts[drain]!;
        heat += open * (volts[drain]! - volts[source]!) ** 2 * stepPs;
      }
    }
    let moved = 0;
    for (const id of free) {
      if (conductance[id]! > 0) {
        const goal = current[id]! / conductance[id]!;
        const by = (goal - volts[id]!) * (1 - Math.exp((-stepPs * conductance[id]!) / farads[id]!));
        volts[id]! += by;
        moved = Math.max(moved, Math.abs(by));
      }
    }
    return { heat, moved };
  };
  // Joints between closed channels keep whatever they were left with. A while with steady inputs lets them settle.
  for (let time = 0; time < 5000 && advance().moved > 1e-6; time += stepPs) {
    // Everything happens in the condition.
  }

  const [from, to] = [volts[input]!, voltsOf(change.to)];
  const times: number[] = [];
  const all: Float32Array[] = [];
  let heatFj = 0;
  for (let time = -BEFORE; time < LONGEST; time += stepPs) {
    times.push(time);
    all.push(Float32Array.from(volts));
    volts[input] = from + (to - from) * Math.min(1, Math.max(0, (time + stepPs) / change.rampPs));
    const { heat, moved } = advance();
    heatFj += heat;
    if (time > change.rampPs && moved < SETTLED * stepPs) {
      break;
    }
  }

  const [first, last] = [all[0]![output]!, all.at(-1)![output]!];
  /** The last time the output passes a share of its change. Before that it may swing back once. */
  const passes = (share: number): number => {
    const goal = first + (last - first) * share;
    const at = all.findLastIndex((now) => (last > first ? now[output]! < goal : now[output]! > goal));
    const [below, above] = [all[at]![output]!, all[at + 1]![output]!];
    return times[at]! + stepPs * ((goal - below) / (above - below));
  };
  const changes = Math.abs(last - first) > 1;
  // A curve on a screen needs no more points than this. The end is long and flat, so a tenth of the time after the last change is enough.
  const flat = all.findLastIndex((now) => now.some((v, id) => Math.abs(v - all.at(-1)![id]!) > 0.02));
  const end = Math.min(all.length, Math.max(1, Math.ceil((flat + 1) * 1.1)));
  const every = Math.max(1, Math.floor(end / SAMPLES));
  const kept = Array.from({ length: Math.ceil(end / every) }, (_, i) => i * every);
  if (kept.at(-1) !== end - 1) {
    kept.push(end - 1);
  }
  return {
    times: kept.map((i) => times[i]!),
    volts: kept.map((i) => all[i]!),
    delayPs: changes ? passes(0.5) - change.rampPs / 2 : null,
    edgePs: changes ? passes(0.9) - passes(0.1) : null,
    heatFj,
  };
}

/** One moment in the form in which the transistors are drawn: the nearest level of every node, then a flag per conducting device. */
export function momentAt({ nodes, devices }: TransistorDto, trace: Trace, index: number): Uint8Array {
  const volts = trace.volts[Math.min(trace.volts.length - 1, Math.max(0, index))]!;
  const moment = new Uint8Array(nodes.length + devices.length);
  nodes.forEach((node) => (moment[node.id] = Math.min(2, Math.max(0, Math.round(volts[node.id]! / 5) + 1))));
  devices.forEach((device) => (moment[nodes.length + device.id] = opening(device, volts) > 0.5 ? 1 : 0));
  return moment;
}
