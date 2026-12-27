import type { CapturedSignal } from '../net/protocol';

/** Everything about the picture that needs no canvas. Time counts in quarters of a clock cycle since the start of the capture. */

/** Quarters: clock +, 0, -, 0. A cycle begins where the clock rises to +, because that is where the registers change. */
export const QUARTERS = 4;
const MOST_ZOOM = 64;

export interface View {
  /** Quarter at the left edge. */
  start: number;
  /** Pixels per quarter. */
  scale: number;
}

export type WireState = 'value' | 'floating' | 'partly' | 'conflict';

/** What a group of wires is up to. Trits come highest first: + 0 - ~ (floating) ! (conflict). */
export function stateOf(trits: string): WireState {
  if (trits.includes('!')) {
    return 'conflict';
  }
  return !trits.includes('~') ? 'value' : /[-0+]/.test(trits) ? 'partly' : 'floating';
}

export function numberOf(trits: string): number | null {
  if (stateOf(trits) !== 'value') {
    return null;
  }
  let value = 0;
  for (const trit of trits) {
    value = value * 3 + (trit === '+' ? 1 : trit === '-' ? -1 : 0);
  }
  return value;
}

const WORDS = { floating: 'floating', partly: 'partly floating', conflict: 'conflict' };

/** Decimal, or a word for wires without a value. */
export function textAt(trits: string): string {
  const state = stateOf(trits);
  return state === 'value' ? (numberOf(trits) ?? 0).toLocaleString('en') : WORDS[state];
}

/** Position in the list of changes, which holds pairs, of the last change that is not after this quarter. */
function changeAt(changes: readonly number[], quarter: number): number {
  let low = 0;
  let high = changes.length / 2 - 1;
  while (low < high) {
    const middle = Math.ceil((low + high) / 2);
    if (changes[2 * middle] <= quarter) {
      low = middle;
    } else {
      high = middle - 1;
    }
  }
  return low;
}

export function valueAt(signal: CapturedSignal, quarter: number): string {
  return signal.values[signal.changes[2 * changeAt(signal.changes, quarter) + 1]];
}

/** Height of the line of a single trit between the two edges of its row. */
export function levelHeight(trit: string, top: number, bottom: number): number {
  return trit === '+' ? top : trit === '-' ? bottom : (top + bottom) / 2;
}

export const xOf = (view: View, quarter: number): number => (quarter - view.start) * view.scale;
export const quarterAt = (view: View, x: number): number => view.start + x / view.scale;

export function clampView(view: View, total: number, width: number): View {
  const least = width / total;
  const scale = Math.min(Math.max(view.scale, least), Math.max(MOST_ZOOM, least));
  return { scale, start: Math.min(Math.max(view.start, 0), Math.max(0, total - width / scale)) };
}

export const whole = (total: number, width: number): View => ({ start: 0, scale: width / total });

/** Zooms so that the moment under x stays there. */
export function zoomAt(view: View, factor: number, x: number, total: number, width: number): View {
  const { scale } = clampView({ start: 0, scale: view.scale * factor }, total, width);
  return clampView({ scale, start: quarterAt(view, x) - x / scale }, total, width);
}

export function pan(view: View, pixels: number, total: number, width: number): View {
  return clampView({ scale: view.scale, start: view.start + pixels / view.scale }, total, width);
}

/** Moves the picture only as far as needed to have this quarter in sight, with some room around it. */
export function reveal(view: View, quarter: number, total: number, width: number): View {
  const room = Math.min(48, width / 4);
  const left = xOf(view, quarter);
  const right = xOf(view, quarter + 1);
  if (left >= 0 && right <= width) {
    return view;
  }
  return pan(view, left < 0 ? left - room : right - width + room, total, width);
}

export interface Grid {
  /** The four quarters of a cycle are far enough apart to be told apart. */
  quarters: boolean;
  /** A line every so many cycles. */
  line: number;
  /** A number every so many cycles. */
  label: number;
}

/** @param room Pixels that a number needs. */
export function gridFor(scale: number, room: number): Grid {
  const cycle = scale * QUARTERS;
  let line = 1;
  while (line * cycle < 6) {
    line *= 3;
  }
  let label = line;
  while (label * cycle < room) {
    label *= 3;
  }
  return { quarters: scale >= 8, line, label };
}

export function moveCursor(cursor: number, by: 1 | -1, unit: 'phase' | 'cycle', total: number): number {
  const cycle = Math.floor(cursor / QUARTERS);
  // Back goes to the start of this cycle first, like a player goes back to the start of a song.
  const next = unit === 'phase' ? cursor + by : by > 0 ? (cycle + 1) * QUARTERS : cursor % QUARTERS > 0 ? cycle * QUARTERS : (cycle - 1) * QUARTERS;
  return Math.min(Math.max(next, 0), total - 1);
}

export function distance(from: number, to: number, hz: number): { cycles: string; time: string | null } {
  const cycles = Math.abs(to - from) / QUARTERS;
  const micro = hz > 0 ? (cycles * 1e6) / hz : null;
  return {
    cycles: `${cycles.toLocaleString('en')} ${cycles === 1 ? 'cycle' : 'cycles'}`,
    time: micro === null ? null : `${micro.toLocaleString('en', { maximumFractionDigits: micro < 100 ? 3 : 0 })} µs`,
  };
}

export interface Span {
  x0: number;
  x1: number;
  value: string;
  /** More changes than can be told apart at this zoom. */
  busy: boolean;
}

/** A change needs this many pixels to be seen as one. */
const NARROW = 2;

/** The stretches of equal value that are in sight, left to right without gaps. */
export function spans(signal: CapturedSignal, total: number, view: View, width: number): Span[] {
  const { changes, values } = signal;
  const count = changes.length / 2;
  const result: Span[] = [];
  for (let i = changeAt(changes, view.start); i < count; i++) {
    const x0 = xOf(view, changes[2 * i]);
    if (x0 >= width) {
      break;
    }
    const x1 = xOf(view, i + 1 < count ? changes[2 * i + 2] : total);
    const value = values[changes[2 * i + 1]];
    const last = result[result.length - 1];
    if (x1 - x0 >= NARROW || count === 1) {
      result.push({ x0, x1, value, busy: false });
    } else if (last?.busy) {
      last.x1 = x1;
    } else {
      result.push({ x0, x1, value, busy: true });
    }
  }
  return result;
}

/** The whole text, its first word, or nothing: what fits. A number without its end would be a wrong number, so it is never shortened. */
export function fitText(text: string, room: number, measure: (text: string) => number, shorten = true): string | null {
  if (measure(text) <= room) {
    return text;
  }
  const word = text.split(' ')[0];
  return shorten && word !== text && measure(word) <= room ? word : null;
}
