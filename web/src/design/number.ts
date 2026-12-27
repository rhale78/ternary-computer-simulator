/** Balanced ternary for people: reading and writing the notations of docs/spec/01-isa.md. */
import type { Trit } from '../net/protocol';

export const TRYTE_TRITS = 9;
export const WORD_TRITS = 18;
export const TRYTE_MAX = 9841;
export const WORD_MAX = 193_710_244;

export type NumberFormat = 'decimal' | 'trits' | 'base27';

const BASE27 = 'MNPQRSTUVWXYZ0123456789ABCD';
const ESCAPES: Record<string, number> = { n: 10, r: 13, t: 9, b: 8, a: 7, e: 27, '0': 0, '\\': 92, '"': 34, "'": 39 };

/** Largest value of a number with this many trits. */
export const maxOf = (width: number): number => (3 ** width - 1) / 2;

/** Letters that the longest number of this many trits takes, with its sign and its commas. */
export const decimalRoom = (width: number): number => (-maxOf(width)).toLocaleString('en-US').length;

/** Keeps the low trits, as the hardware does when a result does not fit. */
export function wrap(value: number, width: number): number {
  const span = 3 ** width;
  const max = (span - 1) / 2;
  return ((((value + max) % span) + span) % span) - max;
}

/** The trits of a value, highest first. */
export function toTrits(value: number, width: number): Trit[] {
  const trits = new Array<Trit>(width).fill(0);
  let rest = wrap(value, width);
  for (let i = width - 1; i >= 0; i--) {
    const next = Math.round(rest / 3);
    // The + 0 turns -0 into 0.
    trits[i] = (rest - next * 3 + 0) as Trit;
    rest = next;
  }
  return trits;
}

/** With signs, as everywhere in the interface: "0+-". */
export function formatTrits(value: number, width: number, group = 0): string {
  const trits = toTrits(value, width);
  let text = '';
  for (let i = 0; i < width; i++) {
    if (group > 0 && i > 0 && (width - i) % group === 0) {
      text += ' ';
    }
    text += trits[i] === 1 ? '+' : trits[i] === -1 ? '-' : '0';
  }
  return text;
}

export function formatBase27(value: number, digits: number): string {
  let rest = wrap(value, digits * 3);
  let text = '';
  for (let i = 0; i < digits; i++) {
    const next = Math.round(rest / 27);
    text = BASE27[rest - next * 27 + 13] + text;
    rest = next;
  }
  return text;
}

/** With prefix the result is a literal that the assembler, the compiler and parseNumber accept. */
export function formatValue(value: number, width: number, format: NumberFormat, prefix = false): string {
  switch (format) {
    case 'decimal':
      return String(value);
    case 'trits':
      // Signs are digits only when the first digit is one, so the literal has no zeros in front.
      return prefix ? '0t' + (formatTrits(value, width).replace(/^0+/, '') || '0') : formatTrits(value, width);
    case 'base27':
      return (prefix ? '0z' : '') + formatBase27(value, Math.ceil(width / 3));
  }
}

/** Reads 42, 1,594,323, 0t1T0, 0t+-0, 0z01M, 0x1F and 'x', each with an optional sign. Null when it is none of these. */
export function parseNumber(input: string): number | null {
  const text = input.trim();
  const match = /^([+-]?)(.+)$/su.exec(text);
  if (!match) {
    return null;
  }
  const sign = match[1] === '-' ? -1 : 1;
  const magnitude = parseMagnitude(match[2]);
  return magnitude === null ? null : sign * magnitude + 0;
}

function parseMagnitude(text: string): number | null {
  if (/^\d+$/.test(text) || /^\d{1,3}(,\d{3})+$/.test(text)) {
    return Number(text.replaceAll(',', ''));
  }
  // As in the assembler: + and - are digits only when the first digit is one of them, so 0t1-0 is a subtraction.
  if (/^0t([1T0]+|[+-][+0-]*)$/i.test(text)) {
    return [...text.slice(2)].reduce((sum, digit) => sum * 3 + (digit === '1' || digit === '+' ? 1 : digit === '0' ? 0 : -1), 0);
  }
  if (/^0z[0-9A-DM-NP-Z]+$/i.test(text)) {
    return [...text.slice(2).toUpperCase()].reduce((sum, digit) => sum * 27 + BASE27.indexOf(digit) - 13, 0);
  }
  if (/^0x[0-9A-F]+$/i.test(text)) {
    return Number(text);
  }
  const character = /^'(\\?)(.)'$/su.exec(text);
  if (character) {
    return character[1] ? (ESCAPES[character[2]] ?? null) : (character[2].codePointAt(0) ?? null);
  }
  return null;
}
