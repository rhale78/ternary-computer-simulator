import { toTrits } from '../../design/number';
import type { DataDto } from '../../net/protocol';
import { stringAt, type MemoryPicture } from '../model/memoryGrid';
import { PACKING_CHOICE, PACKING_NAMES, PACKINGS, trytesPerGroup, unpack, visible, type Packing } from '../../text/packed';

/** self is a text that names its packing. */
export type EntryType = Packing | 'self' | 'tryte' | 'word' | 'words' | 'float' | 'tcd';

/** A place in memory with a name that the user gave it. */
export interface MapEntry {
  id: string;
  name: string;
  /** A name of the program, with +n behind it if need be; +n from the beginning of the program; or an address. */
  at: string;
  type: EntryType;
  /** Trytes of a text, words of a table. Null: a text until its end, or the size of the type. */
  length: number | null;
}

export const TYPES: { value: EntryType; label: string }[] = [
  { value: 'tryte', label: 'Tryte' },
  { value: 'word', label: 'Word' },
  { value: 'words', label: 'Table of words' },
  { value: 'float', label: 'Float' },
  { value: 'tcd', label: 'Coded decimal' },
  { value: 'self', label: 'Text that names its packing' },
  ...PACKING_CHOICE.map((packing) => ({ value: packing, label: PACKING_NAMES[packing].name })),
];
export const isText = (type: EntryType): boolean => type === 'self' || (PACKINGS as readonly string[]).includes(type);
export const packingOf = (type: EntryType): Packing => (type === 'self' || !isText(type) ? 'base64dense' : (type as Packing));

export const MOST_ENTRIES = 200;
const MOST_LENGTH = 2000;
/** What is fetched of a text whose length is not known. */
const TEXT_AHEAD = 400;

/** Maps are kept per program, so that a name means the same place whenever the program runs again. */
export const keyOf = (program: string): string => `memory-map.${program.toUpperCase().replace(/[^A-Z0-9._-]/g, '_').slice(0, 80)}`;

/** What was saved may be old or damaged. Entries that make no sense are left out. */
export function readEntries(saved: unknown): MapEntry[] {
  const list = (saved as { entries?: unknown } | null)?.entries;
  const types = new Set<string>(TYPES.map((type) => type.value));
  return !Array.isArray(list)
    ? []
    : (list as (MapEntry | null)[])
        .filter(
          (item): item is MapEntry =>
            typeof item?.id === 'string' &&
            typeof item.name === 'string' &&
            typeof item.at === 'string' &&
            types.has(item.type) &&
            (item.length === null || (Number.isInteger(item.length) && item.length > 0 && item.length <= MOST_LENGTH)),
        )
        .slice(0, MOST_ENTRIES);
}

export const isLength = (length: number): boolean => Number.isInteger(length) && length > 0 && length <= MOST_LENGTH;

/** The entry as the description of data that programs give. The length of a text without one is where it ends in this picture. */
export function dataOf({ name, type, length }: MapEntry, address: number, picture: MemoryPicture | null): DataDto {
  const count = type === 'words' ? (length ?? 1) : !isText(type) ? 1 : (length ?? Math.max(1, (picture && stringAt(picture, address, packingOf(type))?.length) ?? 1));
  return { name, address, repeat: 1, groups: [{ kind: type === 'words' ? 'word' : type, count }] };
}

/** Trytes that have to be fetched. */
export function sizeOf({ type, length }: MapEntry): number {
  return type === 'tryte' ? 1 : type === 'words' ? 2 * (length ?? 1) : isText(type) ? (length ?? TEXT_AHEAD) : 2;
}

const count = (value: number): string => value.toLocaleString('en-US');

/** The value in words and the trytes that it takes. */
export function valueOf({ type, length }: MapEntry, trytes: Int16Array): { text: string; length: number } {
  const word = (i: number): number => (trytes[2 * i] ?? 0) + (trytes[2 * i + 1] ?? 0) * 19683;
  switch (type) {
    case 'tryte':
      return { text: count(trytes[0] ?? 0), length: 1 };
    case 'word':
      return { text: count(word(0)), length: 2 };
    case 'words': {
      const words = length ?? 1;
      return { text: Array.from({ length: words }, (_, i) => count(word(i))).join('  '), length: 2 * words };
    }
    case 'float': {
      // The upper 4 trits are the exponent, the lower 14 the mantissa with its point behind the first trit.
      const exponent = Math.round(word(0) / 3 ** 14);
      return { text: String(Number(((word(0) - exponent * 3 ** 14) * 3 ** (exponent - 13)).toPrecision(7))), length: 2 };
    }
    case 'tcd':
      return { text: decimalOf(word(0)), length: 2 };
    default: {
      const read = unpack(length === null ? trytes : trytes.subarray(0, length), packingOf(type));
      if (read.length === 0) {
        return { text: 'no text of this kind', length: 1 };
      }
      const cut = !read.complete && length === null && trytes.length - read.length < trytesPerGroup(packingOf(type));
      const broken = !read.complete && length === null && !cut;
      return { text: `"${visible(read.text)}"${cut ? ' and more' : broken ? ', then something else' : ''}`, length: length ?? read.length };
    }
  }
}

/** Three trits per decimal digit, all with the sign of the number. */
function decimalOf(word: number): string {
  const trits = toTrits(word, 18);
  const digits = Array.from({ length: 6 }, (_, i) => 9 * trits[3 * i] + 3 * trits[3 * i + 1] + trits[3 * i + 2]);
  if (digits.some((digit) => Math.abs(digit) > 9) || (digits.some((digit) => digit > 0) && digits.some((digit) => digit < 0))) {
    return 'no coded number';
  }
  return count(digits.reduce((sum, digit) => 10 * sum + digit, 0));
}

/** "+120" counts from the beginning of the program, wherever that was loaded. */
export function offsetOf(at: string): number | null {
  const match = /^\s*\+\s*(\d+)\s*$/.exec(at);
  return match ? Number(match[1]) : null;
}

/** The server sends at most 20 windows of 6561 trytes to one page, and the memory view needs some of them. */
const MOST_WINDOWS = 12;
const WIDEST = 6561;

/** Few windows that cover all these places: neighbours share one, the nearest first. */
export function windowsFor(ranges: readonly { first: number; count: number }[]): { address: number; count: number }[] {
  const windows: { address: number; count: number }[] = [];
  for (const { first, count: size } of [...ranges].sort((a, b) => a.first - b.first)) {
    const last = windows.at(-1);
    if (last && first <= last.address + last.count && Math.max(last.address + last.count, first + size) - last.address <= WIDEST) {
      last.count = Math.max(last.count, first + size - last.address);
    } else {
      windows.push({ address: first, count: size });
    }
  }
  while (windows.length > MOST_WINDOWS) {
    let best = -1;
    let gap = Infinity;
    for (let i = 1; i < windows.length; i++) {
      const [before, after] = [windows[i - 1], windows[i]];
      const between = after.address - before.address - before.count;
      if (between < gap && after.address + after.count - before.address <= WIDEST) {
        [best, gap] = [i, between];
      }
    }
    if (best < 0) {
      return windows.slice(0, MOST_WINDOWS);
    }
    const [joined] = windows.splice(best, 1);
    windows[best - 1].count = joined.address + joined.count - windows[best - 1].address;
  }
  return windows;
}
