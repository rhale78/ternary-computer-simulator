import { describe, expect, it } from 'vitest';
import { CLOCK_POSITIONS, clockAt, formatHz, positionOf } from './clock';

describe('clock slider', () => {
  it('runs from 1 Hz to 100 MHz and ends with as fast as possible', () => {
    expect(clockAt(0)).toBe(1);
    expect(clockAt(CLOCK_POSITIONS - 1)).toBe(100_000_000);
    expect(clockAt(CLOCK_POSITIONS)).toBe(0);
  });

  it('finds its own positions again and the nearest one for other values', () => {
    for (let position = 0; position <= CLOCK_POSITIONS; position++) {
      expect(positionOf(clockAt(position))).toBe(position);
    }
    expect(clockAt(positionOf(4_770_000))).toBe(5_000_000);
  });

  it('gets faster with every step', () => {
    for (let position = 1; position < CLOCK_POSITIONS; position++) {
      expect(clockAt(position)).toBeGreaterThan(clockAt(position - 1));
    }
  });
});

describe('formatHz', () => {
  it.each([
    [0, '0 Hz'],
    [1, '1 Hz'],
    [1.5, '1.5 Hz'],
    [999, '999 Hz'],
    [12_400, '12.4 kHz'],
    [5_000_000, '5 MHz'],
    [4_987_000, '4.99 MHz'],
    [99_960_000, '100 MHz'],
    [999_999, '1 MHz'],
  ])('writes %d as %s', (hz, text) => {
    expect(formatHz(hz)).toBe(text);
  });
});
