import type { BenchResult, Features } from '../../net/protocol';
import { rate } from './figures';

export type Switch = 'icache' | 'dcache' | 'pipeline' | 'forwarding' | 'prediction';

export const SWITCHES: { key: Switch; name: string }[] = [
  { key: 'icache', name: 'instruction cache' },
  { key: 'dcache', name: 'data cache' },
  { key: 'pipeline', name: 'pipeline' },
  { key: 'forwarding', name: 'forwarding' },
  { key: 'prediction', name: 'branch prediction' },
];

export const NOTHING_ON: Features = { pipeline: false, forwarding: false, prediction: false, icache: false, dcache: false, waitStates: 2, fastAdder: false, largeCache: false };
export const ALL_ON: Features = { ...NOTHING_ON, pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true };

/** Forwarding and prediction are parts of the pipeline, so they go with it. */
export function withSwitch(features: Features, key: Switch, on: boolean): Features {
  const next = { ...features, [key]: on };
  if (!next.pipeline) {
    next.forwarding = false;
    next.prediction = false;
  }
  return next;
}

export function stepsUp(): Features[] {
  const steps = [NOTHING_ON];
  for (const { key } of SWITCHES) {
    steps.push(withSwitch(steps[steps.length - 1], key, true));
  }
  return steps;
}

export const stepsDown = (): Features[] => [ALL_ON, ...SWITCHES.map(({ key }) => withSwitch(ALL_ON, key, false))];

const listed = (names: string[]): string => (names.length < 2 ? names.join('') : `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}`);

/** What this run has more or less than the one it is compared with. */
export function nameRun(features: Features, reference: Features | undefined): string {
  if (!reference) {
    const on = SWITCHES.filter(({ key }) => features[key]);
    return on.length === 0 ? 'Nothing switched on' : on.length === SWITCHES.length ? 'Everything switched on' : `Only ${listed(on.map(({ name }) => name))}`;
  }
  const more = SWITCHES.filter(({ key }) => features[key] && !reference[key]).map(({ name }) => name);
  const less = SWITCHES.filter(({ key }) => !features[key] && reference[key]).map(({ name }) => name);
  if (features.waitStates !== reference.waitStates) {
    more.push(`${features.waitStates} wait states instead of ${reference.waitStates}`);
  }
  const parts = [more.length > 0 ? `with ${listed(more)}` : '', less.length > 0 ? `without ${listed(less)}` : ''].filter(Boolean);
  const text = parts.join(', ') || 'the same settings';
  return text[0].toUpperCase() + text.slice(1);
}

const hundred = (part: number, whole: number): number => Math.round((rate(part, whole) ?? 0) * 100);
const factor = (value: number): string => String(value >= 10 ? Math.round(value) : Number(value.toFixed(value < 1.995 ? 2 : 1)));

/** Why the second run took more or fewer cycles than the first, from what both counted. */
export function explainRun(before: BenchResult, after: BenchResult): string {
  const ratio = before.counters.cycles / after.counters.cycles;
  const speed = Math.abs(ratio - 1) < 0.02 ? 'About as fast.' : ratio > 1 ? `${factor(ratio)} times as fast.` : `${factor(1 / ratio)} times as slow.`;
  // Without the pipeline the other two cannot work, so they need no sentence of their own.
  const gone = before.features.pipeline && !after.features.pipeline;
  const said = SWITCHES.filter(({ key }) => before.features[key] !== after.features[key] && !(gone && (key === 'forwarding' || key === 'prediction'))).map(({ key }) => cause(key, after));
  if (before.features.waitStates !== after.features.waitStates) {
    said.push(`Every use of the bus took ${after.features.waitStates} extra cycles instead of ${before.features.waitStates}.`);
  }
  const work = after.counters.instructions / before.counters.instructions - 1;
  if (Math.abs(work) > 0.05) {
    const percent = Math.round(Math.abs(work) * 100);
    said.push(
      work < 0
        ? `Part of it is less work: ${percent} % fewer instructions ran, because the program waits for something or the clock interrupted it less often.`
        : `It also did more work: ${percent} % more instructions ran, because the program waits for something or the clock interrupted it more often.`,
    );
  }
  return [speed, ...said].join(' ');
}

function cause(key: Switch, { features, counters }: BenchResult): string {
  const on = features[key];
  switch (key) {
    case 'icache':
      return on
        ? `${hundred(counters.icacheHits, counters.icacheHits + counters.icacheMisses)} of 100 fetches found their instruction in the cache and did not need the bus.`
        : 'Every instruction had to come over the bus from memory.';
    case 'dcache':
      return on ? `${hundred(counters.dcacheHits, counters.dcacheHits + counters.dcacheMisses)} of 100 loads found their value in the data cache.` : 'Every load had to wait for memory.';
    case 'pipeline':
      return on
        ? `Up to five instructions were in work at once, so that one took ${(counters.cycles / counters.instructions).toFixed(1)} cycles on average.`
        : `Each instruction had to finish before the next one began and took ${(counters.cycles / counters.instructions).toFixed(1)} cycles on average.`;
    case 'forwarding':
      return on
        ? `Results went straight to the next instruction, and ${counters.loadUseStalls.toLocaleString('en')} waits for a register were left.`
        : 'Instructions waited until the register they need had been written.';
    default: {
      const right = 100 - hundred(counters.mispredicted, counters.branches);
      return on
        ? `The CPU guessed ${right} of 100 branches right and ${right >= 70 ? 'seldom' : 'often'} had to throw instructions away.`
        : 'After every jump the instructions behind it had to be thrown away.';
    }
  }
}
