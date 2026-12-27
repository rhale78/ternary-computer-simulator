import { describe, expect, it } from 'vitest';
import { addTrits, gateIndex, nextLevel, valueOf } from './logic';

describe('the small machines inside lessons', () => {
  it('read trits, highest first', () => {
    expect(valueOf([1, -1, 0])).toBe(6);
    expect(valueOf([-1, 1, 1])).toBe(-5);
    expect(valueOf([])).toBe(0);
  });

  it('turn a level in a circle: 0, +, -', () => {
    expect([0, 1, -1].map((level) => nextLevel(level as -1 | 0 | 1))).toEqual([1, -1, 0]);
  });

  it('find a row in a gate table; the first input counts fastest', () => {
    expect(gateIndex([-1, -1])).toBe(0);
    expect(gateIndex([0, -1])).toBe(1);
    expect(gateIndex([-1, 0])).toBe(3);
    expect(gateIndex([1, 1])).toBe(8);
  });

  it('add with a carry that is a trit, for all pairs of three trits', () => {
    const levels = [-1, 0, 1] as const;
    const numbers = levels.flatMap((x) => levels.flatMap((y) => levels.map((z) => [x, y, z] as const)));
    for (const a of numbers) {
      for (const b of numbers) {
        const { sum, carries } = addTrits(a, b);
        expect(valueOf(sum) + 27 * (carries[0] ?? 0)).toBe(valueOf(a) + valueOf(b));
      }
    }
  });
});
