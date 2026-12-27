import { create } from 'zustand';
import type { Counters } from '../net/protocol';
import { useMachine } from '../net/stores';
import { difference, withGap } from './model/figures';

/** One sample per half second, for two minutes. */
export const CAPACITY = 240;
export const SAMPLE_MS = 500;

/** Taken while a performance view is open. Null where nobody measured, so that places in the list stay places in time. */
export const useHistory = create<{ samples: (Counters | null)[] }>(() => ({ samples: [] }));

let last: Counters | null = null;
let lastAt = 0;

function sample(): void {
  const { stats, status } = useMachine.getState();
  // While the machine stands still the line stands still too.
  if (!stats || !status?.running) {
    return;
  }
  const now = stats.total;
  const at = performance.now();
  const silent = at - lastAt - SAMPLE_MS;
  if (last && silent < SAMPLE_MS) {
    const counters = difference(last, now);
    useHistory.setState(({ samples }) => ({ samples: [...samples, counters].slice(-CAPACITY) }));
  } else {
    // A pause, a closed view or a browser tab in the background. What was counted then belongs to no single moment.
    useHistory.setState(({ samples }) => ({ samples: withGap(samples, silent, SAMPLE_MS, CAPACITY) }));
  }
  last = now;
  lastAt = at;
}

export function startSampling(): () => void {
  // Time has passed unseen. The next difference must not span it.
  last = null;
  const timer = window.setInterval(sample, SAMPLE_MS);
  return () => clearInterval(timer);
}
