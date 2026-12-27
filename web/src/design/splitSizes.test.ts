import { expect, it } from 'vitest';
import { moveBorder } from './splitSizes';

const rounded = (sizes: number[]): number[] => sizes.map((size) => Math.round(size * 1000) / 1000);

it('takes from one neighbour and gives to the other', () => {
  expect(rounded(moveBorder([0.25, 0.5, 0.25], 0, 0.1, 0.1))).toEqual([0.35, 0.4, 0.25]);
  expect(rounded(moveBorder([0.25, 0.5, 0.25], 1, -0.2, 0.1))).toEqual([0.25, 0.3, 0.45]);
});

it('stops at the smallest size on both sides', () => {
  expect(rounded(moveBorder([0.5, 0.5], 0, 0.9, 0.2))).toEqual([0.8, 0.2]);
  expect(rounded(moveBorder([0.5, 0.5], 0, -0.9, 0.2))).toEqual([0.2, 0.8]);
});
