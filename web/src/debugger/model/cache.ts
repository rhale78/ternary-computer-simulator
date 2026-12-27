import { wrap } from '../../design/number';
import type { PipelineBlock } from '../../net/protocol';

/** Entries per bank, each with one tryte, in the two caches the processor can be built with. */
export const SMALL_ROWS = 243;
export const LARGE_ROWS = 729;
/** The three banks are drawn below each other, each 27 wide and 9 or 27 high. */
export const WIDE = 27;
/** The top trit of a stored tag says that the entry is in use. */
const VALID = 6561;
const VALID_FROM = VALID - 3280;

/** The size of the cache whose content the server has sent: a tag and a tryte for each row of three banks. */
export const rowsOf = (cache: Int16Array): number => cache.length / 6;
/** How many trits of the address choose the row. */
export const rowTrits = (rows: number): number => (rows === LARGE_ROWS ? 6 : 5);

/** The lowest trit of the address chooses the bank, the next five or six the row. The rest is kept as the tag. */
export function splitAddress(address: number, rows: number): { tag: number; row: number; bank: number } {
  const bank = wrap(address, 1);
  const rest = (address - bank) / 3;
  const row = wrap(rest, rowTrits(rows));
  return { tag: (rest - row) / rows, row, bank };
}

/** Index of the entry for this address, bank after bank as the server sends them. */
export function entryOf(address: number, rows: number): number {
  const { row, bank } = splitAddress(address, rows);
  return (bank + 1) * rows + row + (rows - 1) / 2;
}

export function addressOfEntry(cache: Int16Array, entry: number): number | null {
  const stored = cache[entry * 2];
  const rows = rowsOf(cache);
  return stored < VALID_FROM ? null : (stored - VALID) * 3 * rows + ((entry % rows) - (rows - 1) / 2) * 3 + Math.floor(entry / rows) - 1;
}

export const cellOf = (entry: number): { x: number; y: number } => ({ x: entry % WIDE, y: Math.floor(entry / WIDE) });

export type CacheUse = PipelineBlock['cacheUses'][number];

/** What happened in one cache after this cycle. When the cycles have begun again at 0, everything is new. */
export function usesSince(uses: readonly CacheUse[], cache: 0 | 1, cycle: number): CacheUse[] {
  const from = (uses.at(-1)?.cycle ?? cycle) < cycle ? -1 : cycle;
  return uses.filter((use) => use.cache === cache && use.cycle > from);
}

export const explainMiss = (use: CacheUse, rows: number): string =>
  `Address ${use.address} missed: its place ${
    use.held === null
      ? 'in the cache was empty.'
      : `held address ${use.held}. Addresses that are a multiple of ${(3 * rows).toLocaleString('en-US')} apart share one place, and the newer one pushes the older one out.`
  }`;

export const hitRate = (hits: number, misses: number): number | null => (hits + misses === 0 ? null : hits / (hits + misses));
