import { describe, expect, it } from 'vitest';
import { pack } from '../../text/packed';
import { dataOf, keyOf, offsetOf, readEntries, sizeOf, valueOf, windowsFor, type EntryType, type MapEntry } from './model';

const entry = (type: EntryType, length: number | null = null): MapEntry => ({ id: '1', name: 'x', at: '5', type, length });
const memory = (...values: number[]): Int16Array => Int16Array.from(values);

describe('the memory map', () => {
  it('is kept under a key that the server accepts', () => {
    expect(keyOf('PACK.EXE')).toBe('memory-map.PACK.EXE');
    expect(keyOf('two words/ä')).toBe('memory-map.TWO_WORDS__');
    expect(keyOf('x'.repeat(300)).length).toBeLessThanOrEqual(100);
  });

  it('drops what is damaged in the saved list', () => {
    const good = { id: 'a', name: 'n', at: '+5', type: 'word', length: null };
    expect(readEntries({ entries: [good, { ...good, id: 'b', type: 'poem' }, 7, { ...good, id: 'c', length: -2 }] })).toEqual([good]);
    expect(readEntries(null)).toEqual([]);
    expect(readEntries({ entries: 'x' })).toEqual([]);
  });

  it('knows how much memory an entry needs', () => {
    expect((['tryte', 'word', 'float', 'tcd'] as const).map((type) => sizeOf(entry(type)))).toEqual([1, 2, 2, 2]);
    expect(sizeOf(entry('words', 5))).toBe(10);
    expect(sizeOf(entry('unicode', 12))).toBe(12);
    expect(sizeOf(entry('unicode'))).toBe(400);
  });

  it('shows values the way the type says', () => {
    expect(valueOf(entry('tryte'), memory(-7))).toEqual({ text: '-7', length: 1 });
    expect(valueOf(entry('word'), memory(1, 1))).toEqual({ text: '19,684', length: 2 });
    expect(valueOf(entry('words', 3), memory(1, 0, 2, 0, -3, 0))).toEqual({ text: '1  2  -3', length: 6 });
    const float = (exponent: number, mantissa: number): Int16Array => {
      const word = exponent * 3 ** 14 + mantissa;
      const high = Math.round(word / 19683);
      return memory(word - high * 19683, high);
    };
    expect(valueOf(entry('float'), float(0, 3 ** 13)).text).toBe('1');
    expect(valueOf(entry('float'), float(-1, -(3 ** 13))).text).toBe('-0.3333333');
    expect(valueOf(entry('tcd'), memory(1 * 729 + 2 * 27 + 3, 4)).text).toBe('4,123');
    expect(valueOf(entry('tcd'), memory(-5, 0)).text).toBe('-5');
    expect(valueOf(entry('tcd'), memory(12, 0)).text).toBe('no coded number');
  });

  it('reads texts to their end, or as far as it is told', () => {
    expect(valueOf(entry('upper'), memory(...pack('HELLO', 'upper'), 5))).toEqual({ text: '"HELLO"', length: 3 });
    expect(valueOf(entry('unicode', 3), memory(65, 66, 67))).toEqual({ text: '"ABC"', length: 3 });
    expect(valueOf(entry('self'), memory(-3280, 0, -6406, -6520, 25, 0))).toEqual({ text: '"TERNARY"', length: 6 });
    expect(valueOf(entry('unicode'), memory(0))).toEqual({ text: '""', length: 1 });
    expect(valueOf(entry('digits'), memory(-5))).toEqual({ text: 'no text of this kind', length: 1 });
  });

  it('describes an entry as a program describes its data', () => {
    const groups = (type: EntryType, length: number | null = null) => dataOf(entry(type, length), 7, { address: 7, trytes: memory(...pack('HELLO', 'upper'), 5) }).groups;
    expect(groups('words', 4)).toEqual([{ kind: 'word', count: 4 }]);
    expect(groups('float')).toEqual([{ kind: 'float', count: 1 }]);
    expect(groups('upper')).toEqual([{ kind: 'upper', count: 3 }]);
    expect(groups('unicode', 9)).toEqual([{ kind: 'unicode', count: 9 }]);
    expect(dataOf(entry('ascii'), 7, null).groups).toEqual([{ kind: 'ascii', count: 1 }]);
  });

  it('takes places inside the program that move with it', () => {
    expect(offsetOf('+120')).toBe(120);
    expect(offsetOf(' + 12 ')).toBe(12);
    expect(offsetOf('main+3')).toBeNull();
    expect(offsetOf('120')).toBeNull();
  });

  it('asks for few windows, however many entries there are', () => {
    expect(windowsFor([{ first: 100, count: 5 }, { first: 0, count: 10 }, { first: 104, count: 20 }])).toEqual([{ address: 0, count: 10 }, { address: 100, count: 24 }]);
    const many = Array.from({ length: 100 }, (_, i) => ({ first: i * 50, count: 2 }));
    const windows = windowsFor(many);
    expect(windows.length).toBeLessThanOrEqual(12);
    expect(many.every(({ first, count }) => windows.some((window) => first >= window.address && first + count <= window.address + window.count))).toBe(true);
    expect(windowsFor([{ first: 0, count: 3 }, { first: 50_000, count: 3 }]).every((window) => window.count <= 6561)).toBe(true);
    // Too far apart for the windows there are: the last ones are left out.
    expect(windowsFor(Array.from({ length: 40 }, (_, i) => ({ first: i * 20_000, count: 1 })))).toHaveLength(12);
  });
});
