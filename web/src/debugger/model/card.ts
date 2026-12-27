import type { Change, PlaceKind, Trit } from '../../net/protocol';
import { signOf } from './changes';

/** same: written, but with the value that was there already. */
export function outcomeOf(change: Change): 'changed' | 'same' | 'unknown' {
  if (change.before === null || change.after === null) {
    return 'unknown';
  }
  return change.before === change.after ? 'same' : 'changed';
}

export const showValue = (value: number | null, kind: PlaceKind): string =>
  value === null ? '?' : kind === 'flag' ? signOf(value as Trit) : value.toLocaleString('en-US');

/** How long ago an execution was, counted in instructions. */
export function ageText(done: number, now: number): string {
  const age = now - done;
  if (age < 0) {
    return 'before the step back';
  }
  return age === 0 ? 'just now' : `${age.toLocaleString('en-US')} instruction${age === 1 ? '' : 's'} ago`;
}

/** The execution before or after the one on show; null for `shown` is the newest. Null when there is none. */
export function neighbour(entries: readonly { id: number }[], shown: number | null, direction: -1 | 1): number | null {
  if (shown === null) {
    return direction === 1 ? null : (entries.at(-2)?.id ?? null);
  }
  return direction === 1 ? (entries.find((entry) => entry.id > shown)?.id ?? null) : (entries.findLast((entry) => entry.id < shown)?.id ?? null);
}
