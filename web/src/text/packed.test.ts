import { describe, expect, it } from 'vitest';
import shared from '../../../tests/shared/packed-text.json';
import { cellTexts, markText, MOST_CHARACTERS, pack, PACKINGS, unpack, type Packing } from './packed';

const tryte = (code: number): number => (code > 9841 ? code - 19683 : code);

describe('packed text', () => {
  it('writes and reads the cases that C#, C and this page share', () => {
    expect(shared.plain.length).toBeGreaterThan(40);
    for (const { packing, text, trytes } of shared.plain) {
      expect(pack(text, packing as Packing), `${packing} ${text}`).toEqual(trytes);
      expect(unpack([...trytes, 77, 77], packing as Packing), `${packing} ${text}`).toEqual({ text, length: trytes.length, complete: true });
    }
  });

  it('follows a text that names its packings', () => {
    for (const { parts, trytes } of shared.mixed) {
      expect(unpack(trytes, 'base64dense')).toEqual({ text: parts.map((part) => part[1]).join(''), length: trytes.length, complete: true });
    }
  });

  it('repeats a group as often as its mark says', () => {
    expect(unpack([tryte(128 * 49 + 49), tryte(17050), 0], 'ascii')).toEqual({ text: '1'.repeat(100), length: 3, complete: true });
  });

  it('names a character that a packing does not have', () => {
    expect(() => pack('AbC', 'upper')).toThrow("'b'");
    expect(() => pack('ABC   DEF', 'upper')).toThrow('Three blanks');
    expect(() => pack('\u{1f600}', 'unicode')).toThrow('U+1F600');
  });

  it('reads any memory without failing, never past its end', () => {
    let seed = 5;
    const random = (below: number): number => (seed = (seed * 48271) % 2147483647) % below;
    for (let i = 0; i < 20_000; i++) {
      const trytes = Array.from({ length: random(12) }, () => random(19683) - 9841);
      const { length } = unpack(trytes, PACKINGS[random(10)]);
      expect(length).toBeLessThanOrEqual(trytes.length);
    }
    expect(unpack([5, 6], 'unicode').complete).toBe(false);
  });

  it('is not impressed by hostile memory', () => {
    expect(unpack(Array.from({ length: 600_000 }, (_, i) => (i % 2 ? 0 : tryte(16400))), 'base64dense').complete).toBe(false);
    const text = unpack(Array.from({ length: 200_000 }, (_, i) => (i % 2 ? tryte(19186) : 8385)), 'ascii');
    expect(text.complete).toBe(false);
    expect(text.text.length).toBeLessThanOrEqual(MOST_CHARACTERS);
  });
});

describe('text cell by cell', () => {
  it('shows what each tryte carries', () => {
    expect(cellTexts(pack('TERNARY', 'upper'), 'upper')).toEqual(['TER', 'NAR', 'Y  ', '']);
    expect(cellTexts(pack('Hey', 'ascii'), 'ascii')).toEqual(['He', 'y', '']);
    expect(cellTexts(pack('19871225', 'digits'), 'digits')).toEqual(['1987', '1225', '']);
    expect(cellTexts([65, null, 7, -5], 'unicode')).toEqual(['A', '', '·', '·']);
  });

  it('puts groups of several trytes together from the place where the reader stands', () => {
    const trytes = pack('TERNARY', 'base64dense');
    expect(cellTexts(trytes, 'base64dense')).toEqual(['TE', 'RN', 'ARY', '']);
    expect(cellTexts([9, 9, ...trytes], 'base64dense', 2).slice(2)).toEqual(['TE', 'RN', 'ARY', '']);
    expect(cellTexts(pack('ABCDEFG', 'bytes'), 'bytes')).toEqual(['AB', 'CD', 'EF', 'G', '']);
    expect(cellTexts(pack('h\u{1f600}', 'wide'), 'wide')).toEqual(['h', '', '\u{1f600}', '', '', '']);
  });

  it('shows marks as marks and explains them', () => {
    expect(cellTexts([tryte(16403), 0], 'ascii')).toEqual(['#', '']);
    expect(markText(tryte(16403), 0)).toBe('Mark: capital letters until the end');
    expect(markText(tryte(16407), 2)).toBe('Mark: digits in the next 2 trytes');
    expect(markText(tryte(16387), 0)).toBe('Mark: the end, the last group has only 3 characters');
    expect(markText(tryte(17012), 0)).toBe('Mark: the group before it, 12 times');
    expect(markText(5, 0)).toBeNull();
    expect(markText(tryte(16390 + 5), 0)).toBeNull();
  });
});
