import type { Circuit, Part } from './circuit';
import type { PartLibrary, Side } from './library';

export interface Spot {
  x: number;
  y: number;
}

export interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

export const STEP: Record<Side, Spot> = { E: { x: 1, y: 0 }, S: { x: 0, y: 1 }, W: { x: -1, y: 0 }, N: { x: 0, y: -1 } };

/** Where a pin lies on the bench, and the way out of the part. */
export function pinPoint(library: PartLibrary, part: Part, name: string): (Spot & { side: Side }) | null {
  const pin = library.pin(part, name);
  return pin ? { x: part.x + pin.x, y: part.y + pin.y, side: pin.side } : null;
}

export function boxOf(library: PartLibrary, part: Part): Box {
  const { w, h } = library.shape(part);
  return { x: part.x, y: part.y, w, h };
}

export function boundsOf(library: PartLibrary, circuit: Circuit, parts?: ReadonlySet<number>): Box | null {
  let [left, top, right, bottom] = [Infinity, Infinity, -Infinity, -Infinity];
  const add = (x: number, y: number): void => {
    left = Math.min(left, x);
    top = Math.min(top, y);
    right = Math.max(right, x);
    bottom = Math.max(bottom, y);
  };
  for (const part of circuit.parts) {
    if (!parts || parts.has(part.id)) {
      const box = boxOf(library, part);
      add(box.x, box.y);
      add(box.x + box.w, box.y + box.h);
    }
  }
  for (const wire of parts ? [] : circuit.wires) {
    for (let i = 0; i < wire.points.length; i += 2) {
      add(wire.points[i]!, wire.points[i + 1]!);
    }
  }
  return left > right ? null : { x: left, y: top, w: right - left, h: bottom - top };
}

export const overlaps = (a: Box, b: Box): boolean => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;

export function flip(points: readonly number[]): number[] {
  const back: number[] = [];
  for (let i = points.length - 2; i >= 0; i -= 2) {
    back.push(points[i]!, points[i + 1]!);
  }
  return back;
}

export const shift = (points: readonly number[], dx: number, dy: number): number[] => points.map((v, i) => v + (i % 2 === 0 ? dx : dy));

/** Leaves out repeated points, points on a straight way, and ways there and back. */
export function tidy(points: readonly number[]): number[] {
  const out: number[] = [];
  for (let i = 0; i < points.length; i += 2) {
    const x = points[i]!;
    const y = points[i + 1]!;
    for (;;) {
      const n = out.length;
      if (n >= 2 && out[n - 2] === x && out[n - 1] === y) {
        out.length = n - 2;
        continue;
      }
      if (n >= 4 && ((out[n - 4] === x && out[n - 2] === x) || (out[n - 3] === y && out[n - 1] === y))) {
        out.length = n - 2;
        continue;
      }
      break;
    }
    out.push(x, y);
  }
  return out;
}

export function lengthOf(points: readonly number[]): number {
  let length = 0;
  for (let i = 2; i < points.length; i += 2) {
    length += Math.abs(points[i]! - points[i - 2]!) + Math.abs(points[i + 1]! - points[i - 1]!);
  }
  return length;
}

/** Cuts a way after some distance. The cut belongs to both pieces. */
export function cut(points: readonly number[], distance: number): [number[], number[]] {
  let left = distance;
  for (let i = 2; i < points.length; i += 2) {
    const [x1, y1, x2, y2] = [points[i - 2]!, points[i - 1]!, points[i]!, points[i + 1]!];
    const long = Math.abs(x2 - x1) + Math.abs(y2 - y1);
    if (left <= long) {
      const x = x1 + Math.sign(x2 - x1) * left;
      const y = y1 + Math.sign(y2 - y1) * left;
      return [tidy([...points.slice(0, i), x, y]), tidy([x, y, ...points.slice(i)])];
    }
    left -= long;
  }
  return [[...points], points.slice(-2)];
}

/** How far two ways that begin at the same point run together. */
export function together(a: readonly number[], b: readonly number[]): number {
  let shared = 0;
  let [x, y] = [a[0]!, a[1]!];
  let i = 2;
  let k = 2;
  while (i < a.length && k < b.length) {
    const [ax, ay, bx, by] = [a[i]! - x, a[i + 1]! - y, b[k]! - x, b[k + 1]! - y];
    if (Math.sign(ax) !== Math.sign(bx) || Math.sign(ay) !== Math.sign(by)) {
      break;
    }
    const first = Math.abs(ax) + Math.abs(ay);
    const second = Math.abs(bx) + Math.abs(by);
    const least = Math.min(first, second);
    shared += least;
    x += Math.sign(ax) * least;
    y += Math.sign(ay) * least;
    i += first === least ? 2 : 0;
    k += second === least ? 2 : 0;
  }
  return shared;
}

/** The nearest point of a way, with its distance from the start of the way. */
export function nearest(points: readonly number[], x: number, y: number): { x: number; y: number; gap: number; along: number; piece: number } {
  let best = { x: points[0]!, y: points[1]!, gap: Math.hypot(points[0]! - x, points[1]! - y), along: 0, piece: 0 };
  let along = 0;
  for (let i = 2; i < points.length; i += 2) {
    const [x1, y1, x2, y2] = [points[i - 2]!, points[i - 1]!, points[i]!, points[i + 1]!];
    const px = Math.min(Math.max(x, Math.min(x1, x2)), Math.max(x1, x2));
    const py = Math.min(Math.max(y, Math.min(y1, y2)), Math.max(y1, y2));
    const gap = Math.hypot(px - x, py - y);
    if (gap < best.gap) {
      best = { x: px, y: py, gap, along: along + Math.abs(px - x1) + Math.abs(py - y1), piece: i / 2 - 1 };
    }
    along += Math.abs(x2 - x1) + Math.abs(y2 - y1);
  }
  return best;
}
