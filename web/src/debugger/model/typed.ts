/** Memory shown by the types that the program gives its data. The trytes themselves stay as they are. */
import { parseNumber, toTrits, TRYTE_MAX, WORD_MAX } from '../../design/number';
import type { DataDto, DataKind } from '../../net/protocol';
import { cellTexts, characterOf, PACKINGS, unpack, visible, type Packing } from '../../text/packed';
import type { MemoryPicture } from './memoryGrid';

const CODES = 19683;
const EXPONENT = 3 ** 14;
/** Two cells of the sheet, without the space behind them. */
const ROOM = 11;
/** What a list shows of one variable. */
const MOST_TEXT = 160;

const LABELS: Partial<Record<DataKind, string>> = { pointer: 'address', tcd: 'coded decimal', self: 'packed text' };
export const kindName = (kind: DataKind): string => LABELS[kind] ?? (isPacked(kind) ? `${kind} text` : kind);

const isPacked = (kind: DataKind): boolean => kind === 'self' || (PACKINGS as readonly string[]).includes(kind);
/** A text that names its packing begins in this one. */
const packingOf = (kind: DataKind): Packing => (kind === 'self' ? 'base64dense' : (kind as Packing));

export const sizeOfKind = (kind: DataKind): number => (kind === 'word' || kind === 'pointer' || kind === 'float' || kind === 'tcd' ? 2 : 1);
const strideOf = ({ groups }: DataDto): number => groups.reduce((sum, { kind, count }) => sum + count * sizeOfKind(kind), 0);
export const sizeOfData = (data: DataDto): number => data.repeat * strideOf(data);

export interface TypedCell {
  /** Empty in the second tryte of a value. */
  text: string;
  kind: DataKind;
}

/** What each tryte of the picture says. Null where no type is known. Later descriptions win over earlier ones. */
export function typedCells({ address, trytes }: MemoryPicture, all: readonly DataDto[]): (TypedCell | null)[] {
  const cells: (TypedCell | null)[] = Array.from({ length: trytes.length }, () => null);
  const last = address + trytes.length;
  for (const data of all) {
    eachRun(data, address, last, ({ kind, first, count }) => {
      const size = sizeOfKind(kind);
      const from = Math.max(first, address);
      const to = Math.min(first + count * size, last);
      if (isPacked(kind)) {
        cellTexts(trytes.subarray(from - address, to - address), packingOf(kind), first - from).forEach((text, i) => (cells[from - address + i] = { text, kind }));
        return;
      }
      for (let at = from; at < to; at++) {
        const begins = (at - first) % size === 0;
        // Where the picture ends inside a value, its second half is not known.
        cells[at - address] = { kind, text: !begins || at + size > last ? '' : valueText(kind, trytes[at - address], trytes[at - address + 1]) };
      }
    });
  }
  return cells;
}

interface Run {
  kind: DataKind;
  /** Address of the first value of the group. */
  first: number;
  count: number;
  /** Which of the repeated elements, from 0. */
  element: number;
}

/** The groups that have trytes from `from` up to, but not including, `to`. */
function eachRun(data: DataDto, from: number, to: number, take: (run: Run) => void): void {
  const stride = strideOf(data);
  if (stride === 0 || data.address >= to || data.address + data.repeat * stride <= from) {
    return;
  }
  for (let element = Math.max(0, Math.floor((from - data.address) / stride)); element < data.repeat; element++) {
    let first = data.address + element * stride;
    if (first >= to) {
      return;
    }
    for (const { kind, count } of data.groups) {
      const end = first + count * sizeOfKind(kind);
      if (end > from && first < to) {
        take({ kind, first, count, element });
      }
      first = end;
    }
  }
}

export function valueText(kind: DataKind, low: number, high: number): string {
  const word = low + (high ?? 0) * CODES;
  switch (kind) {
    case 'word':
      return String(word);
    case 'pointer':
      return `→${word}`;
    case 'float':
      return shortFloat(decodeFloat(word));
    case 'tcd':
      return decodeDecimal(word) ?? '?';
    case 'trit':
      return low === 1 ? '+' : low === -1 ? '-' : String(low);
    case 'char':
      return escaped(low);
    default:
      return String(low);
  }
}

const ESCAPES: Record<number, string> = { 0: '\\0', 7: '\\a', 8: '\\b', 9: '\\t', 10: '\\n', 13: '\\r', 32: '␣', 92: '\\\\' };
/** A character as C writes it, so that a digit and the number of a character cannot be confused. */
function escaped(code: number): string {
  return ESCAPES[code] !== undefined && code !== 7 && code !== 8 ? ESCAPES[code] : code < 32 || characterOf(code) === '·' ? `\\${code}` : characterOf(code);
}

/** The upper 4 trits are the exponent, the lower 14 the mantissa with its point behind the first trit. */
export function decodeFloat(word: number): number {
  const exponent = Math.round(word / EXPONENT);
  return (word - exponent * EXPONENT) * 3 ** (exponent - 13);
}

function shortFloat(value: number): string {
  // 14 trits are 6.7 decimal digits. More would show how 0.5 is rounded and not what the program means.
  for (let digits = 6; ; digits--) {
    const rounded = Number(value.toPrecision(digits));
    const text = [String(rounded), rounded.toExponential().replace('e+', 'e')].find((candidate) => candidate.length <= ROOM);
    if (text !== undefined || digits === 1) {
      return text ?? String(rounded);
    }
  }
}

/** Halves go toward 0, as in the computer. */
const nearest = (value: number): number => Math.sign(value) * Math.ceil(Math.abs(value) - 0.5);

/** The word of the float that is nearest to a number, or null when it is too large. */
export function encodeFloat(value: number): number | null {
  if (value === 0) {
    return 0;
  }
  // The first trit of the mantissa is not 0, which puts its size between half of 3^13 and half of 3^14.
  let exponent = Math.floor(Math.log(2 * Math.abs(value)) / Math.log(3)) - 1;
  let mantissa = nearest(value * 3 ** (13 - exponent));
  while (Math.abs(mantissa) > (EXPONENT - 1) / 2) {
    exponent++;
    mantissa = nearest(value * 3 ** (13 - exponent));
  }
  while (Math.abs(mantissa) <= (EXPONENT / 3 - 1) / 2) {
    exponent--;
    mantissa = nearest(value * 3 ** (13 - exponent));
  }
  return exponent > 40 ? null : exponent < -40 ? 0 : exponent * EXPONENT + mantissa;
}

/** Three trits per decimal digit, all with the sign of the number. Null when the word is no coded number. */
export function decodeDecimal(word: number): string | null {
  const trits = toTrits(word, 18);
  const digits = Array.from({ length: 6 }, (_, i) => 9 * trits[3 * i] + 3 * trits[3 * i + 1] + trits[3 * i + 2]);
  if (digits.some((digit) => Math.abs(digit) > 9) || (digits.some((digit) => digit > 0) && digits.some((digit) => digit < 0))) {
    return null;
  }
  return String(digits.reduce((sum, digit) => 10 * sum + digit, 0));
}

export interface TypedPlace {
  first: number;
  size: number;
  kind: DataKind;
  /** For example "people, 2 of 5, word". */
  what: string;
  value: string;
}

/** The value that a tryte belongs to. */
export function describeTyped({ address, trytes }: MemoryPicture, all: readonly DataDto[], at: number): TypedPlace | null {
  let found: TypedPlace | null = null;
  for (const data of all) {
    eachRun(data, at, at + 1, ({ kind, first, count, element }) => {
      const size = sizeOfKind(kind);
      const index = Math.floor((at - first) / size);
      const isText = isPacked(kind) || (kind === 'char' && count > 1);
      const place = isText ? first : first + index * size;
      const length = isText ? count : size;
      const from = place - address;
      const parts = [data.name, data.repeat > 1 && `${element + 1} of ${data.repeat}`, `${kindName(kind)}${count > 1 && !isPacked(kind) ? ` ${index + 1} of ${count}` : ''}`];
      const known = from >= 0 && from < trytes.length;
      found = {
        first: place,
        size: length,
        kind,
        what: parts.filter(Boolean).join(', '),
        value: !known ? '' : isText ? textOf(kind, trytes.subarray(from, from + length)) : one(kind, trytes, from),
      };
    });
  }
  return found;
}

const one = (kind: DataKind, trytes: Int16Array, at: number): string => {
  const text = valueText(kind, trytes[at], trytes[at + 1]);
  return kind === 'char' ? `'${text === '␣' ? ' ' : text}' ${trytes[at]}` : text;
};

/** Characters as a text of C. */
export const quoted = (codes: ArrayLike<number>): string => `"${Array.from(codes, (code) => (code === 32 ? ' ' : escaped(code))).join('')}"`;

function textOf(kind: DataKind, trytes: Int16Array): string {
  if (kind === 'char') {
    const end = trytes.indexOf(0);
    return quoted(end < 0 ? trytes : trytes.subarray(0, end));
  }
  return `"${visible(unpack(trytes, packingOf(kind)).text)}"`;
}

/** The data that has names, first what the author named. Names that begin with two underlines come from the compiler or the library. */
export function variablesOf(all: readonly DataDto[]): (DataDto & { name: string })[] {
  const named = all.filter((item): item is DataDto & { name: string } => item.name !== null);
  const isInner = ({ name }: { name: string }): boolean => name.startsWith('__');
  return [...named.filter((item) => !isInner(item)), ...named.filter(isInner)];
}

/** The type on one line, for example "word × 12" or "5 × (char × 10, word)". */
export function typeText({ repeat, groups }: DataDto): string {
  const parts = groups.map(({ kind, count }) => (count > 1 ? `${kindName(kind)} × ${count}` : kindName(kind))).join(', ');
  return repeat > 1 ? `${repeat} × (${parts})` : parts;
}

/** A variable on one line, as far as its trytes are here. */
export function dataText(data: DataDto, trytes: Int16Array): string {
  const isPlain = data.groups.length === 1;
  let text = '';
  let at = 0;
  for (let element = 0; element < data.repeat; element++) {
    const parts: string[] = [];
    let isCut = false;
    for (const { kind, count } of data.groups) {
      const size = sizeOfKind(kind);
      const values: string[] = [];
      if (isPacked(kind) || (kind === 'char' && count > 1)) {
        isCut ||= at >= trytes.length;
        if (!isCut) {
          values.push(textOf(kind, trytes.subarray(at, at + count)));
        }
      } else {
        for (let i = 0; i < count; i++) {
          if (at + (i + 1) * size > trytes.length || (values.length + 1) * 3 > MOST_TEXT) {
            isCut = true;
            break;
          }
          values.push(one(kind, trytes, at + i * size));
        }
      }
      if (values.length > 0) {
        parts.push(values.join(isPlain ? '  ' : ' '));
      }
      if (isCut) {
        break;
      }
      at += count * size;
    }
    text += `${element > 0 ? ' ' : ''}${isPlain ? parts.join('') : `{${parts.join(', ')}${isCut ? ' ...' : '}'}`}`;
    if (isCut || text.length > MOST_TEXT) {
      return text.length > MOST_TEXT ? `${text.slice(0, MOST_TEXT)} ...` : isPlain ? `${text} ...` : text;
    }
  }
  return text;
}

const toWord = (value: number): number[] => {
  const high = Math.round(value / CODES);
  return [value - high * CODES, high];
};

/** The trytes for what was typed into a value of this kind, or null when it does not fit. */
export function parseTyped(kind: DataKind, typed: string): number[] | null {
  const text = typed.trim();
  const inRange = (value: number | null, most: number): number | null => (value !== null && Number.isInteger(value) && Math.abs(value) <= most ? value : null);
  switch (kind) {
    case 'word':
    case 'pointer': {
      const value = inRange(parseNumber(text.replace(/^→/, '')), WORD_MAX);
      return value === null ? null : toWord(value);
    }
    case 'float': {
      const value = text === '' ? NaN : Number(text);
      const word = Number.isFinite(value) ? encodeFloat(value) : null;
      return word === null ? null : toWord(word);
    }
    case 'tcd': {
      const value = /^[-+]?\d+$/.test(text) ? inRange(Number(text), 999_999) : null;
      if (value === null) {
        return null;
      }
      const digits = Array.from(String(Math.abs(value)), Number).reduce((sum, digit) => 27 * sum + digit, 0);
      return toWord(value < 0 ? -digits : digits);
    }
    case 'trit': {
      const value = text === '+' ? 1 : text === '-' ? -1 : inRange(parseNumber(text), 1);
      return value === null ? null : [value];
    }
    case 'char': {
      const escape = /^\\(-?\d+|[abtnr\\])$/.exec(text)?.[1];
      if (escape !== undefined) {
        const code = /\d/.test(escape) ? inRange(Number(escape), TRYTE_MAX) : { a: 7, b: 8, t: 9, n: 10, r: 13, '\\': 92 }[escape];
        return code === null || code === undefined ? null : [code];
      }
      const codes = Array.from(typed === '␣' ? ' ' : typed, (character) => character.codePointAt(0)!);
      return codes.length > 0 && codes.every((code) => code <= TRYTE_MAX) ? codes : null;
    }
    case 'tryte': {
      const value = inRange(parseNumber(text), TRYTE_MAX);
      return value === null ? null : [value];
    }
    default:
      return null;
  }
}
