import { describe, expect, it } from 'vitest';
import { levelsOf } from './sound';

const speed = (n: number): number => n * 3 ** 16;

describe('the envelope of a voice', () => {
  it('goes one louder, stays or goes one softer at each step, the lowest trit first', () => {
    // + + 0 - at 35.4 ms a step
    const levels = levelsOf(5, 1 + 3 + 0 - 27);
    expect(levels.map((level) => level.volume)).toEqual([6, 7, 6]);
    expect(levels.map((level) => Math.round(level.at * 10_000) / 10)).toEqual([35.4, 70.9, 141.7]);
  });

  it('never leaves 0 to 13, and says nothing where nothing changes', () => {
    expect(levelsOf(12, 1 + 3 + 9).map((level) => level.volume)).toEqual([13]);
    expect(levelsOf(1, -1 - 3 - 9 + 27).map((level) => level.volume)).toEqual([0, 1]);
    expect(levelsOf(7, 0)).toEqual([]);
  });

  it('is three times as fast with each step of the speed downwards', () => {
    const [slow] = levelsOf(5, -1 + speed(4));
    const [quick] = levelsOf(5, -1 + speed(-4));
    expect(slow!.at / quick!.at).toBeCloseTo(3 ** 8);
    expect(quick!.at).toBeCloseTo(2187 / 5_000_000);
  });
});
