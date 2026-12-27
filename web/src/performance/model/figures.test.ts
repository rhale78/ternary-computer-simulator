import { describe, expect, it } from 'vitest';
import type { Counters } from '../../net/protocol';
import { difference, NO_COUNTERS, niceMax, rate, topMix, withGap } from './figures';

const counters = (some: Partial<Counters>): Counters => ({ ...NO_COUNTERS, ...some });

describe('figures of one stretch of time', () => {
  it('subtracts the counters of two moments', () => {
    expect(difference(counters({ cycles: 100, branches: 4 }), counters({ cycles: 250, branches: 5 }))).toEqual(counters({ cycles: 150, branches: 1 }));
  });
  it('starts again after a reset', () => {
    expect(difference(counters({ cycles: 900 }), counters({ cycles: 20 }))).toEqual(counters({ cycles: 20 }));
  });
  it('subtracts cause by cause', () => {
    const causes = (first: number, second: number): number[] => [first, second, ...Array<number>(10).fill(0)];
    expect(difference(counters({ cycles: 10, causes: causes(4, 6) }), counters({ cycles: 30, causes: causes(9, 21) })).causes).toEqual(causes(5, 15));
  });
  it('gives rates only where something was counted', () => {
    expect(rate(3, 4)).toBe(0.75);
    expect(rate(0, 0)).toBeNull();
  });
});

describe('the chart', () => {
  it('ends its scale at a round number', () => {
    expect([0, 0.7, 1.4, 2, 2.1, 4.4, 7, 13].map(niceMax)).toEqual([1, 1, 2, 2, 5, 5, 10, 20]);
  });
});

it('keeps the most frequent instructions and adds up the rest', () => {
  const mix = [
    { name: 'LD', share: 0.5 },
    { name: 'ADD', share: 0.3 },
    { name: 'ST', share: 0.15 },
    { name: 'JMP', share: 0.05 },
  ];
  expect(topMix(mix, 2)).toEqual([mix[0], mix[1], { name: '2 others', share: 0.2 }]);
  expect(topMix(mix, 4)).toEqual(mix);
});

describe('the samples of the chart', () => {
  const sample = (cycles: number) => counters({ cycles });
  it('keep their distance in time when nobody measured for a while', () => {
    expect(withGap([sample(1), sample(2)], 1500, 500, 240)).toEqual([sample(1), sample(2), null, null, null]);
    expect(withGap([sample(1)], 200, 500, 240)).toEqual([sample(1)]);
    expect(withGap([], 5000, 500, 240)).toEqual([]);
  });
  it('are forgotten after the time the chart covers', () => {
    expect(withGap([sample(1)], 500 * 1000, 500, 240)).toEqual([]);
    expect(withGap([sample(1), sample(2)], 500 * 3, 500, 4)).toEqual([sample(2), null, null, null]);
  });
});
