import type { Side } from './types';

/** A pin, or any other point where a wire has to arrive. */
export interface Anchor {
  x: number;
  y: number;
  side: Side;
  /** Which trits of the net arrive here. */
  first: number;
  trits: number;
  drives: boolean;
}

export interface LatticeNet {
  id: number;
  anchors: Anchor[];
}

/** From what was connected before to the new pin. */
export interface Lane {
  net: number;
  first: number;
  trits: number;
  points: number[];
}

interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

const OUT: Record<Side, [number, number]> = { W: [-1, 0], E: [1, 0], N: [0, -1], S: [0, 1] };

/** Distance between the lines that wires may follow, besides the lines through the pins. */
const STEP = 14;
/** Free space between wires, and between a wire and a part. */
const GAP = 3.6;
const WALL = 7;
/** The way out of a pin that is kept free for its own wire. */
const PORCH = 30;
const BEND = 46;
/** Price of a crossing, unless the drawing asks for another one. */
export const CROSS = 14;
/** Price of each step along another wire, paid only where there is no other way. */
const SQUEEZE = 260;
/** What a place where two wires could not agree costs more after each round. */
const WEAR = 90;
/** Wires keep this much away from the end of another one, too, or both would look like one wire. */
const TIP = 3;
/** Free space between the edges of two wires below which they are taken for one. */
const BLUR = 1.4;
/** How far a bus goes in one piece when all its readers take only a part of it. */
const STUB = 42;
/** So much of that piece for each wire that branches off, when there are many. */
const BRANCH = 8;
/** Above 1 the search heads for its goal; the ways get hardly longer and it needs a fraction of the time. */
const EAGER = 1.25;

/** Drawn thickness of a wire in units, as in the renderer. */
const thick = (trits: number): number => (trits === 1 ? 1.3 : 2.4 + Math.min(trits, 27) * 0.14);

/**
 * Finds ways for wires among parts whose places are given. Wires follow the lines of a lattice that has a line through
 * every pin, keep apart from each other, and prefer few turns and few crossings.
 */
export class Lattice {
  private readonly xs: number[];
  private readonly ys: number[];
  /** Where flat and upright wires must not go. */
  private readonly walls: [Uint8Array, Uint8Array];
  /** How many wires keep a place for themselves: against thin and against thick newcomers, flat and upright. */
  private readonly users: [Uint16Array, Uint16Array][];
  /** What a place costs on top because wires could not agree about it before. */
  private readonly worn: [Float32Array, Float32Array];
  /** All that a net keeps for itself: the ways out of its pins and its wires. */
  private readonly kept = new Map<number, Lane[]>();
  /** Wires that were found here, in contrast to ready-made ones. */
  private readonly found = new Set<Lane>();
  private readonly cost: Float64Array;
  private readonly from: Int32Array;
  private readonly goal: Uint8Array;
  /** The search in which a price was set, and in which it became final. */
  private readonly seen: Int32Array;
  private readonly done: Int32Array;
  private round = 0;
  private readonly queue = new Heap();
  readonly lanes: Lane[] = [];
  /** Pins to which no way was found. */
  readonly unreached: { net: number; x: number; y: number }[] = [];

  constructor(
    readonly w: number,
    readonly h: number,
    parts: readonly Rect[],
    nets: readonly LatticeNet[],
    /** Lines that there have to be, and stretches from left to right where wires crowd, which get twice as many. */
    lines: { xs: readonly number[]; ys: readonly number[]; crowded?: readonly (readonly [number, number])[] } = { xs: [], ys: [] },
    private readonly crossing = CROSS,
  ) {
    const anchors = nets.flatMap((n) => n.anchors);
    this.xs = grid(w, [...lines.xs, ...anchors.map((a) => a.x)], lines.crowded);
    this.ys = grid(h, [...lines.ys, ...anchors.map((a) => a.y)]);
    const size = this.xs.length * this.ys.length;
    this.walls = [new Uint8Array(size), new Uint8Array(size)];
    this.users = [
      [new Uint16Array(size), new Uint16Array(size)],
      [new Uint16Array(size), new Uint16Array(size)],
    ];
    this.worn = [new Float32Array(size), new Float32Array(size)];
    this.cost = new Float64Array(size * 2);
    this.seen = new Int32Array(size * 2);
    this.done = new Int32Array(size * 2);
    this.from = new Int32Array(size * 2);
    this.goal = new Uint8Array(size * 2);
    for (const p of parts) {
      this.eachIn(p.x + 0.02, p.y - WALL, p.x + p.w - 0.02, p.y + p.h + WALL, (cell) => (this.walls[0][cell] = 1));
      this.eachIn(p.x - WALL, p.y + 0.02, p.x + p.w + WALL, p.y + p.h - 0.02, (cell) => (this.walls[1][cell] = 1));
    }
    for (const net of nets) {
      for (const a of net.anchors) {
        const [dx, dy] = OUT[a.side];
        this.keep({ net: net.id, first: a.first, trits: a.trits, points: [a.x, a.y, a.x + dx * PORCH, a.y + dy * PORCH] });
      }
    }
  }

  /** Adds a ready-made wire. Those of a bundle belong to several nets, so they get a number of their own. */
  lay(lane: Lane): void {
    this.lanes.push(lane);
    this.keep(lane);
  }

  /** Joins all pins of a net, or those that are not yet on one of the given wires. */
  connect(net: LatticeNet, onto: readonly Lane[] = []): void {
    const open = [...net.anchors];
    const own: Lane[] = [...onto];
    const driver = open.findIndex((a) => a.drives);
    let start = own.length === 0 ? open.splice(Math.max(0, driver), 1)[0]! : null;
    this.lifted(net.id, (mine) => {
      let stub: Lane | null = null;
      if (start && open.length > 1 && open.every((a) => a.trits < start!.trits)) {
        // The bus leaves its pin in one piece, then the parts branch off. Otherwise they would all lie on each other there.
        const [dx, dy] = OUT[start.side];
        const long = Math.max(STUB, open.length * BRANCH);
        stub = { net: net.id, first: start.first, trits: start.trits, points: [start.x, start.y, start.x + dx * long, start.y + dy * long] };
        own.push(stub);
        mine.push(stub);
        this.lanes.push(stub);
        this.found.add(stub);
        start = null;
      }
      while (open.length > 0) {
        const next = this.takeNearest(open, start, own);
        const covering = own.filter((l) => l.first <= next.first && l.first + l.trits >= next.first + next.trits);
        // Another slice of the same bus starts at the driver again.
        const points = this.among(mine, next, () => this.search(next, covering, start));
        if (points) {
          const part = covering.length === 0 && start && start.trits < next.trits ? start : next;
          const lane = { net: net.id, first: part.first, trits: part.trits, points: next.drives ? points : turned(points) };
          own.push(lane);
          mine.push(lane);
          this.lanes.push(lane);
          this.found.add(lane);
        } else {
          this.unreached.push({ net: net.id, x: next.x, y: next.y });
        }
      }
      if (stub) {
        cutBack(stub, own);
      }
    });
  }

  /** One more wire of a net, from a given point to the nearest of some wires. */
  link(from: Anchor, net: number, onto: readonly Lane[]): Lane | null {
    let lane: Lane | null = null;
    this.lifted(net, (mine) => {
      const points = this.among(mine, from, () => this.search(from, onto, null));
      if (points) {
        lane = { net, first: from.first, trits: from.trits, points };
        mine.push(lane);
        this.lanes.push(lane);
        this.found.add(lane);
      }
    });
    return lane;
  }

  /** Takes back the wires that were found for a net. Ready-made ones and the ways out of its pins stay. */
  remove(net: number): void {
    const mine = this.kept.get(net) ?? [];
    const gone = new Set(mine.filter((lane) => this.found.has(lane)));
    gone.forEach((lane) => {
      this.use(lane, -1);
      this.found.delete(lane);
    });
    this.kept.set(net, mine.filter((lane) => !gone.has(lane)));
    this.lanes.splice(0, this.lanes.length, ...this.lanes.filter((lane) => !gone.has(lane)));
  }

  /**
   * Tells which nets have a wire that lies on another one or touches it, and makes those places dearer for everyone.
   * `kin` tells which wires may do so because one carries trits of the other, such as a bundle and what leaves it.
   */
  quarrels(kin: (a: Lane, b: Lane) => boolean): Set<number> {
    const pieces = this.lanes.flatMap((lane) => straights(lane).map((piece) => ({ ...piece, lane })));
    pieces.sort((a, b) => a.line - b.line);
    const bad = new Set<number>();
    const blame = (lane: Lane): void => {
      if (this.found.has(lane)) {
        bad.add(lane.net);
      }
    };
    pieces.forEach((a, i) => {
      for (let k = i + 1; k < pieces.length && pieces[k]!.line - a.line < thick(27) + BLUR; k++) {
        const b = pieces[k]!;
        if (!blurred(a, b) || kin(a.lane, b.lane)) {
          continue;
        }
        blame(a.lane);
        blame(b.lane);
        const [low, high] = [Math.max(a.from, b.from), Math.min(a.to, b.to)].sort((v, w) => v - w) as [number, number];
        const [first, last] = [a.line - blur(a, b), b.line + blur(a, b)];
        const worn = this.worn[a.flat ? 0 : 1];
        const wear = (cell: number): void => void (worn[cell] = worn[cell]! + WEAR);
        if (a.flat) {
          this.eachIn(low - TIP, first, high + TIP, last, wear);
        } else {
          this.eachIn(first, low - TIP, last, high + TIP, wear);
        }
      }
    });
    return bad;
  }

  /** Whether a wire that was found for this net lies on another one or touches it now. */
  clashes(net: number, kin: (a: Lane, b: Lane) => boolean): boolean {
    const mine = (this.kept.get(net) ?? []).filter((lane) => this.found.has(lane));
    return mine.some((a) => {
      const pieces = straights(a);
      return this.lanes.some((b) => a !== b && !kin(a, b) && straights(b).some((q) => pieces.some((p) => blurred(p, q))));
    });
  }

  /** Does something for a net while nothing of its own is in its way. */
  private lifted(net: number, work: (mine: Lane[]) => void): void {
    let mine = this.kept.get(net);
    if (!mine) {
      mine = [];
      this.kept.set(net, mine);
    }
    mine.forEach((lane) => this.use(lane, -1));
    work(mine);
    mine.forEach((lane) => this.use(lane, 1));
  }

  /** Other trits of the same bus are in the way like any other net. */
  private among<T>(mine: readonly Lane[], next: Anchor, search: () => T): T {
    const others = mine.filter((lane) => lane.first >= next.first + next.trits || next.first >= lane.first + lane.trits);
    others.forEach((lane) => this.use(lane, 1));
    const result = search();
    others.forEach((lane) => this.use(lane, -1));
    return result;
  }

  private keep(lane: Lane): void {
    this.kept.set(lane.net, [...(this.kept.get(lane.net) ?? []), lane]);
    this.use(lane, 1);
  }

  private takeNearest(open: Anchor[], start: Anchor | null, own: readonly Lane[]): Anchor {
    let best = 0;
    let least = Infinity;
    open.forEach((a, i) => {
      // Wide pins first, so that narrow ones find the whole bus.
      const far = Math.min(start ? Math.abs(a.x - start.x) + Math.abs(a.y - start.y) : Infinity, ...own.map((l) => distance(l.points, a.x, a.y))) - a.trits * 1e5;
      if (far < least) {
        least = far;
        best = i;
      }
    });
    return open.splice(best, 1)[0]!;
  }

  private search(start: Anchor, targets: readonly Lane[], pin: Anchor | null): number[] | null {
    const { xs, ys, cost, from, goal, crossing } = this;
    const cols = xs.length;
    const users = this.users[start.trits === 1 ? 0 : 1]!;
    const { seen } = this;
    // A new number makes all prices of the search before worthless, which is much quicker than wiping them.
    const round = ++this.round;
    goal.fill(0);
    const box = { x1: Infinity, y1: Infinity, x2: -Infinity, y2: -Infinity };
    const mark = (cell: number, way: number): void => {
      goal[cell * 2 + way] = 1;
      const [x, y] = [xs[cell % cols]!, ys[Math.floor(cell / cols)]!];
      box.x1 = Math.min(box.x1, x);
      box.x2 = Math.max(box.x2, x);
      box.y1 = Math.min(box.y1, y);
      box.y2 = Math.max(box.y2, y);
    };
    if (pin) {
      mark(this.cell(pin.x, pin.y), pin.side === 'W' || pin.side === 'E' ? 0 : 1);
    }
    for (const lane of targets) {
      const p = lane.points;
      for (let i = 2; i < p.length; i += 2) {
        const flat = near(p[i - 1]!, p[i + 1]!);
        this.eachIn(Math.min(p[i - 2]!, p[i]!) - 0.01, Math.min(p[i - 1]!, p[i + 1]!) - 0.01, Math.max(p[i - 2]!, p[i]!) + 0.01, Math.max(p[i - 1]!, p[i + 1]!) + 0.01, (cell) => {
          // Arrives at a right angle, away from the walls where the pins are.
          if (this.walls[flat ? 0 : 1][cell] === 0) {
            mark(cell, flat ? 1 : 0);
          }
        });
      }
    }
    const [dx, dy] = OUT[start.side];
    const first = this.cell(start.x, start.y);
    const begin = first * 2 + (dx !== 0 ? 0 : 1);
    const queue = this.queue;
    queue.clear();
    cost[begin] = 0;
    seen[begin] = round;
    from[begin] = -1;
    queue.push(0, begin);
    for (;;) {
      const state = queue.pop();
      if (state < 0) {
        return null;
      }
      const cell = state >> 1;
      const way = (state & 1) as 0 | 1;
      if (this.done[state] === round) {
        continue;
      }
      this.done[state] = round;
      const paid = cost[state]!;
      if (goal[state] === 1 && cell !== first) {
        return this.wayBack(state);
      }
      const cx = cell % cols;
      const cy = (cell - cx) / cols;
      for (let turn = 0; turn < 2; turn++) {
        if (turn !== way && cell === first) {
          continue;
        }
        for (let sign = -1; sign <= 1; sign += 2) {
          if (cell === first && sign !== (turn === 0 ? dx : dy)) {
            continue;
          }
          const nx = turn === 0 ? cx + sign : cx;
          const ny = turn === 0 ? cy : cy + sign;
          if (nx < 0 || ny < 0 || nx >= cols || ny >= ys.length) {
            continue;
          }
          const next = ny * cols + nx;
          const to = next * 2 + turn;
          // Also right behind its pin a wire keeps its distance from the part.
          if (this.walls[turn as 0 | 1][next] === 1 && goal[to] !== 1) {
            continue;
          }
          const along = turn as 0 | 1;
          const price =
            paid +
            Math.abs(turn === 0 ? xs[nx]! - xs[cx]! : ys[ny]! - ys[cy]!) +
            // A corner on a wire that goes the new way would look like a branch of it.
            (turn === way ? 0 : BEND + (users[along][cell]! > 0 ? SQUEEZE : 0)) +
            (users[along][next]! > 0 ? SQUEEZE : 0) +
            this.worn[along][next]! +
            (users[turn === 0 ? 1 : 0][next]! > 0 ? crossing : 0);
          if (seen[to] !== round || price < cost[to]!) {
            seen[to] = round;
            cost[to] = price;
            from[to] = state;
            const [x, y] = [xs[nx]!, ys[ny]!];
            const [ax, ay] = [Math.max(0, box.x1 - x, x - box.x2), Math.max(0, box.y1 - y, y - box.y2)];
            queue.push(price + (ax + ay) * EAGER + ((turn === 0 ? ay : ax) > 0 ? BEND : 0), to);
          }
        }
      }
    }
  }

  private wayBack(state: number): number[] {
    const points: number[] = [];
    for (let s = state; s >= 0; s = this.from[s]!) {
      const cell = s >> 1;
      const [x, y] = [this.xs[cell % this.xs.length]!, this.ys[Math.floor(cell / this.xs.length)]!];
      const n = points.length;
      if (n >= 2 && near(points[n - 2]!, x) && near(points[n - 1]!, y)) {
        continue;
      }
      if (n >= 4 && ((near(points[n - 4]!, x) && near(points[n - 2]!, x)) || (near(points[n - 3]!, y) && near(points[n - 1]!, y)))) {
        points.length = n - 2;
      }
      points.push(x, y);
    }
    return turned(points);
  }

  /** Notes that a wire runs somewhere, with the space that others have to leave, or takes that note back. */
  private use(lane: Lane, by: 1 | -1): void {
    for (const { flat, line, from, to, trits } of straights(lane)) {
      this.users.forEach(([flats, uprights], kind) => {
        const apart = (thick(trits) + thick(kind === 0 ? 1 : 18)) / 2 + GAP;
        const list = flat ? flats : uprights;
        const mark = (cell: number): void => void (list[cell] = list[cell]! + by);
        if (flat) {
          this.eachIn(from - TIP, line - apart, to + TIP, line + apart, mark);
        } else {
          this.eachIn(line - apart, from - TIP, line + apart, to + TIP, mark);
        }
      });
    }
  }

  private eachIn(x1: number, y1: number, x2: number, y2: number, visit: (cell: number) => void): void {
    const cols = this.xs.length;
    const left = lowest(this.xs, x1);
    for (let row = lowest(this.ys, y1); row < this.ys.length && this.ys[row]! <= y2; row++) {
      for (let col = left; col < cols && this.xs[col]! <= x2; col++) {
        visit(row * cols + col);
      }
    }
  }

  private cell(x: number, y: number): number {
    return lowest(this.ys, y - 0.01) * this.xs.length + lowest(this.xs, x - 0.01);
  }
}

const near = (a: number, b: number): boolean => Math.abs(a - b) < 0.01;

/** A straight piece of a wire: the line it lies on, and from where to where. */
interface Piece {
  flat: boolean;
  line: number;
  from: number;
  to: number;
  trits: number;
}

function straights({ points: p, trits }: Lane): Piece[] {
  const pieces: Piece[] = [];
  for (let i = 2; i < p.length; i += 2) {
    const flat = near(p[i - 1]!, p[i + 1]!);
    const [a, b] = flat ? [p[i - 2]!, p[i]!] : [p[i - 1]!, p[i + 1]!];
    pieces.push({ flat, line: flat ? p[i - 1]! : p[i - 2]!, from: Math.min(a, b), to: Math.max(a, b), trits });
  }
  return pieces;
}

/** Distance between the middles of two wires below which they are taken for one. */
const blur = (a: Piece, b: Piece): number => (thick(a.trits) + thick(b.trits)) / 2 + BLUR;

/** Whether two pieces lie so close side by side, or one so close behind the end of the other, that they look like one. */
const blurred = (a: Piece, b: Piece): boolean => a.flat === b.flat && Math.abs(a.line - b.line) < blur(a, b) && Math.min(a.to, b.to) - Math.max(a.from, b.from) >= -TIP;

/** Shortens a straight wire that starts at a pin to where the last of its branches leaves it. */
function cutBack(stub: Lane, others: readonly Lane[]): void {
  const [x, y] = stub.points as [number, number, number, number];
  const far = (p: readonly [number, number]): number => Math.abs(p[0] - x) + Math.abs(p[1] - y);
  const ends = others.filter((l) => l !== stub).flatMap(({ points: p }): [number, number][] => [[p[0]!, p[1]!], [p.at(-2)!, p.at(-1)!]]);
  const last = ends.filter(([u, v]) => distance(stub.points, u, v) < 0.01).reduce((best, end) => (far(end) > far(best) ? end : best), [x, y] as [number, number]);
  stub.points.splice(2, 2, ...last);
}

/** All lines in one direction: evenly spaced ones, twice as many where it is crowded, and exactly those that are asked for. */
function grid(length: number, wanted: readonly number[], crowded: readonly (readonly [number, number])[] = []): number[] {
  const lines = [...wanted].filter((v) => v >= 0 && v <= length).sort((a, b) => a - b).filter((v, i, all) => i === 0 || v - all[i - 1]! > 0.01);
  const fixed = lines.length;
  for (let i = 1; (i * STEP) / 2 < length; i++) {
    const v = (i * STEP) / 2;
    const dense = crowded.some(([from, to]) => v >= from && v <= to);
    const apart = dense ? STEP / 6 : STEP / 3;
    const at = lowest(lines, v, fixed);
    if ((dense || i % 2 === 0) && !(at < fixed && lines[at]! - v < apart) && !(at > 0 && v - lines[at - 1]! < apart)) {
      lines.push(v);
    }
  }
  return lines.sort((a, b) => a - b);
}

/** Index of the first value that is not below v. */
function lowest(sorted: readonly number[], v: number, end = sorted.length): number {
  let [low, high] = [0, end];
  while (low < high) {
    const middle = (low + high) >> 1;
    if (sorted[middle]! < v) {
      low = middle + 1;
    } else {
      high = middle;
    }
  }
  return low;
}

function distance(p: readonly number[], x: number, y: number): number {
  let best = Infinity;
  for (let i = 2; i < p.length; i += 2) {
    const dx = Math.max(0, Math.min(p[i - 2]!, p[i]!) - x, x - Math.max(p[i - 2]!, p[i]!));
    const dy = Math.max(0, Math.min(p[i - 1]!, p[i + 1]!) - y, y - Math.max(p[i - 1]!, p[i + 1]!));
    best = Math.min(best, dx + dy);
  }
  return best;
}

export function turned(points: readonly number[]): number[] {
  const result: number[] = [];
  for (let i = points.length - 2; i >= 0; i -= 2) {
    result.push(points[i]!, points[i + 1]!);
  }
  return result;
}

/** Smallest price first. */
class Heap {
  private readonly prices: number[] = [];
  private readonly values: number[] = [];

  clear(): void {
    this.prices.length = 0;
    this.values.length = 0;
  }

  push(price: number, value: number): void {
    const { prices, values } = this;
    let i = prices.length;
    prices.push(price);
    values.push(value);
    while (i > 0) {
      const up = (i - 1) >> 1;
      if (prices[up]! <= price) {
        break;
      }
      prices[i] = prices[up]!;
      values[i] = values[up]!;
      i = up;
    }
    prices[i] = price;
    values[i] = value;
  }

  pop(): number {
    const { prices, values } = this;
    if (prices.length === 0) {
      return -1;
    }
    const top = values[0]!;
    const price = prices.pop()!;
    const value = values.pop()!;
    const n = prices.length;
    if (n > 0) {
      let i = 0;
      for (;;) {
        let down = 2 * i + 1;
        if (down >= n) {
          break;
        }
        if (down + 1 < n && prices[down + 1]! < prices[down]!) {
          down++;
        }
        if (prices[down]! >= price) {
          break;
        }
        prices[i] = prices[down]!;
        values[i] = values[down]!;
        i = down;
      }
      prices[i] = price;
      values[i] = value;
    }
    return top;
  }
}
