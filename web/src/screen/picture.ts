import { SCREEN_HEADER } from '../net/protocol';
import { COLUMNS, FINE_HEIGHT, FINE_ROW, FINE_WIDTH, GRAPHICS_HEIGHT, GRAPHICS_WIDTH, PALETTE_AT, ROWS, toRgb } from './feed';
import { GLYPH_HEIGHT, GLYPH_WIDTH, glyphPixels } from './glyphs';

export const TEXT_WIDTH = COLUMNS * GLYPH_WIDTH;
export const TEXT_HEIGHT = ROWS * GLYPH_HEIGHT;
/** Outside the range of a tryte, so that the first palette always counts as new. */
const NONE = 20_000;
const UNDERLINE_ROW = 14;
const STRIKE_ROW = 8;
/** Leaning: the rows above this one move a dot to the right, and those from the second one on a dot to the left. */
const LEAN_ROWS = [6, 9];
const CURSOR_ROWS = [13, 14];

type Rgb = readonly [number, number, number];

const pack = ([red, green, blue]: Rgb): number => (0xff000000 | (blue << 16) | (green << 8) | red) >>> 0;
/** The three parts of a colour, -13 to 13 each. */
const partsOf = (colour: number): Rgb => {
  const rest = Math.round(colour / 27);
  const red = Math.round(rest / 27);
  return [red, rest - red * 27, colour - rest * 27];
};
/**
 * Halfway between two colours, in the steps that the monitor wires have; the darker one of two that are equally near.
 * 2026-12-25: until then the page mixed bytes, finer than three trits can say. VideoBeam in the machine has the same rule.
 */
const mix = (a: number, b: number): number => {
  const [from, to] = [partsOf(a), partsOf(b)];
  return 729 * ((from[0] + to[0]) >> 1) + 27 * ((from[1] + to[1]) >> 1) + ((from[2] + to[2]) >> 1);
};

/** Every colour as a pixel, looked up instead of computed 39,366 times per frame. */
const PIXELS = Uint32Array.from({ length: 19683 }, (_, i) => pack(toRgb(i - 9841)));
const pixelOf = (colour: number): number => PIXELS[colour + 9841];

/** Turns screen blocks into pixels and redraws only the cells that changed. */
export class PictureBuffer {
  width = TEXT_WIDTH;
  height = TEXT_HEIGHT;
  /** ABGR, as ImageData wants it on every computer browsers run on. */
  pixels: Uint32Array<ArrayBuffer> = new Uint32Array(TEXT_WIDTH * TEXT_HEIGHT);
  border = 0xff000000;
  /** Something on the screen changes with the blink clock. */
  blinks = false;

  private mode = -1;
  private readonly shownCharacters = new Int32Array(COLUMNS * ROWS).fill(-1);
  private readonly shownAttributes = new Int32Array(COLUMNS * ROWS);
  /** The trytes of fine graphics that `pixels` shows. */
  private shownTrytes = new Int16Array(0);
  /** 27 colours of nine trits. */
  private readonly palette = new Int16Array(27).fill(NONE);

  /** blinkOn: cursor and blinking characters are in their visible half. Returns whether any pixel may have changed. */
  draw(picture: Int16Array, blinkOn: boolean): boolean {
    let changed = this.useMode(picture[0]);
    changed = this.readPalette(picture) || changed;
    const border = pixelOf(this.palette[picture[3] + 13] ?? -9841);
    if (border !== this.border) {
      this.border = border;
      changed = true;
    }
    if (this.mode === 2) {
      return this.drawFine(picture) || changed;
    }
    return (this.mode === 1 ? this.drawGraphics(picture) : this.drawText(picture, blinkOn)) || changed;
  }

  private useMode(mode: number): boolean {
    if (mode === this.mode) {
      return false;
    }
    this.mode = mode;
    this.width = [TEXT_WIDTH, GRAPHICS_WIDTH, FINE_WIDTH][mode] ?? TEXT_WIDTH;
    this.height = [TEXT_HEIGHT, GRAPHICS_HEIGHT, FINE_HEIGHT][mode] ?? TEXT_HEIGHT;
    this.pixels = new Uint32Array(this.width * this.height);
    this.shownCharacters.fill(-1);
    this.shownTrytes = new Int16Array(mode === 2 ? FINE_ROW * FINE_HEIGHT : 0).fill(NONE);
    return true;
  }

  private readPalette(picture: Int16Array): boolean {
    let changed = false;
    for (let i = 0; i < 27; i++) {
      const value = picture[PALETTE_AT + i];
      if (value !== this.palette[i]) {
        this.palette[i] = value;
        changed = true;
      }
    }
    if (changed) {
      this.shownCharacters.fill(-1);
      this.shownTrytes.fill(NONE);
    }
    return changed;
  }

  private drawGraphics(picture: Int16Array): boolean {
    this.blinks = false;
    for (let i = 0; i < this.pixels.length; i++) {
      this.pixels[i] = pixelOf(picture[SCREEN_HEADER + i]);
    }
    return true;
  }

  /** Three pixels per tryte, the leftmost one in the lowest trits. Each names a colour of the palette. */
  private drawFine(picture: Int16Array): boolean {
    const colours = Uint32Array.from(this.palette, pixelOf);
    let changed = false;
    this.blinks = false;
    for (let i = 0; i < this.shownTrytes.length; i++) {
      const tryte = picture[SCREEN_HEADER + i];
      if (tryte !== this.shownTrytes[i]) {
        this.shownTrytes[i] = tryte;
        // Adding 13 to each of the three numbers at once leaves ordinary digits of base 27.
        const digits = tryte + 9841;
        this.pixels[i * 3] = colours[digits % 27];
        this.pixels[i * 3 + 1] = colours[Math.trunc(digits / 27) % 27];
        this.pixels[i * 3 + 2] = colours[Math.trunc(digits / 729)];
        changed = true;
      }
    }
    return changed;
  }

  private drawText(picture: Int16Array, blinkOn: boolean): boolean {
    const cursor = picture[1];
    const shape = picture[2];
    let changed = false;
    this.blinks = shape >= 0;
    for (let cell = 0; cell < COLUMNS * ROWS; cell++) {
      const character = picture[SCREEN_HEADER + cell * 2];
      const attribute = picture[SCREEN_HEADER + cell * 2 + 1];
      const style = Math.round(attribute / 729);
      const blinking = balancedTrit(style, 1) === 1;
      this.blinks ||= blinking;
      const hidden = blinking && !blinkOn;
      const under = cell === cursor && shape >= 0 && blinkOn ? shape + 1 : 0;
      // One number for everything that decides how the cell looks.
      const look = character * 6 + (hidden ? 3 : 0) + under;
      if (look !== this.shownCharacters[cell] || attribute !== this.shownAttributes[cell]) {
        this.shownCharacters[cell] = look;
        this.shownAttributes[cell] = attribute;
        this.drawCell(cell, hidden ? 32 : character, attribute, style, under);
        changed = true;
      }
    }
    return changed;
  }

  private drawCell(cell: number, character: number, attribute: number, style: number, cursor: number): void {
    const colours = attribute - Math.round(attribute / 729) * 729;
    const backIndex = Math.round(colours / 27);
    let back = this.palette[backIndex + 13];
    let front = this.palette[colours - backIndex * 27 + 13];
    const weight = balancedTrit(style, 2);
    if (weight === -1) {
      front = mix(front, back);
    }
    if (cursor === 2) {
      [front, back] = [back, front];
    }
    const levels = [back, mix(back, front), front].map(pixelOf);
    const glyph = glyphPixels(character);
    const lineRow = [STRIKE_ROW, -1, UNDERLINE_ROW][balancedTrit(style, 0) + 1];
    const leans = balancedTrit(style, 1) === -1;
    const left = (cell % COLUMNS) * GLYPH_WIDTH;
    const top = Math.floor(cell / COLUMNS) * GLYPH_HEIGHT;
    for (let y = 0; y < GLYPH_HEIGHT; y++) {
      const lean = !leans ? 0 : y < LEAN_ROWS[0] ? 1 : y < LEAN_ROWS[1] ? 0 : -1;
      const dot = (x: number): number => (x - lean >= 0 && x - lean < GLYPH_WIDTH ? glyph[y * GLYPH_WIDTH + x - lean] : 0);
      const line = y === lineRow || (cursor === 1 && CURSOR_ROWS.includes(y));
      for (let x = 0; x < GLYPH_WIDTH; x++) {
        let level = dot(x);
        if (weight === 1 && x > 0) {
          level = Math.max(level, dot(x - 1));
        }
        this.pixels[(top + y) * TEXT_WIDTH + left + x] = levels[line ? 2 : level];
      }
    }
  }
}

/** Trit number `at` of a balanced number, counted from the lowest. */
function balancedTrit(value: number, at: number): number {
  let rest = value;
  for (let i = 0; i < at; i++) {
    rest = Math.round(rest / 3);
  }
  return rest - Math.round(rest / 3) * 3;
}
