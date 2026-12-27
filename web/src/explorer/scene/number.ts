import { formatValue, maxOf, type NumberFormat } from '../../design/number';
import { valueOf } from '../draw/levels';
import { LEVEL_UNKNOWN } from '../draw/palette';
import type { TritRun } from '../layout/types';
import { instructionText } from '../names/instruction';
import { levelText } from '../ui/nets';

const decimal = (value: number): string => value.toLocaleString('en-US');

/** Trits of three trytes: an instruction with its constant, or whatever else memory delivers at once. */
const THREE = 27;

/**
 * The number on a bus in the notation of the settings; a wave while some of it has no valid level. As one decimal number
 * three trytes would say nothing, so there it is the instruction, or the trytes one by one.
 * @param instruction Whether three trytes on this bus are an instruction.
 */
export function numberText(levels: Uint8Array, trits: readonly TritRun[], width: number, format: NumberFormat, instruction = false): string {
  const value = valueOf(levels, { trits });
  if (value === null) {
    const known = trits.some(([first, count]) => levels.subarray(first, first + count).some((level) => level !== LEVEL_UNKNOWN));
    return known ? '~' : '?';
  }
  if (format !== 'decimal') {
    return formatValue(value, width, format);
  }
  if (width !== THREE) {
    return decimal(value);
  }
  const text = instruction ? instructionText(levelText(levels, trits.flatMap(([first, count]) => Array.from({ length: count }, (_, i) => first + i)))) : null;
  return text === null ? trytesOf(value).join('|') : shortWay(text);
}

/** The three trytes of a value, lowest address first. */
function trytesOf(value: number): number[] {
  const one = 2 * maxOf(9) + 1;
  const middle = Math.round(value / one);
  const high = Math.round(middle / one);
  return [value - middle * one, middle - high * one, high];
}

/** "JLT to 23 before the next instruction" as "JLT -23". */
function shortWay(text: string): string {
  return text.replace(/to (?:(\d+) (before|after) )?the next instruction/g, (_, way: string | undefined, side: string | undefined) => `${side === 'before' ? '-' : '+'}${way ?? 0}`);
}

/** Longest text for a number of this many trits. */
export function lettersOf(width: number, format: NumberFormat): number {
  if (format === 'decimal' && width === THREE) {
    return 3 * String(-maxOf(9)).length + 2;
  }
  return format === 'decimal' ? decimal(-maxOf(width)).length : format === 'trits' ? width : Math.ceil(width / 3);
}
