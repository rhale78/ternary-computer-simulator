import { describe, expect, it } from 'vitest';
import { GLYPH_HEIGHT, GLYPH_WIDTH, characterRom, glyphPixels, glyphRows, hasGlyph } from './glyphs';

const range = (from: number, to: number): number[] => Array.from({ length: to - from + 1 }, (_, i) => from + i);
const OFF = 0;
const HALF = 1;
const FULL = 2;
const row = (code: number, y: number): number[] => [...glyphPixels(code).slice(y * GLYPH_WIDTH, (y + 1) * GLYPH_WIDTH)];
const column = (code: number, x: number): number[] => range(0, GLYPH_HEIGHT - 1).map((y) => glyphPixels(code)[y * GLYPH_WIDTH + x]);

describe('Tern 9x16', () => {
  it.each([
    ['ASCII', range(32, 126)],
    ['Latin-1', range(160, 255)],
    ['Greek', [...'ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩαβγδεζηθικλμνξοπρςστυφχψωάέήίόύώ'].map((c) => c.codePointAt(0) ?? 0)],
    ['Russian and Ukrainian', [...range(0x410, 0x44f), ...[...'ЁёЄєІіЇїҐґ'].map((c) => c.codePointAt(0) ?? 0)]],
    ['European letters', [...'ĂăĄąĆćČčĎďĐđĒēĖėĘęĚěĞğĢģĪīĮįİıĶķĹĺĻļĽľŁłŃńŅņŇňŌōŐőŒœŔŕŘřŚśŞşŠšŢţŤťŪūŮůŰűŲųŴŵŶŷŸŹźŻżŽž'].map((c) => c.codePointAt(0) ?? 0)],
    ['arrows and mathematics', [...'←↑→↓↔↕⇒⇔≤≥≠≈≡−×÷±∞√∑∏∫∂∈∩∪∧∨¬∀∃⊕⊗·…–—‘’“”•€'].map((c) => c.codePointAt(0) ?? 0)],
    ['lines and blocks', range(0x2500, 0x259f)],
  ])('has %s', (_, codes) => {
    expect(codes.filter((code) => !hasGlyph(code)).map((code) => String.fromCodePoint(code))).toEqual([]);
  });

  it('is a ternary ROM: sixteen 9-trit rows per character, highest trit on the left', () => {
    const rom = characterRom();
    for (const [code, rows] of rom) {
      expect(rows).toHaveLength(16);
      expect(Math.max(...rows.map(Math.abs))).toBeLessThanOrEqual(9841);
      expect(code).toBeLessThanOrEqual(9841);
    }
    expect([...glyphRows(32)].every((value) => value === -9841)).toBe(true);
    // The underscore is a full line in row 13.
    expect(glyphRows(0x5f)[13]).toBe(9841);
    expect(row(0x5f, 13)).toEqual(Array(9).fill(FULL));
  });

  it('shows a box for characters it does not know', () => {
    expect([...glyphPixels(9000)]).toEqual([...glyphPixels(0xfffd)]);
  });

  it('draws every printable character differently from its neighbours', () => {
    const seen = new Map<string, number>();
    for (const code of range(32, 126)) {
      const key = glyphPixels(code).join('');
      expect(seen.get(key), String.fromCharCode(code)).toBeUndefined();
      seen.set(key, code);
    }
  });
});

describe('line drawing joins', () => {
  // up, right, down, left for a sample of every kind.
  const right = [0x2500, 0x250c, 0x251c, 0x253c, 0x2550, 0x2554, 0x2560, 0x256c, 0x2501, 0x250f, 0x254b, 0x256d, 0x2552, 0x2553];
  const pair: Record<number, number> = {
    0x2500: 0x2500, 0x250c: 0x2510, 0x251c: 0x2524, 0x253c: 0x2500, 0x2550: 0x2550, 0x2554: 0x2557, 0x2560: 0x2563,
    0x256c: 0x2550, 0x2501: 0x2501, 0x250f: 0x2513, 0x254b: 0x2501, 0x256d: 0x256e, 0x2552: 0x2555, 0x2553: 0x2556,
  };
  it.each(right)('sideways from %i', (code) => {
    expect(column(code, 8)).toEqual(column(pair[code], 0));
    expect(column(code, 8)).toContain(FULL);
  });

  it.each([
    [0x2502, 0x2502], [0x250c, 0x2514], [0x2552, 0x2558], [0x2551, 0x2551], [0x2554, 0x255a], [0x2503, 0x2503], [0x250f, 0x2517], [0x256d, 0x2570], [0x256c, 0x2551],
  ])('downward from %i to %i', (above, below) => {
    expect(row(above, 15)).toEqual(row(below, 0));
    expect(row(above, 15)).toContain(FULL);
  });

  it('keeps the inside of double lines open', () => {
    expect(row(0x2551, 4)).toEqual([OFF, OFF, OFF, FULL, OFF, FULL, OFF, OFF, OFF]);
    expect(glyphPixels(0x256c)[7 * 9 + 4]).toBe(OFF);
    expect(glyphPixels(0x2554)[7 * 9 + 4]).toBe(OFF);
    expect(glyphPixels(0x2554)[6 * 9 + 3]).toBe(FULL);
  });

  it('splits the odd middle column of half blocks fairly', () => {
    expect(row(0x258c, 0)).toEqual([FULL, FULL, FULL, FULL, HALF, OFF, OFF, OFF, OFF]);
    expect(row(0x2590, 0)).toEqual([OFF, OFF, OFF, OFF, HALF, FULL, FULL, FULL, FULL]);
    expect([...glyphPixels(0x2592)].every((level) => level === HALF)).toBe(true);
    expect([...glyphPixels(0x2588)].every((level) => level === FULL)).toBe(true);
  });
});
