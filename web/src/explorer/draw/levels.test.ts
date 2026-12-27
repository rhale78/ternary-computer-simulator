import { describe, expect, it } from 'vitest';
import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { atRest, strengthOf } from './levels';

describe('single wires at rest', () => {
  it('are drawn at full strength in a module with few of them, from any distance', () => {
    expect([0.1, 0.3, 0.6, 2].map((k) => atRest(k, 40))).toEqual([1, 1, 1, 1]);
  });

  it('step back behind the buses when a module full of them is seen from far away', () => {
    expect(atRest(0.32, 250)).toBeGreaterThanOrEqual(0.4);
    expect(atRest(0.32, 250)).toBeLessThanOrEqual(0.55);
  });

  it('come back without a jump as the camera comes closer', () => {
    const strengths = Array.from({ length: 60 }, (_, i) => atRest(0.2 + i * 0.01, 250));
    strengths.slice(1).forEach((s, i) => {
      expect(s).toBeGreaterThanOrEqual(strengths[i]!);
      expect(s - strengths[i]!).toBeLessThan(0.05);
    });
    expect(strengths.at(-1)).toBe(1);
  });

  it('light up when they change and then fade', () => {
    for (const level of [LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS]) {
      expect([1, 0.5, 0].map((fresh) => strengthOf(level, 0.5, fresh))).toEqual([1, 0.75, 0.5]);
    }
  });

  it('never step back when something is wrong with them', () => {
    expect([LEVEL_CONFLICT, LEVEL_FLOATING].map((level) => strengthOf(level, 0.5, 0))).toEqual([1, 1]);
  });
});
