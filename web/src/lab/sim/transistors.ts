import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_PLUS, LEVEL_ZERO, type TransistorDto } from '../../net/protocol';

const ROUNDS = 60;

/**
 * Levels of all nodes of a cell followed by one flag per conducting transistor, the form in which the explorer draws them.
 * For gates the server has listed every state. Cells with memory are worked out here from the rules of the transistors:
 * a high threshold needs two levels between gate and channel, a low one needs one.
 * @param pins Levels at the inputs, and for a bus driver also the level of the bus.
 * @param holds What a flip-flop holds, to begin with. Later the state before says it.
 */
export function inside(cell: TransistorDto, pins: Readonly<Record<string, number>>, holds: { master: number; slave: number } | null, before: Uint8Array | null): Uint8Array {
  const { nodes, devices, states } = cell;
  const read = (level: number | undefined): number => (level === undefined || level > LEVEL_PLUS ? LEVEL_ZERO : level);
  const inputs = nodes.filter((node) => node.kind === 'input');
  const result = new Uint8Array(nodes.length + devices.length);
  if (states.length > 0) {
    const state = states.find((other) => inputs.every((node) => other.levels[node.id] === read(pins[node.name]))) ?? states[0]!;
    result.set(state.levels);
    state.on.forEach((id) => (result[nodes.length + id] = 1));
    return result;
  }

  let levels = nodes.map((node) => node.level ?? (node.kind === 'input' ? read(pins[node.name]) : (before?.[node.id] ?? LEVEL_ZERO)));
  const fixed = new Set(nodes.filter((node) => node.kind === 'rail' || node.kind === 'input').map((node) => node.id));
  if (holds && !before) {
    // The loops are held at their trits until everything around them has settled, or they would forget them.
    const held: Record<string, number> = { Q: holds.slave, slave: 2 - holds.slave, 'slave back': 2 - holds.slave, master: holds.master, 'master back': holds.master };
    const loops = nodes.filter((node) => held[node.name] !== undefined);
    loops.forEach((node) => (levels[node.id] = held[node.name]!));
    levels = settle(cell, levels, new Set([...fixed, ...loops.map((node) => node.id)])).levels;
  }
  const settled = settle(cell, levels, fixed);
  result.set(settled.levels);
  devices.forEach((device) => (result[nodes.length + device.id] = conducts(device, settled.levels) ? 1 : 0));
  for (const node of nodes) {
    if (node.kind === 'output' && !settled.driven.has(node.id) && pins[node.name] !== undefined) {
      result[node.id] = pins[node.name] === LEVEL_CONFLICT ? LEVEL_CONFLICT : pins[node.name]! > LEVEL_PLUS ? LEVEL_FLOATING : pins[node.name]!;
    }
  }
  return result;
}

type Device = TransistorDto['devices'][number];

/** The channel passes this level completely. */
function passes(device: Device, gate: number, level: number): boolean {
  const needed = device.threshold === 'high' ? 2 : 1;
  return device.type === 'n' ? gate - level >= needed : level - gate >= needed;
}

const conducts = (device: Device, levels: readonly number[]): boolean => passes(device, levels[device.gate]!, levels[device.drain]!) || passes(device, levels[device.gate]!, levels[device.source]!);

function settle({ devices }: TransistorDto, start: readonly number[], fixed: ReadonlySet<number>): { levels: number[]; driven: Set<number> } {
  let levels = [...start];
  let driven = new Set<number>();
  for (let round = 0; round < ROUNDS; round++) {
    const next = [...levels];
    driven = new Set(fixed);
    const queue = [...fixed];
    while (queue.length > 0) {
      const node = queue.shift()!;
      for (const device of devices) {
        const other = device.drain === node ? device.source : device.source === node ? device.drain : -1;
        if (other >= 0 && !driven.has(other) && passes(device, levels[device.gate]!, next[node]!)) {
          driven.add(other);
          next[other] = next[node]!;
          queue.push(other);
        }
      }
    }
    if (next.every((level, i) => level === levels[i])) {
      break;
    }
    levels = next;
  }
  return { levels, driven };
}
