/** Balanced ternary for the diagrams: numbers to level codes (0, 1, 2 for -, 0, +) and back. */

/** Rounds half away from nothing: the quotient of a balanced division by a power of three. */
export const upper = (value: number, power: number): number => Math.round(value / power);

/** The low trits that belong to `upper`. */
export const lower = (value: number, power: number): number => value - upper(value, power) * power;

/** Level codes of a balanced number, lowest trit first. */
export function digits(value: number, width: number): Uint8Array {
  const levels = new Uint8Array(width);
  let rest = value;
  for (let i = 0; i < width; i++) {
    const digit = rest - 3 * Math.round(rest / 3);
    levels[i] = digit + 1;
    rest = Math.round((rest - digit) / 3);
  }
  return levels;
}

/** Where a balanced number lies in its range, from 0 at the lowest to 1 at the highest: the middle of its line. */
export const share = (value: number, count: number): number => (value + (count - 1) / 2 + 0.5) / count;
