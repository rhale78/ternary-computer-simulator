import { describe, expect, it } from 'vitest';
import { supplyStubs } from './filters';

describe('wires that leave together with the small parts', () => {
  // A capacitor at (10, 10) with a pin at its top, and a chip at (100, 10) with a pin on its left.
  const ends = [10, 8, 100, 20];
  const capacitor = [10, 8];

  it('takes a supply wire that starts or ends at a small part', () => {
    expect(supplyStubs([{ power: true, points: [10, 2, 10, 8] }], [capacitor])).toEqual([true]);
    expect(supplyStubs([{ power: true, points: [10, 8, 10, 4, 14, 4] }], [capacitor])).toEqual([true]);
  });

  it('leaves the supply of a chip and every signal alone', () => {
    expect(supplyStubs([{ power: true, points: [90, 20, 100, 20] }, { power: false, points: ends }], [capacitor])).toEqual([false, false]);
  });

  it('does not take a wire that only passes by', () => {
    expect(supplyStubs([{ power: true, points: [0, 8, 10, 8, 40, 8] }], [capacitor])).toEqual([false]);
  });
});
