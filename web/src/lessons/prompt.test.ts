import { describe, expect, it } from 'vitest';
import { SCREEN_HEADER } from '../net/protocol';
import { atPrompt, inPager } from './prompt';

function picture(lines: string[], cursorRow: number, cursorColumn: number, mode = 0): Int16Array {
  const block = new Int16Array(SCREEN_HEADER + 80 * 25 * 2);
  block[0] = mode;
  block[1] = cursorRow * 80 + cursorColumn;
  lines.forEach((line, row) => [...line].forEach((letter, column) => (block[SCREEN_HEADER + (row * 80 + column) * 2] = letter.charCodeAt(0))));
  return block;
}

describe('is the shell waiting for a command?', () => {
  it('sees the prompt left of the cursor, on every drive and in every folder', () => {
    expect(atPrompt(picture(['x', 'C:\\>'], 1, 4))).toBe(true);
    expect(atPrompt(picture(['H:\\WORK\\C>'], 0, 10))).toBe(true);
  });

  it('does not take a half-typed line for an empty prompt', () => {
    expect(atPrompt(picture(['C:\\>DIR'], 0, 7))).toBe(false);
  });

  it('sees that a program is on the screen', () => {
    expect(atPrompt(picture([' File  Edit  Search', '', 'C:\\>'], 1, 1))).toBe(false);
    expect(atPrompt(picture(['C:\\>'], 0, 4, 1))).toBe(false);
    expect(atPrompt(null)).toBe(false);
  });
});

it('knows a page that only waits for a key from a program somebody works with', () => {
  expect(inPager(picture(['text', '-- More --'], 1, 10))).toBe(true);
  expect(inPager(picture(['text', '-- More --', 'C:\\>'], 2, 4))).toBe(false);
  expect(inPager(picture([' File  Edit  Search'], 0, 0))).toBe(false);
  expect(inPager(null)).toBe(false);
});
