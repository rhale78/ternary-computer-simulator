import { beforeEach, describe, expect, it } from 'vitest';
import { SCREEN_HEADER } from '../net/protocol';
import { glyphPixels } from './glyphs';
import { PictureBuffer, TEXT_WIDTH } from './picture';

const PARTS = [-13, 0, 13];
let picture: Int16Array;

beforeEach(() => {
  picture = new Int16Array(SCREEN_HEADER + 4000);
  for (let i = 0; i < 27; i++) {
    picture[8 + i] = PARTS[Math.floor(i / 9)] * 729 + PARTS[Math.floor(i / 3) % 3] * 27 + PARTS[i % 3];
  }
  picture[2] = -1;
  for (let i = 0; i < 2000; i++) {
    picture[SCREEN_HEADER + i * 2] = 32;
    picture[SCREEN_HEADER + i * 2 + 1] = 13 - 27 * 13;
  }
});

const put = (cell: number, character: string, attribute: number): void => {
  picture[SCREEN_HEADER + cell * 2] = character.codePointAt(0) ?? 0;
  picture[SCREEN_HEADER + cell * 2 + 1] = attribute;
};
const rgb = (value: number): number[] => [value & 255, (value >> 8) & 255, (value >> 16) & 255];
const at = (buffer: PictureBuffer, x: number, y: number): number[] => rgb(buffer.pixels[y * TEXT_WIDTH + x]);
const WHITE_ON_BLACK = 13 - 27 * 13;

describe('PictureBuffer', () => {
  it('draws the three levels of a glyph between background and foreground', () => {
    put(81, 'n', WHITE_ON_BLACK);
    const buffer = new PictureBuffer();
    buffer.draw(picture, true);
    const levels = glyphPixels(110);
    for (let i = 0; i < 144; i++) {
      const shade = at(buffer, 9 + (i % 9), 16 + Math.floor(i / 9))[0];
      expect(shade).toBe([0, 128, 255][levels[i]]);
    }
  });

  it('reads colours, underline, bold and dim from the attribute', () => {
    const red = 9 - 3 - 1;
    const blueBack = -9 - 3 + 1;
    put(0, ' ', red + 27 * blueBack + 729);
    put(1, 'l', WHITE_ON_BLACK + 729 * 9);
    put(2, 'l', WHITE_ON_BLACK - 729 * 9);
    const buffer = new PictureBuffer();
    buffer.draw(picture, true);
    expect(at(buffer, 0, 0)).toEqual([0, 0, 255]);
    expect(at(buffer, 0, 14)).toEqual([255, 0, 0]);
    const bright = (cell: number): number => Array.from({ length: 144 }, (_, i) => at(buffer, cell * 9 + (i % 9), Math.floor(i / 9))[0]).reduce((a, b) => a + b);
    expect(bright(1)).toBeGreaterThan(bright(2) * 2);
  });

  it('leans a character and strikes it through when the trits for blink and underline are -', () => {
    put(0, 'I', WHITE_ON_BLACK);
    put(1, 'I', WHITE_ON_BLACK - 729 * 3);
    put(2, ' ', WHITE_ON_BLACK - 729);
    const buffer = new PictureBuffer();
    buffer.draw(picture, false);
    const row = (cell: number, y: number): number[] => Array.from({ length: 9 }, (_, x) => at(buffer, cell * 9 + x, y)[0]);
    for (let y = 0; y < 16; y++) {
      const upright = row(0, y);
      const leaned = y < 6 ? [0, ...upright.slice(0, 8)] : y < 9 ? upright : [...upright.slice(1), 0];
      expect(row(1, y), `row ${y}`).toEqual(leaned);
      expect(row(2, y), `row ${y}`).toEqual(new Array(9).fill(y === 8 ? 255 : 0));
    }
    expect(buffer.blinks).toBe(false);
  });

  it('blinks the cursor and blinking cells only', () => {
    picture[1] = 5;
    picture[2] = 0;
    put(7, 'A', WHITE_ON_BLACK + 729 * 3);
    const buffer = new PictureBuffer();
    buffer.draw(picture, true);
    expect(buffer.blinks).toBe(true);
    expect(at(buffer, 5 * 9, 13)).toEqual([255, 255, 255]);
    const on = buffer.pixels.slice();
    expect(buffer.draw(picture, false)).toBe(true);
    const changed = new Set<number>();
    on.forEach((value, i) => (value !== buffer.pixels[i] ? changed.add(Math.floor((i % TEXT_WIDTH) / 9)) : undefined));
    expect([...changed].sort()).toEqual([5, 7]);
  });

  it('turns the cell under a block cursor around', () => {
    picture[1] = 0;
    picture[2] = 1;
    const buffer = new PictureBuffer();
    buffer.draw(picture, true);
    expect(at(buffer, 0, 0)).toEqual([255, 255, 255]);
  });

  it('says when nothing changed, and notices a new palette', () => {
    const buffer = new PictureBuffer();
    expect(buffer.draw(picture, true)).toBe(true);
    expect(buffer.draw(picture, true)).toBe(false);
    const next = picture.slice();
    next[8] = 9841;
    expect(buffer.draw(next, true)).toBe(true);
    expect(at(buffer, 0, 0)).toEqual([255, 255, 255]);
  });

  it('shows graphics pixels as they are', () => {
    const graphics = new Int16Array(SCREEN_HEADER + 243 * 162).fill(-9841);
    graphics[0] = 1;
    graphics[SCREEN_HEADER + 243 + 2] = 9841;
    const buffer = new PictureBuffer();
    buffer.draw(graphics, true);
    expect([buffer.width, buffer.height]).toEqual([243, 162]);
    expect(rgb(buffer.pixels[243 + 2])).toEqual([255, 255, 255]);
    expect(rgb(buffer.pixels[0])).toEqual([0, 0, 0]);
  });

  it('shows three pixels per tryte in fine graphics, in the colours of the palette', () => {
    const fine = new Int16Array(SCREEN_HEADER + 104_976).fill(-9841, SCREEN_HEADER);
    fine.set(picture.subarray(0, SCREEN_HEADER));
    fine[0] = 2;
    // The lowest three trits are the leftmost pixel: white, black, red.
    fine[SCREEN_HEADER + 216 + 1] = 13 + 27 * -13 + 729 * (9 - 3 - 1);
    const buffer = new PictureBuffer();
    expect(buffer.draw(fine, true)).toBe(true);
    expect([buffer.width, buffer.height]).toEqual([648, 486]);
    expect([2, 3, 4, 5, 6].map((x) => rgb(buffer.pixels[648 + x]))).toEqual([
      [0, 0, 0],
      [255, 255, 255],
      [0, 0, 0],
      [255, 0, 0],
      [0, 0, 0],
    ]);
    expect(buffer.draw(fine, true)).toBe(false);
    fine[SCREEN_HEADER + 104_975] = 9841;
    expect(buffer.draw(fine, true)).toBe(true);
    expect(rgb(buffer.pixels[648 * 486 - 1])).toEqual([255, 255, 255]);
    fine[8] = 9841;
    expect(buffer.draw(fine, true)).toBe(true);
    expect(rgb(buffer.pixels[0])).toEqual([255, 255, 255]);
  });
});
