import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { endKey, type Circuit, type End, type Part } from '../model/circuit';
import { flopKind, INPUTS, type PartLibrary } from '../model/library';
import { Netlist } from '../model/nets';

/** The four quarters of a clock cycle. Registers change on the way into +. */
export const PHASES: readonly number[] = [LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS, LEVEL_ZERO];

/** What a reader makes of a wire: nobody or a fight counts as 0, because the machine's buses are pulled to 0. */
const seen = (level: number): number => (level > LEVEL_PLUS ? LEVEL_ZERO : level);

const toLevel = (trit: number): number => Math.max(-1, Math.min(1, Math.round(trit))) + 1;

/** Something that computes outputs from inputs. All numbers are nets, except in outs. */
interface Element {
  part: Part;
  inputs: number[];
  /** Index into the list of drivers. */
  outs: number[];
  evaluate: (levels: Uint8Array) => void;
}

interface Driver {
  net: number;
  level: number;
  key: string;
}

/** The trits inside a flip-flop: one in each of its two latches. */
interface Memory {
  master: number;
  slave: number;
}

interface Clock {
  part: Part;
  hz: number;
  phase: number;
  /** Time of its next step. */
  due: number;
}

/**
 * Computes a circuit of the bench. Signals travel in rounds: everything whose input changed answers in the next round,
 * until nothing changes any more. It knows no drawing and no browser.
 */
export class Simulator {
  readonly netlist: Netlist;
  /** Level code of every net, as in the protocol. */
  readonly levels: Uint8Array;
  /** Nets that did not come to rest when the circuit settled last. */
  unstable: ReadonlySet<number> = new Set();
  /** Seconds of simulated time. */
  time = 0;

  private readonly elements: Element[] = [];
  private readonly drivers: Driver[] = [];
  private readonly driversOf: number[][];
  private readonly readers: number[][];
  private readonly inputs = new Map<number, number>();
  private readonly elementOf = new Map<number, number>();
  private readonly memories = new Map<number, Memory>();
  private readonly clocks: Clock[] = [];
  private dirty = new Set<number>();

  /** @param before The simulator of the circuit before an edit: everything that is still there keeps its state. */
  constructor(
    readonly circuit: Circuit,
    readonly library: PartLibrary,
    before?: Simulator,
  ) {
    this.netlist = new Netlist(circuit, library);
    const count = this.netlist.nets.length;
    this.levels = new Uint8Array(count).fill(LEVEL_FLOATING);
    this.driversOf = Array.from({ length: count }, () => []);
    this.readers = Array.from({ length: count }, () => []);
    this.time = before?.time ?? 0;
    const oldLevels = new Map(before?.drivers.map((driver) => [driver.key, driver.level]));
    for (const part of circuit.parts) {
      this.add(part, before);
    }
    for (const driver of this.drivers) {
      driver.level = oldLevels.get(driver.key) ?? driver.level;
    }
    for (let net = 0; net < count; net++) {
      this.levels[net] = this.resolve(net);
    }
    this.elements.forEach((_, i) => this.dirty.add(i));
  }

  /** Has parts that remember, so its outputs depend on more than its inputs. */
  get remembers(): boolean {
    return this.memories.size > 0;
  }

  get hasClock(): boolean {
    return this.clocks.length > 0;
  }

  level(end: End): number {
    const net = this.netlist.at(end);
    return net < 0 ? LEVEL_FLOATING : this.levels[net]!;
  }

  /** The number on several pins T0, T1, ... or null while one of them floats or fights. */
  number(part: Part): number | null {
    let value = 0;
    for (const pin of this.library.shape(part).pins) {
      const level = this.level({ part: part.id, pin: pin.name });
      if (level > LEVEL_PLUS) {
        return null;
      }
      value += (level - 1) * 3 ** Number(pin.name.slice(1));
    }
    return value;
  }

  // -- Inputs and time ------------------------------------------------------------------------------------------------

  input(part: number): number {
    return this.inputs.get(part) ?? 0;
  }

  setInput(part: number, value: number): void {
    if (this.inputs.has(part) && this.inputs.get(part) !== value) {
      this.inputs.set(part, value);
      this.dirty.add(this.elementOf.get(part)!);
    }
  }

  phase(part: number): number {
    return this.clocks.find((clock) => clock.part.id === part)?.phase ?? 0;
  }

  setSpeed(part: number, hz: number): void {
    const clock = this.clocks.find((other) => other.part.id === part);
    if (clock && clock.hz !== hz) {
      clock.due = this.time + Math.min(1, Math.max(0, clock.due - this.time) * clock.hz * 4) / (hz * 4);
      clock.hz = hz;
    }
  }

  /** Goes to the next step of the clock that comes first. Returns the parts that stepped. */
  step(): Set<number> {
    const stepped = new Set<number>();
    const next = Math.min(...this.clocks.map((clock) => clock.due));
    if (!Number.isFinite(next)) {
      return stepped;
    }
    this.time = next;
    for (const clock of this.clocks) {
      if (clock.due <= next + 1e-9) {
        clock.phase = (clock.phase + 1) % 4;
        clock.due += 1 / (4 * clock.hz);
        this.dirty.add(this.elementOf.get(clock.part.id)!);
        stepped.add(clock.part.id);
      }
    }
    this.settle();
    return stepped;
  }

  /** One whole cycle of the slowest clock. */
  cycle(after?: () => void): void {
    const slowest = this.clocks.reduce<Clock | null>((best, clock) => (!best || clock.hz < best.hz ? clock : best), null);
    for (let steps = 0; slowest && steps < 4; ) {
      steps += this.step().has(slowest.part.id) ? 1 : 0;
      after?.();
    }
  }

  /** Lets time pass. Returns false when there was more to do than allowed, so the clocks could not keep their speed. */
  run(seconds: number, after?: (stepped: Set<number>) => void, most = 100_000): boolean {
    const end = this.time + seconds;
    for (let i = 0; i < most; i++) {
      if (!this.clocks.some((clock) => clock.due <= end + 1e-9)) {
        this.time = end;
        return true;
      }
      const stepped = this.step();
      after?.(stepped);
    }
    return false;
  }

  /** Everything as it was when the circuit was switched on. Switches stay where they are. */
  restart(): void {
    this.time = 0;
    for (const clock of this.clocks) {
      clock.phase = 0;
      clock.due = 1 / (4 * clock.hz);
    }
    for (const [part, memory] of this.memories) {
      const start = startOf(this.elements[this.elementOf.get(part)!]!.part.type);
      memory.master = start;
      memory.slave = start;
    }
    this.drivers.forEach((driver) => (driver.level = LEVEL_ZERO));
    this.levels.forEach((_, net) => (this.levels[net] = this.resolve(net)));
    this.elements.forEach((_, i) => this.dirty.add(i));
    this.settle();
  }

  /** The two trits inside a flip-flop. */
  memory(part: number): Readonly<Memory> | null {
    return this.memories.get(part) ?? null;
  }

  // -- Settling -------------------------------------------------------------------------------------------------------

  settle(): void {
    this.unstable = new Set();
    const limit = 40 + 4 * this.elements.length;
    for (let round = 0; round < limit; round++) {
      if (this.dirty.size === 0) {
        return;
      }
      const now = [...this.dirty];
      this.dirty = new Set();
      now.forEach((i) => this.elements[i]!.evaluate(this.levels));
      this.apply(now);
    }
    // Two equal gates that push each other back and forth would fall to one side in a real circuit, because no two
    // gates are equally fast. So from here on they act one after the other.
    const swinging = new Set<number>();
    for (let i = 0; i < 20 * limit; i++) {
      const first = this.dirty.values().next();
      if (first.done) {
        return;
      }
      this.dirty.delete(first.value);
      this.elements[first.value]!.evaluate(this.levels);
      const changed = this.apply([first.value]);
      if (i > 10 * limit) {
        changed.forEach((net) => swinging.add(net));
      }
    }
    this.unstable = swinging;
  }

  /** Passes the outputs of some elements on to their nets and wakes the readers of those that changed. */
  private apply(elements: readonly number[]): number[] {
    const nets = new Set<number>();
    for (const i of elements) {
      for (const out of this.elements[i]!.outs) {
        nets.add(this.drivers[out]!.net);
      }
    }
    const changed: number[] = [];
    for (const net of nets) {
      const level = this.resolve(net);
      if (level !== this.levels[net]) {
        this.levels[net] = level;
        changed.push(net);
        this.readers[net]!.forEach((reader) => this.dirty.add(reader));
      }
    }
    return changed;
  }

  private resolve(net: number): number {
    let result = LEVEL_FLOATING;
    for (const i of this.driversOf[net]!) {
      const { level } = this.drivers[i]!;
      if (level !== LEVEL_FLOATING) {
        result = result === LEVEL_FLOATING || result === level ? level : LEVEL_CONFLICT;
      }
    }
    return result;
  }

  // -- Building -------------------------------------------------------------------------------------------------------

  private add(part: Part, before: Simulator | undefined): void {
    const { pins } = this.library.shape(part);
    const nets = new Map(pins.map((pin) => [pin.name, this.netlist.at({ part: part.id, pin: pin.name })]));
    const outs = pins.filter((pin) => pin.direction === 'out').map((pin) => this.driver(part, pin.name, nets.get(pin.name)!));
    if (outs.length === 0) {
      return;
    }
    const inputs = pins.filter((pin) => pin.direction === 'in').map((pin) => nets.get(pin.name)!);
    const element: Element = { part, inputs, outs, evaluate: this.behaviour(part, nets, inputs, outs, before) };
    const index = this.elements.push(element) - 1;
    this.elementOf.set(part.id, index);
    inputs.forEach((net) => this.readers[net]!.push(index));
  }

  private driver(part: Part, pin: string, net: number): number {
    const index = this.drivers.push({ net, level: LEVEL_ZERO, key: endKey({ part: part.id, pin }) }) - 1;
    this.driversOf[net]!.push(index);
    return index;
  }

  private behaviour(part: Part, nets: ReadonlyMap<string, number>, inputs: readonly number[], outs: readonly number[], before: Simulator | undefined): (levels: Uint8Array) => void {
    const give = (level: number, out = 0): void => {
      this.drivers[outs[out]!]!.level = level;
    };
    if (INPUTS.has(part.type)) {
      this.inputs.set(part.id, before?.inputs.get(part.id) ?? part.value ?? (part.type === 'toggle' || part.type === 'button' ? -1 : 0));
      if (part.type === 'number') {
        return () => tritsOf(this.inputs.get(part.id)!, outs.length).forEach((trit, i) => give(trit + 1, i));
      }
      return () => give(toLevel(this.inputs.get(part.id)!));
    }
    if (part.type === 'frompin') {
      // Not one of INPUTS: neither the user nor the file sets it, but the computer.
      this.inputs.set(part.id, before?.inputs.get(part.id) ?? 0);
      return () => give(toLevel(this.inputs.get(part.id)!));
    }
    if (part.type === 'level') {
      return () => give(toLevel(part.value ?? 0));
    }
    if (part.type === 'clock') {
      const hz = part.hz ?? 1;
      const old = before?.clocks.find((clock) => clock.part.id === part.id);
      const clock: Clock = old ? { ...old, part } : { part, hz, phase: 0, due: this.time + 1 / (4 * hz) };
      this.clocks.push(clock);
      this.setSpeed(part.id, hz);
      return () => give(PHASES[clock.phase]!);
    }
    const cell = this.library.cell(part.type);
    if (cell?.kind === 'gate') {
      const table = cell.table!;
      return (levels) => {
        let index = 0;
        for (let i = inputs.length - 1; i >= 0; i--) {
          index = index * 3 + seen(levels[inputs[i]!]!);
        }
        give(table[index]!);
      };
    }
    if (cell?.kind === 'tristate') {
      const [enable, data] = [nets.get('EN')!, nets.get('A')!];
      return (levels) => give(levels[enable] === LEVEL_PLUS ? seen(levels[data]!) : LEVEL_FLOATING);
    }
    const kind = flopKind(part.type);
    if (kind) {
      return this.flop(part, kind, nets, before, give);
    }
    return () => give(LEVEL_FLOATING);
  }

  /** Two latches in a row: the first is open while the clock is -, the second while it is +. At 0 both are closed. */
  private flop(part: Part, kind: { reset: number | null }, nets: ReadonlyMap<string, number>, before: Simulator | undefined, give: (level: number) => void): (levels: Uint8Array) => void {
    const start = startOf(part.type);
    const memory: Memory = { ...(before?.memories.get(part.id) ?? { master: start, slave: start }) };
    this.memories.set(part.id, memory);
    const [clock, data, enable, reset] = [nets.get('CLK')!, nets.get('D')!, nets.get('EN'), nets.get('RST')];
    return (levels) => {
      const phase = levels[clock];
      if (phase === LEVEL_MINUS) {
        if (reset !== undefined && levels[reset] === LEVEL_PLUS) {
          memory.master = kind.reset! + 1;
        } else if (enable !== undefined && levels[enable] !== LEVEL_PLUS) {
          memory.master = memory.slave;
        } else {
          memory.master = seen(levels[data]!);
        }
      } else if (phase === LEVEL_PLUS) {
        memory.slave = memory.master;
      }
      give(memory.slave);
    };
  }
}

const startOf = (type: string): number => (flopKind(type)?.reset ?? 0) + 1;

/** Balanced ternary digits of a number, lowest first. */
export function tritsOf(value: number, width: number): number[] {
  const trits: number[] = [];
  for (let i = 0; i < width; i++) {
    const trit = ((((value % 3) + 4) % 3) - 1) as number;
    trits.push(trit);
    value = (value - trit) / 3;
  }
  return trits;
}
