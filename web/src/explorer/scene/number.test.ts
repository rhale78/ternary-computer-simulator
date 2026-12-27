import { describe, expect, it } from 'vitest';
import { lettersOf, numberText } from './number';
import { valueOf } from '../draw/levels';

const levels = Uint8Array.from([2, 0, 1, 2, 3, 1, 1, 1, 1]);

describe('the number of a bus as text', () => {
  it('follows the number setting', () => {
    const trits: [number, number][] = [[0, 4]];
    // +0-+ from the highest trit: 27 - 3 + 1.
    expect(valueOf(levels, { trits })).toBe(25);
    expect(numberText(levels, trits, 4, 'decimal')).toBe('25');
    expect(numberText(levels, trits, 4, 'trits')).toBe('+0-+');
    expect(numberText(levels, trits, 4, 'base27')).toBe('1Y');
  });

  it('says when a value is not known, which is not the same as nobody drives it', () => {
    expect(numberText(Uint8Array.from([5, 5]), [[0, 2]], 2, 'decimal')).toBe('?');
    expect(numberText(Uint8Array.from([3, 5]), [[0, 2]], 2, 'decimal')).toBe('~');
  });

  it('puts commas into long decimals', () => {
    expect(numberText(new Uint8Array(18).fill(0), [[0, 18]], 18, 'decimal')).toBe('-193,710,244');
  });

  it('is a wave while nobody drives the bus', () => {
    expect(numberText(levels, [[1, 5]], 5, 'decimal')).toBe('~');
  });

  describe('on a bus of three trytes', () => {
    /** Levels of a value, lowest trit first. */
    const trytes = (...values: number[]): Uint8Array =>
      Uint8Array.from(values.flatMap((value) => {
        let rest = value;
        return Array.from({ length: 9 }, () => {
          const trit = ((((rest + 1) % 3) + 3) % 3) - 1;
          rest = (rest - trit) / 3;
          return trit + 1;
        });
      }));
    const whole: [number, number][] = [[0, 27]];

    it('is the instruction, because one number of 27 trits says nothing', () => {
      // -1 6 1 4: the short form of ADD with B and E (docs/spec/01-isa.md).
      expect(numberText(trytes(-6561 + 6 * 81 + 9 + 4, 5, -9), whole, 27, 'decimal', true)).toBe('ADD B, E');
    });

    it('writes the way of a jump as a short number', () => {
      // 0 -5 0 2: JLT with one tryte for the way.
      expect(numberText(trytes(-5 * 81 + 2, -23, 0), whole, 27, 'decimal', true)).toBe('JLT -23');
      expect(numberText(trytes(-5 * 81 + 2, 40, 0), whole, 27, 'decimal', true)).toBe('JLT +40');
    });

    it('is the three trytes where the bus carries something else', () => {
      expect(numberText(trytes(1234, -9841, 7), whole, 27, 'decimal', false)).toBe('1234|-9841|7');
      expect(numberText(trytes(0, 0, 0), whole, 27, 'decimal', true)).toBe('0|0|0');
      expect(lettersOf(27, 'decimal')).toBe('-9841|-9841|-9841'.length);
    });

    it('stays the number itself in the other notations', () => {
      expect(numberText(trytes(0, 0, 1), whole, 27, 'trits', true)).toBe('00000000+000000000000000000');
    });
  });

  it('knows how long the text can get', () => {
    expect(lettersOf(18, 'decimal')).toBe('-193,710,244'.length);
    expect(lettersOf(18, 'trits')).toBe(18);
    expect(lettersOf(18, 'base27')).toBe(6);
  });
});
