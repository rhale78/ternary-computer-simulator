import type { Counters } from '../../net/protocol';

export const NO_COUNTERS: Counters = {
  cycles: 0,
  instructions: 0,
  branches: 0,
  branchesTaken: 0,
  mispredicted: 0,
  loadUseStalls: 0,
  icacheHits: 0,
  icacheMisses: 0,
  dcacheHits: 0,
  dcacheMisses: 0,
  memoryReads: 0,
  memoryWrites: 0,
  interrupts: 0,
  causes: Array<number>(12).fill(0),
};

/** Puts two readings together, number by number. */
export function combine(a: Counters, b: Counters, how: (a: number, b: number) => number): Counters {
  const result = { ...a, causes: a.causes.map((value, i) => how(value, b.causes[i])) };
  for (const key of Object.keys(NO_COUNTERS) as (keyof Counters)[]) {
    if (key !== 'causes') {
      result[key] = how(a[key], b[key]);
    }
  }
  return result;
}

/** What was counted between two moments. After a reset the counters begin at 0 again. */
export function difference(before: Counters, now: Counters): Counters {
  return now.cycles < before.cycles ? now : combine(now, before, (a, b) => a - b);
}

export const rate = (part: number, whole: number): number | null => (whole === 0 ? null : part / whole);

export function niceMax(value: number): number {
  if (value <= 1) {
    return 1;
  }
  const power = 10 ** Math.floor(Math.log10(value));
  return ([1, 2, 5, 10].find((step) => step * power >= value) ?? 10) * power;
}

/** Appends an empty place for every step in which nobody measured, so that places in the list stay places in time. */
export function withGap<T>(samples: (T | null)[], silentMs: number, stepMs: number, capacity: number): (T | null)[] {
  const missing = Math.floor(silentMs / stepMs);
  return samples.length === 0 || missing >= capacity ? [] : [...samples, ...Array<null>(missing).fill(null)].slice(-capacity);
}

export function topMix(mix: { name: string; share: number }[], most: number): { name: string; share: number }[] {
  if (mix.length <= most) {
    return mix;
  }
  const rest = mix.slice(most).reduce((sum, item) => sum + item.share, 0);
  return [...mix.slice(0, most), { name: `${mix.length - most} others`, share: Math.round(rest * 1e6) / 1e6 }];
}
