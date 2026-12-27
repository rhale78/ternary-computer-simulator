import { toTrits } from '../design';
import type { DevicesBlock, Trit } from '../net/protocol';

export type Counter = DevicesBlock['counters']['list'][number];
export type Outside = readonly (Trit | null)[];

export const PINS = 18;
export const BANK = 9;
/** The 18 pins, then IN of the three counters: the order of the message 'pins'. */
export const CONTACTS = PINS + 3;
export const COUNTERS = [-1, 0, 1] as const;

export const pinName = (pin: number): string => `${pin < BANK ? 'A' : 'B'}${pin % BANK}`;
export const counterName = (number: number): string => (number > 0 ? `+${number}` : `${number}`);

/** Trit `pin` of a bank register. */
export const levelAt = (bank: number, pin: number): Trit => {
  const trits = toTrits(bank, BANK);
  return trits[BANK - 1 - pin];
};

/** All levels outside after one switch has moved. */
export function moved(before: Outside | undefined, contact: number, level: Trit | null): (Trit | null)[] {
  return Array.from({ length: CONTACTS }, (_, i) => (i === contact ? level : (before?.[i] ?? null)));
}

const tritOf = (mode: number, place: number): Trit => toTrits(mode, 4)[3 - place];
const runs = (counter: Counter): boolean => tritOf(counter.mode, 0) > 0 && counter.reload > 0;
/** The counter whose ends counter `number` can count. */
const before = (number: number): number => (number === -1 ? 1 : number - 1);

export function countsWhat(number: number, mode: number, reload: number): string {
  if (tritOf(mode, 0) <= 0) {
    return 'Stands still.';
  }
  if (reload <= 0) {
    return 'Is switched on, but has no period, so it stands still.';
  }
  const source = tritOf(mode, 2);
  const what = source === 0 ? 'the cycles of the processor' : source > 0 ? 'rising edges on its pin IN' : `the ends of counter ${counterName(before(number))}`;
  return `Counts ${what}, ${tritOf(mode, 1) > 0 ? 'once' : 'over and over'}.`;
}

/** The part of the period in which OUT is +, or null while the counter stands still. */
export function onForShare(counter: Counter): number | null {
  return runs(counter) ? Math.min(1, Math.max(0, (counter.reload - Math.max(0, counter.compare)) / counter.reload)) : null;
}

/** `blurred`: the pulses are too close together for the strip. */
export function outInWords(share: number | null, blurred: boolean): string {
  if (share === null) {
    return 'OUT is 0 while the counter stands still.';
  }
  if (share === 0 || share === 1) {
    return `OUT is ${share === 1 ? '+' : '-'} all the time.`;
  }
  return `OUT is + for ${Math.round(share * 100)} % of the period${blurred ? '. Too fast to draw.' : ', then -.'}`;
}

/** How long a period takes, or null when that depends on the world outside. `index` is 0 to 2. */
export function periodInCycles(list: readonly Counter[], index: number): number | null {
  let cycles = 1;
  for (let steps = 0, i = index; steps < 3; steps++, i = (i + 2) % 3) {
    const source = tritOf(list[i].mode, 2);
    if (!runs(list[i]) || source > 0) {
      return null;
    }
    cycles *= list[i].reload;
    if (source === 0) {
      return cycles;
    }
  }
  // Three counters that wait for each other.
  return null;
}

/** The counters at one moment. */
export interface Sample {
  cycles: number;
  list: readonly Counter[];
}

/** The samples of the last `span` cycles, and one before them that says which level the window begins with. */
export function add(samples: readonly Sample[], sample: Sample, span: number): Sample[] {
  const last = samples[samples.length - 1];
  if (last && sample.cycles < last.cycles) {
    return [sample];
  }
  const all = [...(last?.cycles === sample.cycles ? samples.slice(0, -1) : samples), sample];
  let first = 0;
  while (first + 1 < all.length && all[first + 1].cycles <= sample.cycles - span) {
    first++;
  }
  return first > 0 ? all.slice(first) : all;
}

export interface Run {
  from: number;
  to: number;
  level: Trit;
}

function append(runs: Run[], from: number, to: number, level: Trit): void {
  const last = runs[runs.length - 1];
  if (to <= from) {
    return;
  }
  if (last?.level === level && last.to === from) {
    last.to = to;
  } else {
    runs.push({ from, to, level });
  }
}

/** OUT of a counter from cycle `from` until the latest look. */
export function outOverTime(samples: readonly Sample[], index: number, from: number): Run[] {
  const all: Run[] = [];
  for (let i = 1; i < samples.length; i++) {
    const start = Math.max(from, samples[i - 1].cycles);
    const end = samples[i].cycles;
    const old = samples[i - 1].list[index];
    const now = samples[i].list[index];
    if (!runs(old) || !runs(now) || tritOf(now.mode, 2) !== 0 || tritOf(now.mode, 1) > 0) {
      append(all, start, end, old.out);
      continue;
    }
    // It counts cycles, so where it was at any moment between the two looks can be worked out.
    for (let at = start; at < end; ) {
      const done = now.reload - 1 - ((now.count - 1 + end - at) % now.reload);
      // Programs change the width at the end of a period, so one that had begun before keeps its own.
      const { compare } = at - done <= samples[i - 1].cycles ? old : now;
      const on = now.reload - Math.min(now.reload, Math.max(0, compare));
      const isOn = done < on;
      const next = Math.min(end, at + (isOn ? on : now.reload) - done);
      append(all, at, next, isOn ? 1 : -1);
      at = next;
    }
  }
  return all;
}

/** IN of a counter: what comes from outside is known only at each look. */
export function inOverTime(samples: readonly Sample[], index: number, from: number): Run[] {
  const all: Run[] = [];
  for (let i = 1; i < samples.length; i++) {
    append(all, Math.max(from, samples[i - 1].cycles), samples[i].cycles, samples[i - 1].list[index].in);
  }
  return all;
}
