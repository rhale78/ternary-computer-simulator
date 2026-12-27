/** The variables of a function, in words and numbers. */
import type { DataKind, Variable } from '../../net/protocol';
import { quoted, valueText } from './typed';

/** So many elements of an array are shown at once. */
export const PAGE = 50;

const KINDS: Record<string, DataKind> = { i: 'word', c: 'char', t: 'trit', f: 'float' };

/** How a value of this type is written and edited; null for structs and arrays. */
export const kindOf = (code: string): DataKind | null => (code[0] === '*' ? 'pointer' : (KINDS[code] ?? null));

const UNKNOWN = {
  unset: 'no value yet',
  nowhere: 'not in memory or a register at this point',
  lost: 'not known: a called function has used its register',
};

const counted = (count: number, one: string): string => `${count} ${one}${count === 1 ? '' : 's'}`;

export function valueOf({ code, state, value, text, isCut, target, parts }: Variable): string {
  if (state !== 'known') {
    return UNKNOWN[state];
  }
  const written = text && `${quoted(text)}${isCut ? ' ...' : ''}`;
  const kind = kindOf(code);
  if (kind === null || value === null) {
    return written ?? (code[0] === '#' ? counted(parts, 'member') : code[0] === '[' ? counted(parts, 'element') : '');
  }
  const shown = valueText(kind, value, 0);
  if (kind === 'char') {
    return `'${value === 32 ? ' ' : shown}' ${value}`;
  }
  return kind === 'pointer' ? [shown, written ?? target].filter(Boolean).join(' ') : shown;
}

/** What the tip of a variable says when it is not what it was at the stop before; null when it is, or when it is new. */
export function changeOf(before: Variable | null, now: Variable): string | null {
  if (before === null) {
    return null;
  }
  const old = valueOf(before);
  if (old !== valueOf(now)) {
    return `Was ${old}`;
  }
  return before.contents !== now.contents ? 'Something in it has changed' : null;
}

/** Where the server finds the parts, or null when there is nothing to open. */
export const whereParts = ({ code, value, address, parts }: Variable): number | null => (parts === 0 ? null : code[0] === '*' ? value : address);

export interface Page {
  first: number;
  last: number;
  /** The first element of the page before this one. */
  before: number | null;
  after: number | null;
}

export function pageOf(total: number, from: number): Page {
  const first = from < total ? from : 0;
  const last = Math.min(total, first + PAGE) - 1;
  return { first, last, before: first > 0 ? Math.max(0, first - PAGE) : null, after: last + 1 < total ? last + 1 : null };
}

export function placeText({ state, register, address }: Variable): string {
  if (state !== 'known') {
    return '';
  }
  return register !== null ? `in register ${register}` : address !== null ? `at address ${address}` : 'not in memory now; the compiler or the stack still knows the value';
}

export function tipOf(name: string, variable: Variable): string {
  const known = variable.state === 'known' && variable.value !== null;
  return `${name}${known ? ' = ' : ': '}${valueOf(variable)}\n${[variable.type, placeText(variable)].filter(Boolean).join(', ')}`;
}
