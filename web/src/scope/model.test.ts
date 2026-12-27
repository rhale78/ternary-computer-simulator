import { describe, expect, it } from 'vitest';
import type { CapturedSignal } from '../net/protocol';
import {
  clampView,
  distance,
  fitText,
  gridFor,
  levelHeight,
  moveCursor,
  numberOf,
  pan,
  quarterAt,
  reveal,
  spans,
  stateOf,
  textAt,
  valueAt,
  whole,
  xOf,
  zoomAt,
} from './model';

const signal = (values: string[], changes: number[]): CapturedSignal => ({
  path: 'u1',
  port: 'A',
  title: 'T18 processor',
  width: values[0].length,
  role: 'data',
  binary: false,
  values,
  changes,
});

describe('values', () => {
  it('reads trits, highest first', () => {
    expect(numberOf('+')).toBe(1);
    expect(numberOf('+-0')).toBe(6);
    expect(numberOf('-0+')).toBe(-8);
    expect(numberOf('+'.repeat(27))).toBe((3 ** 27 - 1) / 2);
  });

  it('knows floating, conflicting and partly driven wires', () => {
    expect(stateOf('+-0')).toBe('value');
    expect(stateOf('~~~')).toBe('floating');
    expect(stateOf('~~+')).toBe('partly');
    expect(stateOf('~!+')).toBe('conflict');
    expect(numberOf('~~+')).toBeNull();
    expect(textAt('~~~')).toBe('floating');
    expect(textAt('~!+')).toBe('conflict');
    expect(textAt('+00000000')).toBe('6,561');
  });

  it('finds the value at a quarter of a cycle', () => {
    const clock = signal(['+', '0', '-'], [0, 0, 1, 1, 2, 2, 3, 1, 4, 0]);
    expect([0, 1, 2, 3, 4, 7].map((quarter) => valueAt(clock, quarter))).toEqual(['+', '0', '-', '0', '+', '+']);
  });

  it('draws + above 0 above -', () => {
    expect(levelHeight('+', 10, 30)).toBe(10);
    expect(levelHeight('0', 10, 30)).toBe(20);
    expect(levelHeight('-', 10, 30)).toBe(30);
  });
});

describe('zoom', () => {
  const total = 4 * 729;
  const width = 900;

  it('starts with everything in sight', () => {
    const view = whole(total, width);
    expect(xOf(view, 0)).toBe(0);
    expect(xOf(view, total)).toBeCloseTo(width);
  });

  it('keeps what is under the pointer in place', () => {
    let view = whole(total, width);
    for (const x of [300, 310, 700, 5]) {
      const before = quarterAt(view, x);
      view = zoomAt(view, 1.5, x, total, width);
      expect(quarterAt(view, x)).toBeCloseTo(before, 6);
    }
  });

  it('never shows less than nothing or more than all', () => {
    let view = whole(total, width);
    view = zoomAt(view, 0.1, 100, total, width);
    expect(view).toEqual(whole(total, width));
    view = zoomAt(view, 1e9, 450, total, width);
    expect(view.scale).toBeLessThanOrEqual(64);
    expect(pan(view, -1e9, total, width).start).toBe(0);
    const end = pan(view, 1e9, total, width);
    expect(xOf(end, total)).toBeCloseTo(width);
  });

  it('gives a short capture all the room there is', () => {
    expect(clampView({ start: 5, scale: 1 }, 36, 900)).toEqual({ start: 0, scale: 25 });
  });

  it('brings the cursor back into sight and moves nothing when it is there', () => {
    const view = { start: 400, scale: 10 };
    expect(reveal(view, 420, total, width)).toBe(view);
    const left = reveal(view, 100, total, width);
    expect(xOf(left, 100)).toBeGreaterThanOrEqual(0);
    const right = reveal(view, 2000, total, width);
    expect(xOf(right, 2001)).toBeLessThanOrEqual(width);
  });

  it('counts in powers of three', () => {
    expect(gridFor(20, 60)).toEqual({ quarters: true, line: 1, label: 1 });
    expect(gridFor(2, 60)).toEqual({ quarters: false, line: 1, label: 9 });
    const far = gridFor(0.3, 60);
    expect([81, 243]).toContain(far.label);
    expect(far.line * 4 * 0.3).toBeGreaterThanOrEqual(6);
  });
});

describe('cursor', () => {
  it('moves by quarters and by cycles and stays inside', () => {
    expect(moveCursor(5, 1, 'phase', 36)).toBe(6);
    expect(moveCursor(5, 1, 'cycle', 36)).toBe(8);
    expect(moveCursor(5, -1, 'cycle', 36)).toBe(4);
    expect(moveCursor(4, -1, 'cycle', 36)).toBe(0);
    expect(moveCursor(0, -1, 'phase', 36)).toBe(0);
    expect(moveCursor(35, 1, 'cycle', 36)).toBe(35);
  });

  it('measures in cycles and in microseconds', () => {
    expect(distance(0, 48, 5_000_000)).toEqual({ cycles: '12 cycles', time: '2.4 µs' });
    expect(distance(8, 4, 5_000_000)).toEqual({ cycles: '1 cycle', time: '0.2 µs' });
    expect(distance(0, 5, 1_000_000)).toEqual({ cycles: '1.25 cycles', time: '1.25 µs' });
    expect(distance(0, 4, 3)).toEqual({ cycles: '1 cycle', time: '333,333 µs' });
    expect(distance(0, 4, 0)).toEqual({ cycles: '1 cycle', time: null });
  });
});

describe('spans', () => {
  it('returns what is in sight, cut at the edges', () => {
    const wave = signal(['0', '+', '-'], [0, 0, 8, 1, 20, 2]);
    const found = spans(wave, 40, { start: 4, scale: 10 }, 100);
    expect(found.map((span) => [span.x0, span.x1, span.value])).toEqual([
      [-40, 40, '0'],
      [40, 160, '+'],
    ]);
  });

  it('joins changes that are too close to tell apart', () => {
    const changes = Array.from({ length: 2916 }, (_, i) => [i, i % 3]).flat();
    const found = spans(signal(['+', '0', '-'], changes), 2916, whole(2916, 300), 300);
    expect(found.length).toBeLessThan(10);
    expect(found.every((span) => span.busy)).toBe(true);
    expect(found[0].x0).toBe(0);
    expect(found.at(-1)?.x1).toBeCloseTo(300);
  });

  it('leaves no gap and no overlap, whatever the zoom', () => {
    const changes = [0, 0, 1, 1, 2, 0, 40, 1, 41, 2, 300, 0, 301, 1, 700, 2];
    for (const scale of [0.4, 1, 3, 17]) {
      const found = spans(signal(['0', '+', '-'], changes), 1000, clampView({ start: 0, scale }, 1000, 400), 400);
      for (let i = 1; i < found.length; i++) {
        expect(found[i].x0).toBeCloseTo(found[i - 1].x1, 6);
      }
      expect(found[0].x0).toBeLessThanOrEqual(0);
      expect(found.at(-1)?.x1).toBeGreaterThanOrEqual(400 - 1e-6);
    }
  });
});

describe('texts', () => {
  const measure = (text: string): number => 7 * text.length;

  it('are written in full, shortened to the first word, or left out', () => {
    expect(fitText('ADD A, 30', 80, measure)).toBe('ADD A, 30');
    expect(fitText('ADD A, 30', 40, measure)).toBe('ADD');
    expect(fitText('ADD A, 30', 15, measure)).toBeNull();
  });

  it('are never shortened when they are numbers', () => {
    expect(fitText('12,345', 30, measure, false)).toBeNull();
  });
});
