import { LEVEL_FLOATING, LEVEL_PLUS } from '../../net/protocol';
import { EMPTY, partOf, type Circuit, type Part } from '../model/circuit';
import { changePart, copyParts, moveParts, paste, removeItems, turnParts } from '../model/edit';
import type { CircuitFile } from '../model/file';
import { INPUTS, type PartLibrary } from '../model/library';
import { findProblems, type Problem } from '../sim/problems';
import { Simulator } from '../sim/simulator';
import { begin, change, redo, undo, type History } from './history';

/** What a wire did last, for its colour and the dots on it. */
export interface Live {
  level: number;
  /** When it changed, in page milliseconds. */
  changed: number;
  /** 1 when it rose, -1 when it fell. */
  rose: number;
}

export interface Selection {
  parts: ReadonlySet<number>;
  wires: ReadonlySet<number>;
}

const NOTHING: Selection = { parts: new Set(), wires: new Set() };

/** Columns that a probe remembers. */
export const TRACE = 82;
/** Shortest time between two updates of the panels while the clock runs. */
const CALM = 110;
const MOST_STEPS = 3000;

/** The bench: the open circuit with its history, what is selected, and the simulation that keeps running under it. */
export class Bench {
  history: History = begin(EMPTY);
  /** What is drawn while something is being pulled around. */
  preview: Circuit | null = null;
  sim: Simulator;
  selection: Selection = NOTHING;
  running = true;
  /** The clocks cannot keep their speed on this computer. */
  late = false;
  problems: Problem[] = [];
  file: Pick<CircuitFile, 'name' | 'exercise'> = { name: 'Untitled' };
  /** Counts changes worth saving. */
  changes = 0;
  readonly live = new Map<number, Live>();
  readonly traces = new Map<number, number[]>();
  /** Changes whenever the panels have something new to show. */
  version = 0;

  private readonly listeners = new Set<() => void>();
  private readonly painters = new Set<() => void>();
  private lastCall = 0;
  private waiting = false;
  private clipboard: Circuit | null = null;
  private pastes = 0;

  constructor(readonly library: PartLibrary) {
    this.sim = new Simulator(EMPTY, library);
  }

  get circuit(): Circuit {
    return this.history.now;
  }

  get shown(): Circuit {
    return this.preview ?? this.history.now;
  }

  // -- Listening ------------------------------------------------------------------------------------------------------

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  readonly getVersion = (): number => this.version;

  onPaint(painter: () => void): () => void {
    this.painters.add(painter);
    return () => this.painters.delete(painter);
  }

  paint(): void {
    this.painters.forEach((painter) => painter());
  }

  private tell(): void {
    this.lastCall = performance.now();
    this.version++;
    this.paint();
    this.listeners.forEach((listener) => listener());
  }

  /** For changes that follow each other quickly. The last one always gets through. */
  private tellCalmly(): void {
    this.paint();
    const wait = this.lastCall + CALM - performance.now();
    if (wait <= 0) {
      this.tell();
    } else if (!this.waiting) {
      this.waiting = true;
      setTimeout(() => {
        this.waiting = false;
        this.tell();
      }, wait);
    }
  }

  // -- Circuits -------------------------------------------------------------------------------------------------------

  open(file: CircuitFile): void {
    this.history = begin(file.circuit);
    this.file = { name: file.name, ...(file.exercise && { exercise: file.exercise }) };
    this.preview = null;
    this.selection = NOTHING;
    this.changes = 0;
    this.running = true;
    this.live.clear();
    this.traces.clear();
    this.sim = new Simulator(file.circuit, this.library);
    this.sim.settle();
    this.record();
    this.observe(false);
    this.tell();
  }

  rename(name: string): void {
    this.file = { ...this.file, name };
    this.changes++;
    this.tell();
  }

  /** The circuit with its switches as they stand now. */
  packed(): Circuit {
    let changed = false;
    const parts = this.circuit.parts.map((part) => {
      const value = INPUTS.has(part.type) && part.type !== 'button' ? this.sim.input(part.id) : part.value;
      changed ||= value !== part.value;
      return value === part.value ? part : { ...part, value };
    });
    return changed ? { ...this.circuit, parts } : this.circuit;
  }

  /** Takes over a new version of the circuit. Undo brings the old one back. */
  edit(next: Circuit, tag: string | null = null): void {
    this.preview = null;
    if (next === this.circuit) {
      this.tell();
      return;
    }
    this.history = change({ ...this.history, now: this.packed() }, next, tag);
    this.changed();
  }

  undo(): void {
    this.travel(undo({ ...this.history, now: this.packed() }));
  }

  redo(): void {
    this.travel(redo({ ...this.history, now: this.packed() }));
  }

  private travel(history: History): void {
    this.preview = null;
    if (history.now !== this.history.now && (history.past.length !== this.history.past.length || history.future.length !== this.history.future.length)) {
      this.history = history;
      this.changed();
    }
  }

  private changed(): void {
    const parts = new Set(this.circuit.parts.map((part) => part.id));
    const wires = new Set(this.circuit.wires.map((wire) => wire.id));
    this.selection = {
      parts: new Set([...this.selection.parts].filter((id) => parts.has(id))),
      wires: new Set([...this.selection.wires].filter((id) => wires.has(id))),
    };
    this.sim = new Simulator(this.circuit, this.library, this.sim);
    this.sim.settle();
    this.changes++;
    this.observe(true);
    this.tell();
  }

  show(preview: Circuit | null): void {
    this.preview = preview;
    this.paint();
  }

  // -- Selection and tools --------------------------------------------------------------------------------------------

  select(parts: Iterable<number>, wires: Iterable<number> = []): void {
    this.selection = { parts: new Set(parts), wires: new Set(wires) };
    // What is pushed or adjusted from here on is a step of its own.
    this.history = { ...this.history, tag: null };
    this.tell();
  }

  selectAll(): void {
    this.select(this.circuit.parts.map((part) => part.id), this.circuit.wires.map((wire) => wire.id));
  }

  /** The part that the details are about, if exactly one is selected. */
  get chosen(): Part | null {
    const real = this.circuit.parts.filter((part) => this.selection.parts.has(part.id) && part.type !== 'joint');
    return real.length === 1 ? real[0]! : null;
  }

  remove(): void {
    const { parts, wires } = this.selection;
    if (parts.size + wires.size > 0) {
      this.edit(removeItems(this.circuit, this.library, parts, wires));
    }
  }

  push(dx: number, dy: number): void {
    const { parts } = this.selection;
    if (parts.size > 0) {
      this.edit(moveParts(this.circuit, this.library, parts, dx, dy), `push:${[...parts].join()}`);
    }
  }

  turn(how: 'turn' | 'mirror'): void {
    if (this.selection.parts.size > 0) {
      this.edit(turnParts(this.circuit, this.library, this.selection.parts, how));
    }
  }

  copy(): boolean {
    const piece = copyParts(this.packed(), this.library, this.selection.parts);
    if (piece.parts.length === 0) {
      return false;
    }
    this.clipboard = piece;
    this.pastes = 0;
    return true;
  }

  get canPaste(): boolean {
    return this.clipboard !== null;
  }

  paste(): void {
    if (this.clipboard) {
      this.pastes++;
      const { circuit, added } = paste(this.circuit, this.library, this.clipboard, 30 * this.pastes, 30 * this.pastes);
      this.edit(circuit);
      this.select(added);
    }
  }

  duplicate(): void {
    const before = this.clipboard;
    if (this.copy()) {
      this.paste();
      this.clipboard = before;
    }
  }

  alter(id: number, what: Partial<Omit<Part, 'id'>>, tag: string | null = null): void {
    this.edit(changePart(this.circuit, this.library, id, what), tag);
  }

  // -- Operation ------------------------------------------------------------------------------------------------------

  setInput(part: number, value: number): void {
    if (this.sim.input(part) === value) {
      return;
    }
    this.sim.setInput(part, value);
    this.sim.settle();
    this.changes += partOf(this.circuit, part)?.type === 'button' ? 0 : 1;
    this.after();
  }

  /** Sets several switches at once, by name or by the number of the part. */
  setInputs(values: Readonly<Record<string, number>> | ReadonlyMap<number, number>): void {
    for (const part of this.circuit.parts) {
      const value = values instanceof Map ? (values.get(part.id) as number | undefined) : (values as Readonly<Record<string, number>>)[part.name];
      if (value !== undefined && INPUTS.has(part.type)) {
        this.sim.setInput(part.id, value);
        this.changes++;
      }
    }
    this.sim.settle();
    this.after();
  }

  /** What the computer has on its pins. It is not part of the circuit, so there is nothing to save. */
  setPins(level: (contact: number) => number): void {
    let changed = false;
    for (const part of this.circuit.parts) {
      if (part.type === 'frompin' && this.sim.input(part.id) !== level(part.value ?? 0)) {
        this.sim.setInput(part.id, level(part.value ?? 0));
        changed = true;
      }
    }
    if (changed) {
      this.sim.settle();
      this.record();
      this.observe(true);
      this.tellCalmly();
    }
  }

  setRunning(running: boolean): void {
    this.running = running;
    this.late = false;
    this.tell();
  }

  step(): void {
    this.running = false;
    this.sim.step();
    this.after();
  }

  cycle(): void {
    this.running = false;
    this.sim.cycle(() => this.record());
    this.observe(true);
    this.tell();
  }

  restart(): void {
    this.sim.restart();
    this.traces.clear();
    this.after();
  }

  /** Lets the clocks run on. Called once per frame while they do. */
  tick(seconds: number): void {
    const before = this.sim.time;
    let stepped = false;
    const inTime = this.sim.run(
      Math.min(0.1, seconds),
      () => {
        stepped = true;
        this.record();
      },
      MOST_STEPS,
    );
    this.late = !inTime && this.sim.time > before;
    if (stepped) {
      this.observe(true);
      this.tellCalmly();
    }
  }

  get moving(): boolean {
    return this.running && this.sim.hasClock;
  }

  /** 1 while changes are slow enough to follow, 0 when they blur. */
  get pace(): number {
    if (!this.moving) {
      return 1;
    }
    const steps = 4 * Math.max(...this.circuit.parts.map((part) => (part.type === 'clock' ? (part.hz ?? 1) : 0)));
    return Math.max(0, Math.min(1, 1 - (steps - 6) / 30));
  }

  private after(): void {
    this.record();
    this.observe(true);
    this.tell();
  }

  /** Adds a column to every probe. */
  private record(): void {
    for (const part of this.circuit.parts) {
      if (part.type === 'probe') {
        const trace = this.traces.get(part.id) ?? [];
        trace.push(this.sim.level({ part: part.id, pin: 'A' }));
        if (trace.length > TRACE) {
          trace.shift();
        }
        this.traces.set(part.id, trace);
      }
    }
  }

  /** Notes which wires changed since the last look. */
  private observe(animate: boolean): void {
    const now = performance.now();
    const { netlist, levels } = this.sim;
    const ids = new Set<number>();
    for (const wire of this.circuit.wires) {
      ids.add(wire.id);
      const level = levels[netlist.ofWire(wire.id)] ?? LEVEL_FLOATING;
      const live = this.live.get(wire.id);
      if (!live) {
        this.live.set(wire.id, { level, changed: -1e9, rose: 0 });
      } else if (live.level !== level) {
        const height = (l: number): number => (l > LEVEL_PLUS ? 1 : l);
        live.rose = Math.sign(height(level) - height(live.level));
        live.changed = animate && live.rose !== 0 ? now : -1e9;
        live.level = level;
      }
    }
    for (const id of this.live.keys()) {
      if (!ids.has(id)) {
        this.live.delete(id);
      }
    }
    this.problems = findProblems(this.sim);
  }
}
