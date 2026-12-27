import { describe, expect, it } from 'vitest';
import type { BenchResult, Counters, Features } from '../../net/protocol';
import { ALL_ON, explainRun, nameRun, NOTHING_ON, stepsDown, stepsUp } from './compare';
import { NO_COUNTERS } from './figures';

const result = (features: Features, counters: Partial<Counters>): BenchResult => ({ program: 'X', features, counters: { ...NO_COUNTERS, instructions: 1000, ...counters } });

describe('the prepared comparisons', () => {
  it('switch on one feature after the other', () => {
    const steps = stepsUp();
    expect(steps[0]).toEqual(NOTHING_ON);
    expect(steps.at(-1)).toEqual(ALL_ON);
    expect(steps.map((step, i) => nameRun(step, steps[i - 1]))).toEqual(['Nothing switched on', 'With instruction cache', 'With data cache', 'With pipeline', 'With forwarding', 'With branch prediction']);
  });
  it('take one feature away from the full set', () => {
    expect(stepsDown().map((step) => nameRun(step, ALL_ON))).toEqual([
      'The same settings',
      'Without instruction cache',
      'Without data cache',
      'Without pipeline, forwarding and branch prediction',
      'Without forwarding',
      'Without branch prediction',
    ]);
  });
  it('name slower memory too', () => {
    expect(nameRun({ ...ALL_ON, waitStates: 8 }, ALL_ON)).toBe('With 8 wait states instead of 2');
  });
});

describe('the explanation of a difference', () => {
  const slow = { ...ALL_ON, prediction: false };
  it('gives the factor and the cause', () => {
    const before = result(slow, { cycles: 3000, branches: 200, mispredicted: 160 });
    const after = result(ALL_ON, { cycles: 2000, branches: 200, mispredicted: 10 });
    expect(explainRun(before, after)).toBe('1.5 times as fast. The CPU guessed 95 of 100 branches right and seldom had to throw instructions away.');
  });
  it('says when a feature costs time, without inventing a cause', () => {
    const before = result({ ...ALL_ON, dcache: false }, { cycles: 1000 });
    const after = result(ALL_ON, { cycles: 1250, dcacheHits: 10, dcacheMisses: 90 });
    expect(explainRun(before, after)).toBe('1.25 times as slow. 10 of 100 loads found their value in the data cache.');
  });
  it('explains what a missing cache costs', () => {
    const before = result(ALL_ON, { cycles: 1000 });
    const after = result({ ...ALL_ON, icache: false }, { cycles: 2500 });
    expect(explainRun(before, after)).toBe('2.5 times as slow. Every instruction had to come over the bus from memory.');
  });
  it('calls tiny differences what they are', () => {
    const before = result({ ...ALL_ON, forwarding: false }, { cycles: 1000, loadUseStalls: 40 });
    const after = result(ALL_ON, { cycles: 996, loadUseStalls: 38 });
    expect(explainRun(before, after)).toBe('About as fast. Results went straight to the next instruction, and 38 waits for a register were left.');
  });
  it('warns when the amount of work was not the same', () => {
    const before = result({ ...ALL_ON, prediction: false }, { cycles: 2000, branches: 10, mispredicted: 5 });
    const after = result(ALL_ON, { cycles: 1000, instructions: 800, branches: 10, mispredicted: 1 });
    expect(explainRun(before, after)).toBe(
      '2 times as fast. The CPU guessed 90 of 100 branches right and seldom had to throw instructions away. Part of it is less work: 20 % fewer instructions ran, because the program waits for something or the clock interrupted it less often.',
    );
  });
});

describe('several switches at once', () => {
  it('names the caches too when the pipeline goes', () => {
    const before = result(ALL_ON, { cycles: 1000, icacheHits: 90, icacheMisses: 10 });
    const text = explainRun(before, result(NOTHING_ON, { cycles: 5000 }));
    expect(text).toContain('Every instruction had to come over the bus from memory.');
    expect(text).toContain('Every load had to wait for memory.');
    expect(text).toContain('Each instruction had to finish before the next one began');
    expect(text).not.toContain('After every jump');
    expect(text).not.toContain('until a register had been written');
  });
});

it('does not give a number of waits where the engine counts none', () => {
  const before = result(ALL_ON, { cycles: 1000 });
  const text = explainRun(before, result({ ...ALL_ON, forwarding: false }, { cycles: 1400, loadUseStalls: 0 }));
  expect(text).toBe('1.4 times as slow. Instructions waited until the register they need had been written.');
});
