import { describe, expect, it } from 'vitest';
import { SCREEN_HEADER } from '../net/protocol';
import { pixelsOf, textOf, toRgb, withChanges } from './feed';

it('turns 9-trit colours into ordinary ones', () => {
  expect(toRgb(-9841)).toEqual([0, 0, 0]);
  expect(toRgb(9841)).toEqual([255, 255, 255]);
  expect(toRgb(13 * 729 - 13 * 27 - 13)).toEqual([255, 0, 0]);
  expect(toRgb(-13 * 729 - 13 * 27 + 13)).toEqual([0, 0, 255]);
  expect(toRgb(0)).toEqual([128, 128, 128]);
});

it('reads a row as text', () => {
  const picture = new Int16Array(SCREEN_HEADER + 4000);
  [...'Tern Ω'].forEach((character, i) => (picture[SCREEN_HEADER + (80 + i) * 2] = character.codePointAt(0) ?? 0));
  expect(textOf(picture, 1, 0, 8)).toBe('Tern Ω  ');
  expect(textOf(picture, 0).trim()).toBe('');
});

it('knows how many pixels each mode has', () => {
  expect([0, 1, 2].map(pixelsOf)).toEqual([
    [243, 162],
    [243, 162],
    [648, 486],
  ]);
});

describe('withChanges', () => {
  const whole = (mode: number, trytes: number, fill: number): Int16Array => {
    const block = new Int16Array(SCREEN_HEADER + trytes).fill(fill, SCREEN_HEADER);
    block[0] = mode;
    return block;
  };
  const changes = (...runs: { row: number; rows: number[][] }[]): Int16Array => {
    const words = runs.flatMap(({ row, rows }) => [row, rows.length, ...rows.flat()]);
    const block = new Int16Array(SCREEN_HEADER + words.length);
    block.set([2, 0, -1, 5, 1, runs.length]);
    block[8] = 1234;
    block.set(words, SCREEN_HEADER);
    return block;
  };
  const row = (value: number): number[] => Array.from({ length: 216 }, () => value);

  it('puts changed rows into the picture that is there', () => {
    const picture = withChanges(whole(2, 104_976, 7), changes({ row: 1, rows: [row(1), row(2)] }, { row: 485, rows: [row(3)] }));
    expect(picture?.length).toBe(SCREEN_HEADER + 104_976);
    const at = (y: number): number[] => [picture?.[SCREEN_HEADER + y * 216] ?? 0, picture?.[SCREEN_HEADER + y * 216 + 215] ?? 0];
    expect([0, 1, 2, 3, 484, 485].map(at)).toEqual([
      [7, 7],
      [1, 1],
      [2, 2],
      [7, 7],
      [7, 7],
      [3, 3],
    ]);
    // The rest of the head is new as well, and what comes out is a whole picture.
    expect([...(picture?.subarray(0, 9) ?? [])]).toEqual([2, 0, -1, 5, 0, 0, 0, 0, 1234]);
  });

  it('takes a whole picture as it is and ignores changes to nothing', () => {
    const text = whole(0, 4000, 32);
    expect(withChanges(whole(2, 104_976, 0), text)).toBe(text);
    expect(withChanges(text, changes({ row: 0, rows: [row(1)] }))).toBe(text);
    expect(withChanges(null, changes())).toBeNull();
  });
});
