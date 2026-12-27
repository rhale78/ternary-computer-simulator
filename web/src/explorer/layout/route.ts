import type { Side } from './types';

/** Where a trace meets a pin: position, the way out, and the trits of the net it carries. */
export interface Terminal {
  x: number;
  y: number;
  side: Side;
  first: number;
  count: number;
}

export interface RouteNet {
  id: number;
  terminals: Terminal[];
}

export interface Trace {
  net: number;
  first: number;
  count: number;
  /** From what was connected before to the new pin. */
  points: number[];
}

interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** Distance between the lines that traces may follow. Pins lie on such lines. */
export const GRID = 4;
/** Free space between two traces, and between a trace and a part. */
const CLEAR = 2.6;

const BEND = 12;
/** Price of running over another trace, paid only where there is no other way. */
const SQUEEZE = 400;

/**
 * Two-layer board router: horizontal pieces lie on one layer, vertical pieces on the other, so traces may cross but
 * never run on top of each other. Nets are routed one after the other, each connection along its cheapest way.
 */
export function route(
  width: number,
  height: number,
  pitch: number,
  nets: readonly RouteNet[],
  parts: readonly Rect[],
  /** Ready-made first traces of some nets. Ends that lead nowhere are cut back to the last branch. */
  trunks: readonly Trace[] = [],
): { wires: Trace[]; dots: number[]; failed: number[] } {
  const router = new Router(width, height, pitch, parts, nets);
  router.wires.push(...trunks.map((t) => ({ ...t, points: [...t.points] })));
  const byId = new Map(nets.map((n) => [n.id, n]));
  const connect = (list: readonly RouteNet[]): RouteNet[] => list.filter((net) => router.connect(net) !== 'clean');
  let bad = connect(nets);
  // Nets that found no free way are taken up again together with those in their way, this time first.
  for (let round = 0; round < ROUNDS && bad.length > 0; round++) {
    const rivals = new Set(bad.flatMap((net) => router.rivals(net.id)));
    const others = [...rivals].map((id) => byId.get(id)!).filter((net) => !bad.includes(net) && net.terminals.every((t) => t.count === 1));
    [...bad, ...others].forEach((net) => router.remove(net.id, trunks.length));
    bad = connect([...bad, ...others]);
  }
  const failed = bad.filter((net) => router.rivals(net.id).length > 0 || !router.complete(net)).map((net) => net.id);
  router.trim(trunks.length, nets);
  return { wires: router.wires, dots: router.junctions(), failed };
}

const ROUNDS = 6;

class Router {
  readonly wires: Trace[] = [];

  private readonly cols: number;
  private readonly rows: number;
  /** One array per direction, flat first: 1 where a trace of the present width must not go, 2 where it would squeeze. */
  private readonly closed: [Uint8Array, Uint8Array];
  private readonly cost: Int32Array;
  private readonly from: Int32Array;
  private readonly goal: Uint8Array;
  private readonly queue = new Buckets();
  /** The latest trace runs over another one somewhere. */
  private squeezed = false;

  constructor(
    width: number,
    height: number,
    private readonly pitch: number,
    private readonly parts: readonly Rect[],
    private readonly nets: readonly RouteNet[],
  ) {
    this.cols = Math.floor(width / GRID) + 1;
    this.rows = Math.floor(height / GRID) + 1;
    const size = this.cols * this.rows;
    this.closed = [new Uint8Array(size), new Uint8Array(size)];
    this.cost = new Int32Array(size * 2);
    this.from = new Int32Array(size * 2);
    this.goal = new Uint8Array(size * 2);
  }

  /** Grows a tree: the widest pin first, then always the widest and nearest of the others. */
  connect(net: RouteNet): 'clean' | 'squeezed' | 'open' {
    const open = [...net.terminals].sort((a, b) => b.count - a.count);
    if (open.length < 2) {
      return 'clean';
    }
    const own = this.wires.filter((w) => w.net === net.id);
    const joined = own.length === 0 ? [open.shift()!] : open.filter((t) => own.some((w) => atEnd(w.points, t.x, t.y)));
    joined.forEach((t) => open.includes(t) && open.splice(open.indexOf(t), 1));
    let result: 'clean' | 'squeezed' | 'open' = 'clean';
    while (open.length > 0) {
      const widest = open.filter((t) => t.count === open[0]!.count);
      const next = widest.reduce((best, t) => (gap(t, joined, own) < gap(best, joined, own) ? t : best));
      open.splice(open.indexOf(next), 1);
      const trace = this.search(net.id, next, joined, own);
      if (trace) {
        own.push(trace);
        this.wires.push(trace);
        result = this.squeezed && result === 'clean' ? 'squeezed' : result;
      } else {
        result = 'open';
      }
      joined.push(next);
    }
    return result;
  }

  complete(net: RouteNet): boolean {
    const own = this.wires.filter((w) => w.net === net.id);
    return net.terminals.length < 2 || net.terminals.every((t) => own.some((w) => atEnd(w.points, t.x, t.y)));
  }

  /** Other nets whose traces touch those of this net on the same layer. */
  rivals(net: number): number[] {
    const found = new Set<number>();
    for (const a of this.wires.filter((w) => w.net === net)) {
      for (const b of this.wires) {
        if (b.net !== net && !found.has(b.net) && overlap(a.points, b.points, ((a.count + b.count) * this.pitch) / 2)) {
          found.add(b.net);
        }
      }
    }
    return [...found];
  }

  /** Takes a net off the board, except for its trunks. */
  remove(net: number, trunks: number): void {
    const keep = this.wires.filter((w, i) => i < trunks || w.net !== net);
    this.wires.splice(0, this.wires.length, ...keep);
  }

  /** Where a trace begins or ends on another trace of its net: trace, x, y. */
  junctions(): number[] {
    const dots: number[] = [];
    this.wires.forEach((wire, index) => {
      const p = wire.points;
      for (const [x, y] of [[p[0]!, p[1]!], [p.at(-2)!, p.at(-1)!]] as const) {
        if (this.wires.some((w) => w !== wire && w.net === wire.net && on(w.points, x, y) && !atEnd(w.points, x, y))) {
          dots.push(index, x, y);
        }
      }
    });
    return dots;
  }

  /** Cuts the open ends of the trunks back to their last branch. */
  trim(trunks: number, nets: readonly RouteNet[]): void {
    for (let index = 0; index < trunks; index++) {
      const trunk = this.wires[index]!;
      const others = this.wires.filter((w) => w !== trunk && w.net === trunk.net);
      const pins = nets.find((n) => n.id === trunk.net)!.terminals;
      for (let end = 0; end < 2; end++) {
        const p = trunk.points;
        const [x, y] = [p.at(-2)!, p.at(-1)!];
        if (!others.some((w) => on(w.points, x, y)) && !pins.some((t) => t.x === x && t.y === y)) {
          const taps = others.flatMap((w): [number, number][] => [[w.points[0]!, w.points[1]!], [w.points.at(-2)!, w.points.at(-1)!]]);
          cutBack(p, taps);
        }
        trunk.points = turnAround(p);
      }
    }
  }

  private search(net: number, start: Terminal, joined: readonly Terminal[], own: readonly Trace[]): Trace | null {
    const half = (start.count * this.pitch) / 2;
    this.prepare(net, half);
    const targets = this.mark(start, joined, own, half);
    if (targets === null) {
      return null;
    }
    const { cols, cost, from, goal, queue } = this;
    cost.fill(0x7fffffff);
    queue.clear();
    const first = this.index(start.x, start.y);
    const [dx, dy] = OUT[start.side];
    const begin = first * 2 + (dx !== 0 ? 0 : 1);
    cost[begin] = 0;
    from[begin] = -1;
    queue.push(0, begin);
    const guess = (cell: number): number => {
      const x = cell % cols;
      const y = (cell - x) / cols;
      return Math.max(0, targets.left - x, x - targets.right) + Math.max(0, targets.top - y, y - targets.bottom);
    };
    const bend = BEND + Math.round(half / GRID);
    for (;;) {
      const state = queue.pop();
      if (state < 0) {
        return null;
      }
      const cell = state >> 1;
      const way = state & 1;
      const paid = cost[state]!;
      if (goal[state] === 1 && cell !== first) {
        this.squeezed = paid >= SQUEEZE;
        return this.finish(net, start, state);
      }
      for (let turn = 0; turn < 2; turn++) {
        // A trace may only turn after it has left the pin.
        if (turn !== way && cell === first) {
          continue;
        }
        const blocked = this.closed[turn as 0 | 1];
        for (let sign = -1; sign <= 1; sign += 2) {
          if (cell === first && sign !== (turn === 0 ? dx : dy)) {
            continue;
          }
          const x = cell % cols;
          if (turn === 0 && (sign < 0 ? x === 0 : x === cols - 1)) {
            continue;
          }
          const next = turn === 0 ? cell + sign : cell + sign * cols;
          if (next < 0 || next >= cols * this.rows || blocked[next] === 1) {
            continue;
          }
          const price = paid + 1 + (turn === way ? 0 : bend) + (blocked[next] === 2 ? SQUEEZE : 0);
          const to = next * 2 + turn;
          if (price < cost[to]!) {
            cost[to] = price;
            from[to] = state;
            queue.push(price + guess(next), to);
          }
        }
      }
    }
  }

  private finish(net: number, start: Terminal, state: number): Trace {
    const cells: number[] = [];
    for (let s = state; s >= 0; s = this.from[s]!) {
      if (cells.at(-1) !== s >> 1) {
        cells.push(s >> 1);
      }
    }
    const points: number[] = [];
    cells.forEach((cell, i) => {
      const straight = i > 0 && i < cells.length - 1 && cells[i + 1]! - cell === cell - cells[i - 1]!;
      if (!straight) {
        points.push((cell % this.cols) * GRID, Math.floor(cell / this.cols) * GRID);
      }
    });
    return { net, first: start.first, count: start.count, points };
  }

  /** Marks where the search may end: at the only pin so far, or on a trace that carries the wanted trits. */
  private mark(start: Terminal, joined: readonly Terminal[], own: readonly Trace[], half: number): { left: number; right: number; top: number; bottom: number } | null {
    this.goal.fill(0);
    const box = { left: Infinity, right: -Infinity, top: Infinity, bottom: -Infinity };
    const add = (cell: number, way: number): void => {
      this.goal[cell * 2 + way] = 1;
      const x = cell % this.cols;
      const y = Math.floor(cell / this.cols);
      box.left = Math.min(box.left, x);
      box.right = Math.max(box.right, x);
      box.top = Math.min(box.top, y);
      box.bottom = Math.max(box.bottom, y);
    };
    const covers = (t: { first: number; count: number }): boolean => t.first <= start.first && t.first + t.count >= start.first + start.count;
    if (own.length === 0) {
      for (const t of joined) {
        add(this.index(t.x, t.y), t.side === 'W' || t.side === 'E' ? 0 : 1);
        // The pin itself lies next to its part; let the trace reach it.
        this.clear(t);
      }
    }
    for (const trace of own.filter(covers)) {
      const p = trace.points;
      const reach = (trace.count * this.pitch) / 2;
      for (const room of [half + reach + CLEAR, half + reach, 0]) {
        let found = false;
        for (let i = 2; i < p.length; i += 2) {
          const flat = p[i - 1] === p[i + 1];
          const a = Math.min(p[flat ? i - 2 : i - 1]!, p[flat ? i : i + 1]!) + Math.max(GRID, room);
          const b = Math.max(p[flat ? i - 2 : i - 1]!, p[flat ? i : i + 1]!) - Math.max(GRID, room);
          for (let v = Math.ceil(a / GRID) * GRID; v <= b; v += GRID) {
            add(flat ? this.index(v, p[i - 1]!) : this.index(p[i - 2]!, v), flat ? 1 : 0);
            found = true;
          }
        }
        if (found) {
          break;
        }
      }
    }
    return box.left <= box.right ? box : null;
  }

  /** Works out where a trace of this width may run. */
  private prepare(net: number, half: number): void {
    for (const way of [0, 1] as const) {
      this.closed[way].fill(0);
    }
    for (const wire of this.wires) {
      const reach = (wire.count * this.pitch) / 2;
      const p = wire.points;
      for (let i = 2; i < p.length; i += 2) {
        const flat = p[i - 1] === p[i + 1];
        const [x1, x2] = [Math.min(p[i - 2]!, p[i]!), Math.max(p[i - 2]!, p[i]!)];
        const [y1, y2] = [Math.min(p[i - 1]!, p[i + 1]!), Math.max(p[i - 1]!, p[i + 1]!)];
        const apart = reach + half + CLEAR;
        // Branches of one net may leave a trunk on both sides at the same height.
        const beyond = wire.net === net ? -1 : apart;
        if (flat) {
          this.paint(this.closed[0], x1 - beyond, y1 - apart, x2 + beyond, y1 + apart, 2);
        } else {
          this.paint(this.closed[1], x1 - apart, y1 - beyond, x1 + apart, y2 + beyond, 2);
        }
      }
    }
    // The way out of every pin stays free, also of those that are not connected yet.
    for (const other of this.nets) {
      for (const t of other.id === net ? [] : other.terminals) {
        const [dx, dy] = OUT[t.side];
        const apart = (t.count * this.pitch) / 2 + half + CLEAR;
        const [x, y] = [t.x + dx * GRID, t.y + dy * GRID];
        if (dx !== 0) {
          this.paint(this.closed[0], Math.min(t.x, x) - half, y - apart, Math.max(t.x, x) + half, y + apart, 2);
        } else {
          this.paint(this.closed[1], x - apart, Math.min(t.y, y) - half, x + apart, Math.max(t.y, y) + half, 2);
        }
      }
    }
    for (const part of this.parts) {
      this.paint(this.closed[0], part.x - 1, part.y - half - CLEAR, part.x + part.w + 1, part.y + part.h + half + CLEAR, 1);
      this.paint(this.closed[1], part.x - half - CLEAR, part.y - 1, part.x + part.w + half + CLEAR, part.y + part.h + 1, 1);
    }
  }

  private clear(t: Terminal): void {
    const [dx, dy] = OUT[t.side];
    const way = dx !== 0 ? 0 : 1;
    const cell = this.index(t.x, t.y);
    this.closed[way][cell] = 0;
    this.closed[way][cell + dx + dy * this.cols] = 0;
  }

  private paint(into: Uint8Array, x1: number, y1: number, x2: number, y2: number, value: number): void {
    const left = Math.max(0, Math.floor(x1 / GRID) + 1);
    const right = Math.min(this.cols - 1, Math.ceil(x2 / GRID) - 1);
    const top = Math.max(0, Math.floor(y1 / GRID) + 1);
    const bottom = Math.min(this.rows - 1, Math.ceil(y2 / GRID) - 1);
    for (let y = top; y <= bottom && left <= right; y++) {
      into.fill(value, y * this.cols + left, y * this.cols + right + 1);
    }
  }

  private index(x: number, y: number): number {
    return Math.round(y / GRID) * this.cols + Math.round(x / GRID);
  }
}

/** Whether two lines run along each other closer than allowed. Lines that cross do not count. */
function overlap(a: number[], b: number[], apart: number): boolean {
  for (let i = 2; i < a.length; i += 2) {
    const flat = a[i - 1] === a[i + 1];
    for (let k = 2; k < b.length; k += 2) {
      if (flat !== (b[k - 1] === b[k + 1])) {
        continue;
      }
      const [along, across] = flat ? [0, 1] : [1, 0];
      const close = Math.abs(a[i + across]! - b[k + across]!) < apart;
      const [a1, a2, b1, b2] = [a[i - 2 + along]!, a[i + along]!, b[k - 2 + along]!, b[k + along]!];
      if (close && Math.min(a1, a2) < Math.max(b1, b2) && Math.min(b1, b2) < Math.max(a1, a2)) {
        return true;
      }
    }
  }
  return false;
}

/** Shortens a line at its end until it ends at one of the points. */
function cutBack(p: number[], taps: readonly [number, number][]): void {
  while (p.length >= 4) {
    const [x1, y1, x2, y2] = p.slice(-4) as [number, number, number, number];
    const here = taps.filter(([x, y]) => on([x1, y1, x2, y2], x, y)).sort((a, b) => away(b, x1, y1) - away(a, x1, y1));
    if (here.length > 0) {
      p.splice(-2, 2, ...here[0]!);
      return;
    }
    if (p.length === 4) {
      return;
    }
    p.splice(-2, 2);
  }
}

const atEnd = (p: number[], x: number, y: number): boolean => (p[0] === x && p[1] === y) || (p.at(-2) === x && p.at(-1) === y);

/** The same line from its other end. */
export function turnAround(points: number[]): number[] {
  const result: number[] = [];
  for (let i = points.length - 2; i >= 0; i -= 2) {
    result.push(points[i]!, points[i + 1]!);
  }
  return result;
}

const away = ([x, y]: [number, number], fromX: number, fromY: number): number => Math.abs(x - fromX) + Math.abs(y - fromY);

const OUT: Record<Side, [number, number]> = { W: [-1, 0], E: [1, 0], N: [0, -1], S: [0, 1] };

/** Distance from a pin to what is already connected. */
function gap(t: Terminal, joined: readonly Terminal[], own: readonly Trace[]): number {
  let best = Infinity;
  if (own.length === 0) {
    for (const other of joined) {
      best = Math.min(best, Math.abs(other.x - t.x) + Math.abs(other.y - t.y));
    }
  }
  for (const { points: p } of own) {
    for (let i = 2; i < p.length; i += 2) {
      const dx = Math.max(0, Math.min(p[i - 2]!, p[i]!) - t.x, t.x - Math.max(p[i - 2]!, p[i]!));
      const dy = Math.max(0, Math.min(p[i - 1]!, p[i + 1]!) - t.y, t.y - Math.max(p[i - 1]!, p[i + 1]!));
      best = Math.min(best, dx + dy);
    }
  }
  return best;
}

function on(p: number[], x: number, y: number): boolean {
  for (let i = 2; i < p.length; i += 2) {
    if (x >= Math.min(p[i - 2]!, p[i]!) && x <= Math.max(p[i - 2]!, p[i]!) && y >= Math.min(p[i - 1]!, p[i + 1]!) && y <= Math.max(p[i - 1]!, p[i + 1]!)) {
      return true;
    }
  }
  return false;
}

/** Queue for small whole prices: one list per price. */
class Buckets {
  private readonly lists: number[][] = [];
  private at = 0;
  private top = 0;

  clear(): void {
    for (let i = this.at; i <= this.top; i++) {
      if (this.lists[i]) {
        this.lists[i]!.length = 0;
      }
    }
    this.at = 0;
    this.top = 0;
  }

  push(price: number, value: number): void {
    (this.lists[price] ??= []).push(value);
    this.top = Math.max(this.top, price);
    this.at = Math.min(this.at, price);
  }

  pop(): number {
    for (; this.at <= this.top; this.at++) {
      const value = this.lists[this.at]?.pop();
      if (value !== undefined) {
        return value;
      }
    }
    return -1;
  }
}
