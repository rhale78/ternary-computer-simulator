import { describe, expect, it } from 'vitest';
import { TRYTE_MAX, WORD_MAX, decimalRoom, formatBase27, formatTrits, formatValue, parseNumber, toTrits, wrap } from './number';

describe('trits', () => {
  it('lists the highest trit first', () => {
    expect(toTrits(5, 4)).toEqual([0, 1, -1, -1]);
    expect(formatTrits(5, 4)).toBe('0+--');
    expect(formatTrits(-5, 4)).toBe('0-++');
  });

  it('groups from the right', () => {
    expect(formatTrits(0, 9, 3)).toBe('000 000 000');
    expect(formatTrits(13, 4, 3)).toBe('0 +++');
  });

  it('reaches exactly the ends of a tryte and a word', () => {
    expect(formatTrits(TRYTE_MAX, 9)).toBe('+++++++++');
    expect(formatTrits(-WORD_MAX, 18)).toBe('-'.repeat(18));
  });

  it('wraps around like the hardware', () => {
    expect(wrap(TRYTE_MAX + 1, 9)).toBe(-TRYTE_MAX);
    expect(wrap(-WORD_MAX - 1, 18)).toBe(WORD_MAX);
    expect(wrap(7, 9)).toBe(7);
  });
});

describe('base 27', () => {
  it('uses M to Z for -13 to -1 and A to D for 10 to 13', () => {
    expect(formatBase27(-13, 1)).toBe('M');
    expect(formatBase27(-1, 1)).toBe('Z');
    expect(formatBase27(13, 1)).toBe('D');
    expect(formatBase27(27 - 13, 3)).toBe('01M');
  });
});

describe('parseNumber', () => {
  it.each([
    ['42', 42],
    ['-42', -42],
    ['+7', 7],
    ['0t1T0', 6],
    ['0t+-0', 6],
    ['0t110', 12],
    ['0t--', -4],
    ['0tT0', -3],
    ['0z01M', 14],
    ['0z01m', 14],
    ['0x1F', 31],
    ['-0x1F', -31],
    ['1,594,323', 1594323],
    ["'A'", 65],
    ["'\\n'", 10],
    ['  8 ', 8],
  ])('reads %s', (text, value) => {
    expect(parseNumber(text)).toBe(value);
  });

  it.each(['', '-', '0t', '0t2', '0zE', '4x', '1.5', "'ab'", '0x', '1,2', '0t1-0', '0t0+-', '0t+1', '0t-T'])('refuses %s', (text) => {
    expect(parseNumber(text)).toBeNull();
  });

  it('writes trits that the assembler takes: signs are digits only behind a sign', () => {
    expect(formatValue(5, 9, 'trits', true)).toBe('0t+--');
    expect(formatValue(-3, 9, 'trits', true)).toBe('0t-0');
    expect(formatValue(0, 9, 'trits', true)).toBe('0t0');
    expect(formatValue(5, 9, 'trits')).toBe('000000+--');
  });

  it('reads back everything it can write', () => {
    for (const value of [0, 1, -1, 40, -9841, 9841, 193710244, -193710244, 123456]) {
      for (const format of ['decimal', 'trits', 'base27'] as const) {
        expect(parseNumber(formatValue(value, 18, format, true))).toBe(value);
      }
    }
  });
});

it('knows how much room the longest number of a wire takes', () => {
  expect([1, 2, 9, 18, 27].map(decimalRoom)).toEqual([2, 2, 6, 12, 18]);
  expect((-193_710_244).toLocaleString('en-US')).toHaveLength(decimalRoom(18));
});
