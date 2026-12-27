import { describe, expect, it } from 'vitest';
import { add, CONTACTS, countsWhat, inOverTime, levelAt, moved, onForShare, outInWords, outOverTime, periodInCycles, pinName, type Counter, type Sample } from './model';

const counter = (reload: number, compare: number, mode: number): Counter => ({ count: 1, reload, compare, mode, out: 0, in: 0 });

describe('the header', () => {
  it('names the pins of both banks', () => {
    expect([0, 8, 9, 17].map(pinName)).toEqual(['A0', 'A8', 'B0', 'B8']);
  });

  it('finds the trit of a pin', () => {
    expect([0, 1, 2, 8].map((pin) => levelAt(1 - 9 - 6561, pin))).toEqual([1, 0, -1, -1]);
  });

  it('moves one switch and leaves the others', () => {
    const before = Array.from({ length: CONTACTS }, (_, i) => (i === 4 ? 1 : null));
    const after = moved(before, 20, -1);
    expect(after).toHaveLength(21);
    expect([after[4], after[20], after[0]]).toEqual([1, -1, null]);
    expect(before[20]).toBeNull();
    // Before the first block came nothing is known, and nothing is connected.
    expect(moved(undefined, 2, 0)).toEqual(Array.from({ length: CONTACTS }, (_, i) => (i === 2 ? 0 : null)));
  });
});

describe('a counter in words', () => {
  it('says what it does', () => {
    expect(countsWhat(0, 0, 100)).toBe('Stands still.');
    expect(countsWhat(0, 1, 0)).toBe('Is switched on, but has no period, so it stands still.');
    expect(countsWhat(0, 1, 100)).toBe('Counts the cycles of the processor, over and over.');
    expect(countsWhat(1, 1 + 3 + 9, 5)).toBe('Counts rising edges on its pin IN, once.');
    expect(countsWhat(1, 1 - 9, 5)).toBe('Counts the ends of counter 0, over and over.');
    expect(countsWhat(-1, 1 - 9, 5)).toBe('Counts the ends of counter +1, over and over.');
  });

  it('knows for how much of the period OUT is +', () => {
    expect(onForShare(counter(100, 70, 1))).toBeCloseTo(0.3);
    expect(onForShare(counter(100, 0, 1))).toBe(1);
    expect(onForShare(counter(100, -5, 1))).toBe(1);
    expect(onForShare(counter(100, 100, 1))).toBe(0);
    expect(onForShare(counter(100, 70, 0))).toBeNull();
    expect(onForShare(counter(0, 0, 1))).toBeNull();
  });

  it('says it in a sentence', () => {
    expect(outInWords(null, false)).toBe('OUT is 0 while the counter stands still.');
    expect(outInWords(1, false)).toBe('OUT is + all the time.');
    expect(outInWords(0, false)).toBe('OUT is - all the time.');
    expect(outInWords(1 / 3, false)).toBe('OUT is + for 33 % of the period, then -.');
    expect(outInWords(1 / 3, true)).toBe('OUT is + for 33 % of the period. Too fast to draw.');
  });

  it('knows how long a period takes, also through a chain', () => {
    const list = [counter(10, 0, 1), counter(7, 0, 1 - 9), counter(3, 0, 1 + 9)];
    expect(periodInCycles(list, 0)).toBe(10);
    expect(periodInCycles(list, 1)).toBe(70);
    expect(periodInCycles(list, 2)).toBeNull();
    expect(periodInCycles([counter(2, 0, -8), counter(2, 0, -8), counter(2, 0, -8)], 0)).toBeNull();
    expect(periodInCycles([counter(10, 0, 0), counter(7, 0, -8), counter(3, 0, 1)], 1)).toBeNull();
  });
});

describe('the strip', () => {
  const at = (cycles: number, out: -1 | 0 | 1 = 0): Sample => ({ cycles, list: [0, 1, 2].map((i) => ({ ...counter(0, 0, 1 + 9), out: i === 0 ? out : 0 })) });

  it('forgets what has left the window, but keeps the level at its edge', () => {
    let samples: Sample[] = [];
    for (let i = 0; i < 10; i++) {
      samples = add(samples, at(i * 10, i % 2 === 0 ? 1 : -1), 35);
    }
    expect(samples.map((s) => s.cycles)).toEqual([50, 60, 70, 80, 90]);
  });

  it('starts again when time goes back, and takes a second look at the same cycle as a correction', () => {
    const samples = add(add([], at(10), 100), at(20), 100);
    expect(add(samples, at(5), 100)).toEqual([at(5)]);
    expect(add(samples, at(20, 1), 100)).toEqual([at(10), at(20, 1)]);
  });

  it('joins equal levels into runs', () => {
    const samples = [at(0, 1), at(10, 1), at(20, -1), at(30, -1), at(40, 0), at(50, 0)];
    expect(outOverTime(samples, 0, 0)).toEqual([
      { from: 0, to: 20, level: 1 },
      { from: 20, to: 40, level: -1 },
      { from: 40, to: 50, level: 0 },
    ]);
    // What lies before the window is cut off.
    expect(outOverTime(samples, 0, 25)[0]).toEqual({ from: 25, to: 40, level: -1 });
    expect(inOverTime(samples, 0, 0)).toEqual([{ from: 0, to: 50, level: 0 }]);
    expect(outOverTime([], 0, 0)).toEqual([]);
  });

  it('knows every pulse of a counter of cycles, also those between two looks', () => {
    /** Count and OUT of a counter with period 10 and compare 7 that started at cycle 0. */
    const running = (cycles: number): Sample => {
      const count = 10 - (cycles % 10);
      return { cycles, list: [0, 1, 2].map(() => ({ ...counter(10, 7, 1), count, out: count > 7 ? 1 : -1 })) };
    };
    const runs = outOverTime([running(4), running(27), running(41)], 1, 0);
    expect(runs).toEqual([
      { from: 4, to: 10, level: -1 },
      { from: 10, to: 13, level: 1 },
      { from: 13, to: 20, level: -1 },
      { from: 20, to: 23, level: 1 },
      { from: 23, to: 30, level: -1 },
      { from: 30, to: 33, level: 1 },
      { from: 33, to: 40, level: -1 },
      { from: 40, to: 41, level: 1 },
    ]);

    // A new width counts from the next period on, so the pulse that was under way keeps its own.
    const wider = running(16);
    const changed = { cycles: 16, list: wider.list.map((c) => ({ ...c, compare: 5, out: c.count > 5 ? 1 : -1 }) as Counter) };
    expect(outOverTime([running(2), changed], 0, 0)).toEqual([
      { from: 2, to: 3, level: 1 },
      { from: 3, to: 10, level: -1 },
      { from: 10, to: 15, level: 1 },
      { from: 15, to: 16, level: -1 },
    ]);
  });
});
