import type { Geometry, Pin } from './types';

/** Width of a wire in units. Buses are thicker. */
export const wireThickness = (trits: number): number => (trits === 1 ? 1.3 : 2.4 + Math.min(trits, 27) * 0.14);

/** Width a bus may take when its trits are drawn side by side; less than the distance between two wires. */
export const spreadThickness = (trits: number): number => Math.max(wireThickness(trits), Math.min(8, trits * 1.05));

/** Distance between the trits of a bus. They move apart as the camera comes closer. */
export function busPitch(width: number, k: number): number {
  const t = Math.min(1, Math.max(0, (k - 1.2) / 3));
  return ((wireThickness(width) * (1 - t) + spreadThickness(width) * t) * k) / width;
}

/** Drawn thickness of a wire: grows with the zoom, but a single trit never becomes a beam. */
export const wirePixels = (width: number, k: number): number => (width === 1 ? Math.min(3.8, Math.max(1, 1.3 * k)) : Math.max(2.2, busPitch(width, k) * width));

/** Width of a letter of a pin name, in units of the drawing. */
const LETTER = 3.4;
const SPACE = 5;

/** For each pin the row its name goes to, counted from the border inward, so that names side by side never touch. */
export function pinRows(pins: readonly Pin[]): number[] {
  const rows = pins.map(() => 0);
  for (const side of ['N', 'S']) {
    const ends: number[] = [];
    const order = [...pins.keys()].filter((i) => pins[i]!.side === side).sort((a, b) => pins[a]!.x - pins[b]!.x);
    for (const i of order) {
      const { x, port } = pins[i]!;
      const half = (port.length * LETTER) / 2;
      let row = ends.findIndex((end) => end + SPACE <= x - half);
      if (row < 0) {
        row = ends.length;
      }
      ends[row] = x + half;
      rows[i] = row;
    }
  }
  return rows;
}

/** Smallest text that is worth drawing, in pixels. */
export const TINY = 8;
/** Average width of a letter of a strong name, as a share of its size. */
const STRONG = 0.52;
/** Below this size a second line helps more than it costs. */
const SMALL = 11.5;

const halves = new Map<string, [string, string] | null>();

/** A name as two lines of about the same length, broken at a space or at the hump of a joined name; null when it has neither. */
export function inTwo(name: string): [string, string] | null {
  let best = halves.get(name);
  if (best === undefined) {
    best = null;
    for (const { index } of name.matchAll(/ |(?<=[a-z])(?=[A-Z])/g)) {
      const pair: [string, string] = [name.slice(0, index), name.slice(index).trimStart()];
      if (best === null || Math.max(pair[0].length, pair[1].length) < Math.max(best[0].length, best[1].length)) {
        best = pair;
      }
    }
    halves.set(name, best);
  }
  return best;
}

/** How to write a name into a box of some pixels: in one line, in two, or shortened. Null when nothing readable fits. */
export function fitName(name: string, room: number, height: number, most: number): { lines: readonly string[]; size: number } | null {
  const size = (letters: number, share: number): number => Math.min(most, height * share, room / (letters * STRONG));
  const one = size(name.length, 0.36);
  const pair = one < SMALL ? inTwo(name) : null;
  if (pair) {
    const two = size(Math.max(pair[0].length, pair[1].length), 0.3);
    if (two > one * 1.15 && two >= TINY) {
      return { lines: pair, size: two };
    }
  }
  if (one >= TINY) {
    return { lines: [name], size: one };
  }
  // A shortened name still tells more than an empty box.
  return height > 20 && room > 30 && name.length > 5 ? { lines: [clip(name, room / 4.4)], size: TINY } : null;
}

export const clip = (text: string, room: number): string => (text.length <= room ? text : `${text.slice(0, Math.max(1, Math.floor(room) - 1))}\u2026`);

/** Middle of a block of text in a box, off the wire that runs through the box at `line`. All in pixels. */
export function rowBeside(height: number, block: number, line: number, half: number): number {
  const middle = height / 2;
  if (Math.abs(line - middle) >= half + block / 2) {
    return middle;
  }
  const [above, below] = [line - half, height - line - half];
  if (Math.max(above, below) < block) {
    return middle;
  }
  return below >= above ? line + half + below / 2 : above / 2;
}

/** Middle of the largest free stretch of a box between some rows. */
export function freeRow(height: number, rows: readonly number[]): number {
  const all = [0, ...[...rows].sort((a, b) => a - b), height];
  let best = 0;
  let middle = height / 2;
  for (let i = 1; i < all.length; i++) {
    const gap = all[i]! - all[i - 1]!;
    if (gap > best) {
      best = gap;
      middle = (all[i]! + all[i - 1]!) / 2;
    }
  }
  return middle;
}

/** Which of some rows of numbers can be shown without touching each other. Wide numbers go first. */
export function spacedRows(rows: readonly { y: number; width: number }[], height: number): number[] {
  const chosen: number[] = [];
  for (const i of [...rows.keys()].sort((a, b) => rows[b]!.width - rows[a]!.width)) {
    if (chosen.every((c) => Math.abs(rows[c]!.y - rows[i]!.y) >= height)) {
      chosen.push(i);
    }
  }
  return chosen.sort((a, b) => a - b);
}

/** Room for the title of an area of the schematic, in units at the zoom that shows the whole sheet. */
export const titleRoom = (title: string): { w: number; h: number } => ({ w: title.length * 16 + 8, h: 32 });

/** From this zoom down the titles keep their size on the screen. */
const TITLES_FROM = 0.4;

/** What stands on the schematic of the board besides boxes, wires and the names of the wires. */
export function sheetMarks({ sheet, nodes }: Pick<Geometry, 'sheet' | 'nodes'>, k = TITLES_FROM): { kind: 'title' | 'supply' | 'name'; x: number; y: number; w: number; h: number }[] {
  if (!sheet) {
    return [];
  }
  return [
    ...sheet.areas.map(({ title, at: [x, y] }) => {
      const { w, h } = titleRoom(title);
      const grown = Math.max(1, TITLES_FROM / k);
      return { kind: 'title' as const, x, y, w: w * grown, h: h * grown };
    }),
    ...sheet.supplies.map(({ x, y, side }) => ({
      kind: 'supply' as const,
      x: x - (side === 'W' ? 34 : side === 'E' ? 0 : 17),
      y: y - (side === 'N' ? 16 : 9),
      w: 34,
      h: side === 'W' || side === 'E' ? 18 : 25,
    })),
    // The symbol of a lamp reaches over its box.
    ...sheet.small.flatMap((i) => {
      const { x, y, w, h } = nodes[i]!;
      return [{ y: y - 13, h: 12.5 }, { y: y + h + 0.5, h: 12.5 }].map((row) => ({ kind: 'name' as const, x: x + w / 2 - 34, w: 68, ...row }));
    }),
  ];
}

const titles = new Map<string, string[][]>();

/** The best ways to write a title on one, two and three lines: those with the shortest longest line. */
function waysToBreak(title: string): string[][] {
  let ways = titles.get(title);
  if (!ways) {
    const words = title.split(' ');
    const best = new Map<number, string[]>();
    const long = (lines: string[]): number => Math.max(...lines.map((l) => l.length));
    for (let a = 1; a <= words.length; a++) {
      for (let b = a; b <= words.length; b++) {
        const lines = [words.slice(0, a), words.slice(a, b), words.slice(b)].filter((l) => l.length > 0).map((l) => l.join(' '));
        const known = best.get(lines.length);
        if (!known || long(lines) < long(known)) {
          best.set(lines.length, lines);
        }
      }
    }
    ways = [...best.keys()].sort().map((n) => best.get(n)!);
    titles.set(title, ways);
  }
  return ways;
}

/** The largest way to write a title on a body, with room for the short name of the part above it. */
export function fitTitle(title: string, room: number, height: number, most: number): { lines: string[]; size: number } {
  let result = { lines: [title], size: 0 };
  for (const lines of waysToBreak(title)) {
    const size = Math.min(most, room / (Math.max(...lines.map((l) => l.length)) * STRONG), height / ((lines.length + 0.85) * 1.15));
    if (size > result.size + 1e-9) {
      result = { lines, size };
    }
  }
  return result;
}
