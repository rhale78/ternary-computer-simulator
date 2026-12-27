import { FONT } from './font';

/** The character generator. Each character is sixteen rows of nine trits: - is a dark pixel, 0 half, + full. */
export const GLYPH_WIDTH = 9;
export const GLYPH_HEIGHT = 16;
const UNKNOWN = 0xfffd;
const DIGITS = 'MNPQRSTUVWXYZ0123456789ABCD';

const rom = new Map<number, Int16Array>();
for (const line of FONT.trim().split('\n')) {
  const [code, rows] = line.split(' ');
  rom.set(
    Number.parseInt(code, 16),
    Int16Array.from({ length: GLYPH_HEIGHT }, (_, row) =>
      [...rows.slice(row * 3, row * 3 + 3)].reduce((sum, digit) => sum * 27 + DIGITS.indexOf(digit) - 13, 0),
    ),
  );
}

export const hasGlyph = (code: number): boolean => rom.has(code);

/** Sixteen 9-trit numbers, top row first, leftmost pixel in the highest trit. */
export const glyphRows = (code: number): Int16Array => rom.get(code) ?? (rom.get(UNKNOWN) as Int16Array);

/** The whole ROM, for views that show what is in it. The box for unknown characters is stored under code 0. */
export const characterRom = (): ReadonlyMap<number, Int16Array> =>
  new Map([...rom].map(([code, rows]) => [code === UNKNOWN ? 0 : code, rows] as const).sort((a, b) => a[0] - b[0]));

const pixels = new Map<number, Uint8Array>();

/** 9 x 16 levels, row by row: 0 off, 1 half, 2 full. */
export function glyphPixels(code: number): Uint8Array {
  let levels = pixels.get(code);
  if (!levels) {
    const drawn = new Uint8Array(GLYPH_WIDTH * GLYPH_HEIGHT);
    glyphRows(code).forEach((value, row) => {
      let rest = value;
      for (let column = GLYPH_WIDTH - 1; column >= 0; column--) {
        const next = Math.round(rest / 3);
        drawn[row * GLYPH_WIDTH + column] = rest - next * 3 + 1;
        rest = next;
      }
    });
    levels = drawn;
    pixels.set(code, levels);
  }
  return levels;
}
