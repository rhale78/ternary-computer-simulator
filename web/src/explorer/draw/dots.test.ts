import { describe, expect, it } from 'vitest';
import { cutOut } from './dots';

describe('a stretch cut out of a line', () => {
  const line = [0, 0, 100, 0, 100, 50];
  const cut = (from: number, to: number): number[] => {
    const out = new Float64Array(16);
    return [...out.slice(0, cutOut(line, from, to, out))];
  };

  it('keeps the corners between its ends', () => {
    expect(cut(0, 2)).toEqual(line);
    expect(cut(0.5, 1.5)).toEqual([50, 0, 100, 0, 100, 25]);
    expect(cut(0.25, 0.75)).toEqual([25, 0, 75, 0]);
    expect(cut(1, 2)).toEqual([100, 0, 100, 50]);
  });

  it('runs backwards when the end lies before the start', () => {
    expect(cut(2, 0)).toEqual([100, 50, 100, 0, 0, 0]);
    expect(cut(1.5, 0.5)).toEqual([100, 25, 100, 0, 50, 0]);
  });
});
