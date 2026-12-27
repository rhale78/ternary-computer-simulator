import { parseNumber, type NumberFormat } from '../../design/number';
import { mostPerTryte, trytesPerGroup, unpack, type Packing } from '../../text/packed';
import { REGIONS, type Region } from './regions';

export { characterOf } from '../../text/packed';

/** Most trytes the server sends in one window. */
const MOST = 6561;

const WIDTHS = [27, 18, 9, 6, 3];
/** Characters per cell with the space after it. */
export const CELL: Record<NumberFormat, number> = { decimal: 6, trits: 10.5, base27: 4 };
export const ADDRESS_CHARS = 11;

/** The same for text, where a cell shows up to four characters. */
export const textCell = (packing: Packing): number => Math.max(3, mostPerTryte(packing) + 1);

/** Trytes per row when this many characters fit beside each other: address, cells, and each tryte once more as text. */
export const widthFor = (chars: number, cell: number, text = 1): number => WIDTHS.find((width) => ADDRESS_CHARS + width * (cell + text) + 3 <= chars) ?? 1;

/** What was typed into a cell. In the trit and base 27 notations people type what they see, without a prefix. */
export function parseCell(text: string, format: NumberFormat): number | null {
  const typed = text.trim();
  const seen = format === 'trits' && !/^0t/i.test(typed) ? parseNumber(`0t${typed}`) : format === 'base27' && typed.length <= 3 ? parseNumber(`0z${typed}`) : null;
  return seen ?? parseNumber(typed);
}

/** Whether this key begins a new value in a cell. */
export const startsValue = (key: string, format: NumberFormat): boolean => (format === 'base27' ? /^[-+0-9A-Za-z']$/ : format === 'trits' ? /^[-+0-9tT']$/ : /^[-+0-9']$/).test(key);

export interface GridPart {
  region: Region;
  /** Row of the heading. The rows with memory follow it. */
  heading: number;
  /** Address in the first cell. Rows start at multiples of the width, so the first cells may lie outside the region. */
  first: number;
  rows: number;
}

export interface Grid {
  width: number;
  parts: GridPart[];
}

/** The whole address space as one long sheet with this many trytes per row. */
export function GRID(width: number): Grid {
  let heading = 0;
  const parts = REGIONS.map((region) => {
    const first = Math.floor(region.first / width) * width;
    const rows = Math.floor((region.last - first) / width) + 1;
    const part = { region, heading, first, rows };
    heading += rows + 1;
    return part;
  });
  return { width, parts };
}

export function gridRows(grid: Grid): number {
  const last = grid.parts[grid.parts.length - 1];
  return last.heading + last.rows + 1;
}

/** What a row shows: a heading (no address) or the memory from this address on. */
export function addressAt(grid: Grid, row: number): { part: GridPart; address: number | null } {
  const part = grid.parts.findLast((candidate) => candidate.heading <= row) ?? grid.parts[0];
  return { part, address: row === part.heading ? null : part.first + (row - part.heading - 1) * grid.width };
}

/** The row with this address, or the nearest one. */
export function rowOfAddress(grid: Grid, address: number): number {
  const distance = (part: GridPart): number => Math.max(part.region.first - address, address - part.region.last, 0);
  const part = grid.parts.reduce((best, candidate) => (distance(candidate) < distance(best) ? candidate : best));
  const inside = Math.max(part.region.first, Math.min(part.region.last, address));
  return part.heading + 1 + Math.floor((inside - part.first) / grid.width);
}

/** One window of memory that covers these rows. Where a heading of another region lies between, the later region waits. */
export function windowFor(grid: Grid, firstRow: number, lastRow: number): { address: number; count: number } {
  let row = Math.max(0, firstRow);
  let start = addressAt(grid, row);
  if (start.address === null) {
    start = addressAt(grid, ++row);
  }
  const last = Math.min(lastRow, start.part.heading + start.part.rows);
  return { address: start.address ?? 0, count: Math.min(MOST, Math.max(1, last - row + 1) * grid.width) };
}

export interface MemoryPicture {
  address: number;
  trytes: Int16Array;
}

/** Addresses that both pictures show, with different content. */
export function changedCells(old: MemoryPicture | null, now: MemoryPicture): Set<number> {
  const changed = new Set<number>();
  if (old) {
    const from = Math.max(old.address, now.address);
    const to = Math.min(old.address + old.trytes.length, now.address + now.trytes.length);
    for (let address = from; address < to; address++) {
      if (old.trytes[address - old.address] !== now.trytes[address - now.address]) {
        changed.add(address);
      }
    }
  }
  return changed;
}

/** The next picture with its marks. Several pictures of one moment, for example after an edit, collect theirs. */
export function markChanges<T extends MemoryPicture & { cycle: number }>(old: (T & { changed: ReadonlySet<number> }) | null, now: T): T & { changed: ReadonlySet<number> } {
  const changed = changedCells(old, now);
  return { ...now, changed: old?.cycle === now.cycle ? new Set([...old.changed, ...changed]) : changed };
}

export interface TextHere {
  text: string;
  /** Trytes, the end included. */
  length: number;
  /** goes on: the picture of the memory ends before the text does. breaks off: something without meaning stands there. */
  state: 'ends' | 'goes on' | 'breaks off';
}

/** The text that begins at an address, as far as the picture shows it. */
export function stringAt(picture: MemoryPicture, address: number, packing: Packing): TextHere | null {
  const first = address - picture.address;
  if (first < 0 || first >= picture.trytes.length) {
    return null;
  }
  const here = picture.trytes.subarray(first);
  const { text, length, complete } = unpack(here, packing);
  return { text, length, state: complete ? 'ends' : here.length - length < trytesPerGroup(packing) ? 'goes on' : 'breaks off' };
}
