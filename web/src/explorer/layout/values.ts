import { LABEL_HEIGHT } from './check';
import { sheetMarks, TINY, wirePixels } from './labels';
import type { GeoWire, Geometry } from './types';

/** Place of the number on a bus, in units of the drawing: the middle of it, and the free length for it. */
export interface Tag {
  wire: number;
  x: number;
  y: number;
  room: number;
  /** Stands on a vertical piece and is written upwards. */
  turn: boolean;
  /** Lies on its wire. Otherwise it stands beside it, because the trits of the bus are drawn one by one there. */
  on: boolean;
}

/** Narrower wires show their value by their colour. */
export const NUMBER_FROM = 4;
/** Size of the numbers and of the space they need, in pixels. They keep their size at every zoom. */
export const TAG_SIZE = 11;
export const TAG_LETTER = 6.7;
export const TAG_HEIGHT = 15;
const TAG_EDGE = 8;
const CLEAR = 2;
/** From this thickness on, in pixels, a number stands beside its bus. */
const THICK = 13;
/** The same number again only this far away, in pixels. */
const APART = 560;
const REPEATS = 8;
/** A place that is too short for the largest value may still do for most values. */
const SHORTEST = 0.55;

const STEPS = 3;
/** Numbers are placed anew at certain zooms only. This is the one at or below the present zoom. */
export const stepOf = (k: number): number => 2 ** (Math.floor(Math.log2(k) * STEPS + 1e-9) / STEPS);

interface Box {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
  /** Wires only: which trits, and the piece's own line. */
  key?: string;
  flat?: boolean;
}

const keyOf = (wire: GeoWire): string => wire.trits.join();

/**
 * Finds places for the numbers of all wide buses at one zoom: on the longest free straight pieces, where neither parts
 * nor other wires, names or numbers are in the way.
 * @param letters How long the text of a number of this many trits can get.
 */
export function placeValues(g: Geometry, k: number, letters: (trits: number) => number): Tag[] {
  const taken = obstacles(g, k);
  const buses = new Map<string, number[]>();
  g.wires.forEach((wire, i) => {
    if (wire.width >= NUMBER_FROM) {
      const key = keyOf(wire);
      buses.set(key, [...(buses.get(key) ?? []), i]);
    }
  });
  const longest = (wires: number[]): number => Math.max(...wires.map((i) => longestPiece(g.wires[i]!.points)));
  // Those with little choice go first; the others still find a place then.
  const order = [...buses].sort((a, b) => longest(a[1]) - longest(b[1]));
  const tags: Tag[] = [];
  for (const [key, wires] of order) {
    const { width } = g.wires[wires[0]!]!;
    const { bundle } = g.wires[wires[0]!]!;
    // The name of a bundle is written in the narrower letters of all names.
    const want = ((bundle ? bundle.length * 5.6 : letters(width) * TAG_LETTER) + TAG_EDGE) / k;
    const mine: Tag[] = [];
    const spots = wires.flatMap((i) => spotsOn(g, i, key, k, want, taken));
    spots.sort((a, b) => worth(b, want) - worth(a, want));
    for (const spot of spots) {
      if (bundle && spot.room < want) {
        break;
      }
      if (mine.length === REPEATS || (mine.length > 0 && spot.room < want)) {
        break;
      }
      const tag = { ...spot, room: Math.min(spot.room, want) };
      const box = boxOf(tag, k);
      const near = mine.some((t) => Math.hypot(t.x - tag.x, t.y - tag.y) * k < APART);
      if (!near && !taken.some((t) => t.key === undefined && hits(t, box))) {
        mine.push(tag);
        tags.push(tag);
        taken.push(box);
      }
    }
  }
  return tags;
}

/** Long and level is best. */
const worth = (tag: Tag, want: number): number => (tag.room >= want ? 1e6 : 0) + tag.room * (tag.turn ? 0.4 : 1);

const hits = (a: Box, b: Box): boolean => a.x1 < b.x2 && b.x1 < a.x2 && a.y1 < b.y2 && b.y1 < a.y2;

function boxOf(tag: Tag, k: number): Box {
  const [along, across] = [tag.room / 2, TAG_HEIGHT / k / 2];
  const [w, h] = tag.turn ? [across, along] : [along, across];
  return { x1: tag.x - w, y1: tag.y - h, x2: tag.x + w, y2: tag.y + h };
}

function obstacles(g: Geometry, k: number): Box[] {
  const box = (x: number, y: number, w: number, h: number): Box => ({ x1: x, y1: y, x2: x + w, y2: y + h });
  const boxes = [...g.nodes.map((n) => box(n.x, n.y, n.w, n.h)), ...g.bars.map((b) => box(b.x, b.y, b.w, b.h))];
  if (7.2 * k >= TINY - 1) {
    boxes.push(...g.labels.map((l) => box(l.x, l.y - LABEL_HEIGHT, l.room, LABEL_HEIGHT + 1)));
    // The names below the gates.
    boxes.push(...g.nodes.filter((n) => n.w <= 62).map((n) => box(n.x - 7, n.y + n.h, n.w + 14, 13)));
  }
  if (8 * k >= TINY) {
    // The names of the module's own pins.
    boxes.push(...g.ports.map((p) => (p.side === 'W' ? box(0, p.y - 14, 40, 14) : p.side === 'E' ? box(g.w - 40, p.y - 14, 40, 14) : box(p.x, p.side === 'N' ? 0 : g.h - 16, 36, 16))));
  }
  boxes.push(...sheetMarks(g, k).map((m) => box(m.x, m.y, m.w, m.h)));
  // The title in the corner.
  boxes.push(box(0, 0, Math.min(g.w * 0.4, 190 / k), 24 / k));
  for (const wire of g.wires) {
    const key = keyOf(wire);
    const half = wirePixels(wire.width, k) / 2 / k;
    const p = wire.points;
    for (let i = 2; i < p.length; i += 2) {
      const flat = Math.abs(p[i - 1]! - p[i + 1]!) < 0.01;
      boxes.push({
        x1: Math.min(p[i - 2]!, p[i]!) - half,
        y1: Math.min(p[i - 1]!, p[i + 1]!) - half,
        x2: Math.max(p[i - 2]!, p[i]!) + half,
        y2: Math.max(p[i - 1]!, p[i + 1]!) + half,
        key,
        flat,
      });
    }
  }
  return boxes;
}

/** All free places on the pieces of one wire. */
function spotsOn(g: Geometry, index: number, key: string, k: number, want: number, taken: readonly Box[]): Tag[] {
  const wire = g.wires[index]!;
  const p = wire.points;
  const thickness = wirePixels(wire.width, k);
  const on = thickness <= THICK;
  const aside = on ? 0 : (thickness + TAG_HEIGHT) / 2 / k + CLEAR / k;
  const half = TAG_HEIGHT / 2 / k;
  const clear = CLEAR / k;
  const spots: Tag[] = [];
  for (let i = 2; i < p.length; i += 2) {
    const flat = Math.abs(p[i - 1]! - p[i + 1]!) < 0.01;
    const [from, to] = flat ? [Math.min(p[i - 2]!, p[i]!), Math.max(p[i - 2]!, p[i]!)] : [Math.min(p[i - 1]!, p[i + 1]!), Math.max(p[i - 1]!, p[i + 1]!)];
    if (to - from < want * SHORTEST) {
      continue;
    }
    const line = (flat ? p[i + 1]! : p[i]!) - aside;
    if (line - half < 0) {
      continue;
    }
    const blocked: [number, number][] = [];
    for (const box of taken) {
      const [a1, a2, c1, c2] = flat ? [box.x1, box.x2, box.y1, box.y2] : [box.y1, box.y2, box.x1, box.x2];
      if (a2 <= from || a1 >= to || c2 <= line - half - clear || c1 >= line + half + clear) {
        continue;
      }
      // Branches of the same bus that lie on this very piece are the same line on the screen.
      const same = on && box.key === key && box.flat === flat && Math.abs((c1 + c2) / 2 - line) < 0.01;
      if (!same) {
        blocked.push([a1 - clear, a2 + clear]);
      }
    }
    blocked.sort((a, b) => a[0] - b[0]);
    let at = from + clear;
    for (const [start, end] of [...blocked, [to - clear, to] as [number, number]]) {
      cut(at, start, (middle, room) => spots.push({ wire: index, x: flat ? middle : line, y: flat ? line : middle, room, turn: !flat, on }));
      at = Math.max(at, end);
    }
  }
  return spots;

  /** One place in the middle of a gap, or several in one that is longer than the screen. */
  function cut(from: number, to: number, add: (middle: number, room: number) => void): void {
    if (to - from < want * SHORTEST) {
      return;
    }
    const count = Math.min(REPEATS, Math.max(1, Math.floor(((to - from) * k) / (APART * 1.6))));
    const room = (to - from) / count;
    for (let i = 0; i < count; i++) {
      add(from + room * (i + 0.5), room);
    }
  }
}

function longestPiece(p: readonly number[]): number {
  let best = 0;
  for (let i = 2; i < p.length; i += 2) {
    best = Math.max(best, Math.abs(p[i]! - p[i - 2]!), Math.abs(p[i + 1]! - p[i - 1]!));
  }
  return best;
}
