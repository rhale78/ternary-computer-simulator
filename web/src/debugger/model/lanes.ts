import type { Jump } from './listing';

export interface LanedJump extends Jump {
  /** 0 is next to the code. */
  lane: number;
}

/**
 * Lanes for the jump arrows that touch the visible rows. Short jumps come first and stay close to the code. Jumps that
 * only pass by, and those for which no lane is left, are not drawn: too many lines say nothing.
 */
export function assignLanes(jumps: readonly Jump[], view: { first: number; last: number }, lanes: number): LanedJump[] {
  const seen = (row: number): boolean => row >= view.first && row <= view.last;
  const length = (jump: Jump): number => Math.abs(jump.from - jump.to);
  const wanted = jumps.filter((jump) => seen(jump.from) || seen(jump.to)).sort((a, b) => length(a) - length(b));
  const taken: { top: number; bottom: number }[][] = Array.from({ length: lanes }, () => []);
  const placed: LanedJump[] = [];
  for (const jump of wanted) {
    const top = Math.min(jump.from, jump.to);
    const bottom = Math.max(jump.from, jump.to);
    const lane = taken.findIndex((used) => used.every((other) => other.bottom < top || other.top > bottom));
    if (lane >= 0) {
      taken[lane].push({ top, bottom });
      placed.push({ ...jump, lane });
    }
  }
  return placed;
}
