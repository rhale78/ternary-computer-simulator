import { describe, expect, it } from 'vitest';
import type { DataDto, DataKind } from '../../net/protocol';
import { pack } from '../../text/packed';
import { dataText, describeTyped, encodeFloat, parseTyped, sizeOfData, typedCells, typeText, variablesOf } from './typed';

const UNIT = 3 ** 14;
const word = (value: number): number[] => {
  const high = Math.round(value / 19683);
  return [value - high * 19683, high];
};
const data = (address: number, groups: [DataKind, number][], repeat = 1, name: string | null = 'x'): DataDto => ({
  name,
  address,
  repeat,
  groups: groups.map(([kind, count]) => ({ kind, count })),
});
const picture = (address: number, ...trytes: number[]) => ({ address, trytes: Int16Array.from(trytes) });
const texts = (...args: Parameters<typeof typedCells>): string[] => typedCells(...args).map((cell) => cell?.text ?? '-');

describe('memory shown by the types of the program', () => {
  it('writes a value once, in the first of its trytes, and leaves the rest alone', () => {
    const memory = picture(100, 5, ...word(-193_710_244), ...word(2 * UNIT), 7);
    expect(texts(memory, [data(101, [['word', 1], ['float', 1]])])).toEqual(['-', '-193710244', '', '0', '', '-']);
    expect(typedCells(memory, [data(101, [['word', 2]])])[1]).toEqual({ text: '-193710244', kind: 'word' });
  });

  it('shows characters, and what is none as C writes it', () => {
    expect(texts(picture(0, 72, 105, 32, 10, 9, 0, 92, 7, -3), [data(0, [['char', 9]])])).toEqual(['H', 'i', '␣', '\\n', '\\t', '\\0', '\\\\', '\\7', '\\-3']);
  });

  it('knows floats, coded decimals, trits and addresses', () => {
    const memory = picture(0, ...word(1_594_323), ...word(1 * 729 + 2 * 27 + 3), 1, 0, -1, 5, ...word(1234));
    expect(texts(memory, [data(0, [['float', 1], ['tcd', 1], ['trit', 4], ['pointer', 1]])])).toEqual(['1', '', '123', '', '+', '0', '-', '5', '→1234', '']);
  });

  it('does not show digits that a float does not have', () => {
    expect(texts(picture(0, ...word(encodeFloat(0.5)!), ...word(encodeFloat(3.14159)!)), [data(0, [['float', 2]])])).toEqual(['0.5', '', '3.14159', '']);
  });

  it('keeps every float short enough for its two cells', () => {
    for (const value of [-1.234567e-12, 123456.7, -9_999_999, 1.7e19, 1 / 3]) {
      const [text] = texts(picture(0, ...word(encodeFloat(value)!)), [data(0, [['float', 1]])]);
      expect(text.length).toBeLessThanOrEqual(11);
      expect(Math.abs(Number(text) / value - 1)).toBeLessThan(0.001);
    }
  });

  it('goes through the elements of a table, also when it begins above the picture', () => {
    const people = data(0, [['char', 2], ['word', 1]], 1000);
    // Element 25 begins at 100.
    expect(texts(picture(99, 0, 65, 66, ...word(41), 67, 68, ...word(42)), [people])).toEqual(['', 'A', 'B', '41', '', 'C', 'D', '42', '']);
    expect(texts(picture(4000, 1, 2), [people])).toEqual(['-', '-']);
  });

  it('reads packed texts from their beginning', () => {
    const packed = pack('HELLO WORLD', 'upper');
    expect(texts(picture(10, ...packed), [data(10, [['upper', packed.length]])]).join('')).toBe('HELLO WORLD ');
    expect(texts(picture(11, ...packed.slice(1)), [data(10, [['upper', packed.length]])]).join('')).toBe('LO WORLD ');
  });

  it('lets the later description win, which is the map of the user', () => {
    expect(texts(picture(0, 65, 0), [data(0, [['word', 1]]), data(0, [['char', 2]])])).toEqual(['A', '\\0']);
  });

  it('says what the marked tryte belongs to', () => {
    const memory = picture(0, 66, 111, 98, 0, 0, ...word(41), 65, 100, 97, 0, 0, ...word(36));
    const people = data(0, [['char', 5], ['word', 1]], 2, 'people');
    expect(describeTyped(memory, [people], 1)).toEqual({ first: 0, size: 5, kind: 'char', what: 'people, 1 of 2, char 2 of 5', value: '"Bob"' });
    expect(describeTyped(memory, [people], 13)).toEqual({ first: 12, size: 2, kind: 'word', what: 'people, 2 of 2, word', value: '36' });
    expect(describeTyped(memory, [data(5, [['word', 1]], 1, null)], 6)).toEqual({ first: 5, size: 2, kind: 'word', what: 'word', value: '41' });
    expect(describeTyped(memory, [people], 20)).toBeNull();
  });

  it('lists what the author named before what the compiler named', () => {
    const names = (...list: (string | null)[]) => variablesOf(list.map((name, i) => data(i, [['word', 1]], 1, name))).map((item) => item.name);
    expect(names('__str_1', 'count', null, '__heap', 'next')).toEqual(['count', 'next', '__str_1', '__heap']);
  });

  it('names a type in one line', () => {
    expect(typeText(data(0, [['word', 12]]))).toBe('word × 12');
    expect(typeText(data(0, [['char', 10], ['pointer', 1]], 5))).toBe('5 × (char × 10, address)');
    expect(typeText(data(0, [['ascii', 4]]))).toBe('ascii text × 4');
  });

  it('gives a whole variable on one line', () => {
    const memory = Int16Array.from([66, 111, 98, 0, 0, ...word(41), 65, 100, 97, 0, 0, ...word(36)]);
    const people = data(0, [['char', 5], ['word', 1]], 2);
    expect(sizeOfData(people)).toBe(14);
    expect(dataText(people, memory)).toBe('{"Bob", 41} {"Ada", 36}');
    expect(dataText(data(0, [['word', 3]]), Int16Array.from([...word(1), ...word(-2), ...word(3)]))).toBe('1  -2  3');
    expect(dataText(data(0, [['word', 300]]), Int16Array.from([...word(1), ...word(2)]))).toBe('1  2 ...');
    expect(dataText(data(0, [['char', 1]]), Int16Array.from([65]))).toBe("'A' 65");
  });
});

describe('typing a new value', () => {
  it('writes floats as the computer does', () => {
    // The same cases as in TernaryFloatTests.cs.
    expect([0, 1, 3, 9, 0.5, 1.5, 2, 1000, 1e-30].map(encodeFloat)).toEqual([
      0, 1_594_323, 1_594_323 + UNIT, 1_594_323 + 2 * UNIT, 2_391_484 - UNIT, 2_391_484, 1_062_882 + UNIT, 2_187_000 + 6 * UNIT, 0,
    ]);
    expect(encodeFloat(1e30)).toBeNull();
    expect(encodeFloat(-1)).toBe(-1_594_323);
  });

  it('turns text into the trytes of the kind', () => {
    expect(parseTyped('word', '-193710244')).toEqual(word(-193_710_244));
    expect(parseTyped('pointer', '→1234')).toEqual(word(1234));
    expect(parseTyped('float', '1.5')).toEqual(word(2_391_484));
    expect(parseTyped('tcd', '-1995')).toEqual(word(-(19683 + 9 * 729 + 9 * 27 + 5)));
    expect(parseTyped('trit', '-')).toEqual([-1]);
    expect(parseTyped('char', 'Hi')).toEqual([72, 105]);
    expect(parseTyped('char', '\\0')).toEqual([0]);
    expect(parseTyped('char', '\\n')).toEqual([10]);
    expect(parseTyped('tryte', '12')).toEqual([12]);
  });

  it('refuses what does not fit', () => {
    for (const [kind, text] of [['word', '193710245'], ['word', 'x y'], ['float', 'abc'], ['float', ''], ['tcd', '1000000'], ['tcd', '1.5'], ['trit', '2'], ['tryte', '9842'], ['char', ''], ['upper', 'AB']] as const) {
      expect(parseTyped(kind, text), `${kind} ${text}`).toBeNull();
    }
  });
});
