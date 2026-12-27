import { connection } from '../net/client';
import { asInt16 } from '../net/frames';
import { BLOCK_SCREEN, SCREEN_HEADER } from '../net/protocol';

export const COLUMNS = 80;
export const ROWS = 25;
export const GRAPHICS_WIDTH = 243;
export const GRAPHICS_HEIGHT = 162;
export const FINE_WIDTH = 648;
export const FINE_HEIGHT = 486;
/** Trytes in a row of fine graphics; each holds three pixels. */
export const FINE_ROW = 216;
export const PALETTE_AT = 8;

/** The pixels in which the mouse ports count while the machine is in this mode. */
export const pixelsOf = (mode: number): readonly [number, number] => (mode === 2 ? [FINE_WIDTH, FINE_HEIGHT] : [GRAPHICS_WIDTH, GRAPHICS_HEIGHT]);

/**
 * What the screen shows after this block. Of fine graphics the server sends only the rows that changed (word 4 is 1); they go into the picture
 * that is there. The server knows which one that is: it compares with the last block it sent, and after `subscribe` the first one is whole.
 */
export function withChanges(before: Int16Array | null, block: Int16Array): Int16Array | null {
  if (block[0] !== 2 || block[4] !== 1) {
    return block;
  }
  if (before?.[0] !== 2) {
    return before;
  }
  before.set(block.subarray(0, SCREEN_HEADER));
  let at = SCREEN_HEADER;
  for (let run = 0; run < block[5]; run++) {
    const trytes = block[at + 1] * FINE_ROW;
    before.set(block.subarray(at + 2, at + 2 + trytes), SCREEN_HEADER + block[at] * FINE_ROW);
    at += 2 + trytes;
  }
  before[4] = 0;
  before[5] = 0;
  return before;
}

/**
 * The latest picture from the machine, outside React. The server sends the block only when the picture changed, so
 * whoever starts to listen gets the last one at once.
 */
let latest: Int16Array | null = null;
const listeners = new Set<(picture: Int16Array) => void>();

connection.onBlock(BLOCK_SCREEN, (block) => {
  latest = withChanges(latest, asInt16(block));
  listeners.forEach((listener) => listener(latest as Int16Array));
});

export const latestPicture = (): Int16Array | null => latest;

export function onPicture(listener: (picture: Int16Array) => void): () => void {
  listeners.add(listener);
  if (latest) {
    listener(latest);
  }
  return () => listeners.delete(listener);
}

/** A palette entry holds 3 trits each of red, green and blue; -13 is off and 13 is full. */
export function toRgb(value: number): [number, number, number] {
  const blue = value - Math.round(value / 27) * 27;
  const rest = Math.round(value / 27);
  const green = rest - Math.round(rest / 27) * 27;
  const red = Math.round(rest / 27);
  const scale = (part: number): number => Math.round(((part + 13) * 255) / 26);
  return [scale(red), scale(green), scale(blue)];
}

/** One line of text without attributes, for copying and for screen readers. */
export function textOf(picture: Int16Array, row: number, from = 0, to = COLUMNS): string {
  let text = '';
  for (let column = from; column < to; column++) {
    const code = picture[SCREEN_HEADER + (row * COLUMNS + column) * 2];
    text += code > 0 ? String.fromCodePoint(code) : ' ';
  }
  return text;
}
