import { describe, expect, it } from 'vitest';
import { addressOfEntry, cellOf, entryOf, explainMiss, hitRate, LARGE_ROWS, rowsOf, SMALL_ROWS, splitAddress, usesSince, WIDE, type CacheUse } from './cache';

const VALID = 6561;

/** A cache picture with these addresses in it. */
function holding(rows: number, ...addresses: number[]): Int16Array {
  const cache = new Int16Array(3 * rows * 2);
  for (const address of addresses) {
    const { tag } = splitAddress(address, rows);
    cache[entryOf(address, rows) * 2] = tag + VALID;
    cache[entryOf(address, rows) * 2 + 1] = 77;
  }
  return cache;
}

describe.each([SMALL_ROWS, LARGE_ROWS])('where a tryte lies in a cache with %i rows', (rows) => {
  it('puts neighbours into the three banks and trytes as far apart as the cache is large into the same place', () => {
    expect(new Set([636461, 636462, 636463].map((address) => Math.floor(entryOf(address, rows) / rows))).size).toBe(3);
    expect(entryOf(636461, rows)).toBe(entryOf(636461 + 3 * rows, rows));
    expect(entryOf(636461, rows)).not.toBe(entryOf(636461 + 1, rows));
    expect(entryOf(636461, rows)).not.toBe(entryOf(636461 + rows, rows));
  });

  it('finds the address again from tag and place', () => {
    for (const address of [0, 1, -1, 364, 365, 636461, -729360, -1604164, 1682896, ...(rows === LARGE_ROWS ? [2_391_485, 4_782_969, 7_174_450] : [])]) {
      expect(addressOfEntry(holding(rows, address), entryOf(address, rows))).toBe(address);
    }
    expect(addressOfEntry(new Int16Array(6 * rows), 5)).toBeNull();
    expect(rowsOf(new Int16Array(6 * rows))).toBe(rows);
  });

  it('splits the address into the trits that choose bank, row and tag', () => {
    const { tag, row, bank } = splitAddress(636461, rows);
    expect(tag * 3 * rows + row * 3 + bank).toBe(636461);
    expect(Math.abs(row)).toBeLessThanOrEqual((rows - 1) / 2);
    expect(Math.abs(bank)).toBeLessThanOrEqual(1);
  });
});

it('draws every entry in a cell of its own, 27 wide', () => {
  const cells = new Set(Array.from({ length: 2187 }, (_, entry) => cellOf(entry)).map((cell) => `${cell.x},${cell.y}`));
  expect(cells.size).toBe(2187);
  expect(WIDE).toBe(27);
});

it('puts the reason for a miss into words', () => {
  const use = { cycle: 1, cache: 0 as const, address: 500, hit: false };
  expect(explainMiss({ ...use, held: null }, SMALL_ROWS)).toBe('Address 500 missed: its place in the cache was empty.');
  expect(explainMiss({ ...use, held: 2687 }, LARGE_ROWS)).toContain('a multiple of 2,187 apart');
  expect(explainMiss({ ...use, held: 1229 }, SMALL_ROWS)).toBe(
    'Address 500 missed: its place held address 1229. Addresses that are a multiple of 729 apart share one place, and the newer one pushes the older one out.',
  );
});

it('gives a rate only when there was something to count', () => {
  expect(hitRate(0, 0)).toBeNull();
  expect(hitRate(3, 1)).toBe(0.75);
});

it('gives each use of a cache once, and begins again after a reset', () => {
  const use = (cycle: number, cache: 0 | 1, address = 1): CacheUse => ({ cycle, cache, address, hit: true, held: null });
  const block = [use(5, 0), use(6, 1), use(7, 0)];
  expect(usesSince(block, 0, 5)).toEqual([use(7, 0)]);
  expect(usesSince(block, 1, -1)).toEqual([use(6, 1)]);
  expect(usesSince(block, 0, 900)).toEqual([use(5, 0), use(7, 0)]);
  expect(usesSince([], 0, 900)).toEqual([]);
});
