import { LEVEL_CONFLICT, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';

const SIGNS = ['-', '0', '+', '~', '!'];
/** One character per level code, as TritText shows it. */
export const signOf = (level: number): string => SIGNS[level] ?? '?';

export function levelWords(level: number): string {
  switch (level) {
    case LEVEL_MINUS:
      return '-, the wire is at -5 V';
    case LEVEL_ZERO:
      return '0, the wire is at 0 V';
    case LEVEL_PLUS:
      return '+, the wire is at +5 V';
    case LEVEL_CONFLICT:
      return 'conflict, two outputs disagree';
    default:
      return 'floating, nobody drives the wire';
  }
}

/** "A", "A and B", "A, B and C" */
export function list(words: readonly string[]): string {
  return words.length < 2 ? (words[0] ?? '') : `${words.slice(0, -1).join(', ')} and ${words.at(-1)}`;
}
