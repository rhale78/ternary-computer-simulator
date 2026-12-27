export type Level = -1 | 0 | 1;

export const SIGNS: Record<Level, string> = { [-1]: '-', 0: '0', 1: '+' } as Record<Level, string>;

/** The value of some trits, highest first. */
export const valueOf = (trits: readonly number[]): number => trits.reduce((value, trit) => 3 * value + trit, 0);

/** A click turns a trit in a circle: 0, +, -, 0. */
export const nextLevel = (level: Level): Level => (level === 0 ? 1 : level === 1 ? -1 : 0);

/** Gate tables list the outputs for all inputs, the first input counting fastest, each from - over 0 to +. */
export const gateIndex = (inputs: readonly Level[]): number => inputs.reduce<number>((index, level, i) => index + (level + 1) * 3 ** i, 0);

/** Adds two numbers trit by trit, highest first. carries[i] leaves place i to the left. */
export function addTrits(a: readonly Level[], b: readonly Level[]): { sum: Level[]; carries: Level[] } {
  const sum: Level[] = a.map(() => 0);
  const carries: Level[] = a.map(() => 0);
  let carry = 0;
  for (let i = a.length - 1; i >= 0; i--) {
    const total = (a[i] ?? 0) + (b[i] ?? 0) + carry;
    carry = total > 1 ? 1 : total < -1 ? -1 : 0;
    sum[i] = (total - 3 * carry) as Level;
    carries[i] = carry as Level;
  }
  return { sum, carries };
}
