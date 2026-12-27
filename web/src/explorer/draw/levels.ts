import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import type { GeoWire, TritRun } from '../layout/types';

/** Level that stands for a whole bus: the sign of its value. */
export function sign(levels: Uint8Array, wire: Pick<GeoWire, 'trits' | 'width'>): number {
  let floating = 0;
  for (let r = wire.trits.length - 1; r >= 0; r--) {
    const [first, count] = wire.trits[r]!;
    for (let t = first + count - 1; t >= first; t--) {
      const level = levels[t]!;
      if (level === LEVEL_PLUS || level === LEVEL_MINUS || level === LEVEL_CONFLICT) {
        return level;
      }
      floating += level === LEVEL_FLOATING ? 1 : 0;
    }
  }
  return floating === wire.width ? LEVEL_FLOATING : LEVEL_ZERO;
}

/**
 * How strongly a wire of one trit is drawn while nothing happens on it. From far away the hundreds of such wires in a
 * large module would hide its buses, so there they step back. `k` is the size of one unit in pixels.
 */
export function atRest(k: number, singles: number): number {
  const crowd = Math.min(1, Math.max(0, (singles - 60) / 60));
  const far = Math.min(1, Math.max(0, (0.6 - k) / 0.25));
  return 1 - 0.5 * crowd * far;
}

/** The strength of one such wire: `fresh` is 1 when it has just changed. A fault or a wire without a driver never steps back. */
export function strengthOf(level: number, rest: number, fresh: number): number {
  return level > LEVEL_PLUS ? 1 : rest + (1 - rest) * fresh;
}

export function valueOf(levels: Uint8Array, { trits }: { trits: readonly TritRun[] }): number | null {
  let value = 0;
  let power = 1;
  for (const [first, count] of trits) {
    for (let t = first; t < first + count; t++) {
      if (levels[t]! > LEVEL_PLUS) {
        return null;
      }
      value += (levels[t]! - 1) * power;
      power *= 3;
    }
  }
  return value;
}
