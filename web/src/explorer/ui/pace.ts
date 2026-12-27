/** Clock rates between which the electrons turn from single dots one can follow into a calm shimmer. */
const SLOW = 4;
const FAST = 120;

/** 1: every electron can be followed. 0: only a shimmer, because far more happens than a picture could show. */
export function paceOf(running: boolean, clockHz: number, actualHz: number): number {
  if (!running) {
    return 1;
  }
  const hz = clockHz > 0 ? Math.min(clockHz, actualHz || clockHz) : actualHz || FAST;
  return 1 - Math.min(1, Math.max(0, Math.log(hz / SLOW) / Math.log(FAST / SLOW)));
}
