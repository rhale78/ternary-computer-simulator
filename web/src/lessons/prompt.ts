import { COLUMNS, textOf } from '../screen/feed';

const TEXT_MODE = 0;

/** Is the shell waiting for a command? Then the text up to the cursor is a path and nothing but the prompt sign. */
export function atPrompt(picture: Int16Array | null): boolean {
  if (!picture || picture[0] !== TEXT_MODE || picture[1] < 0) {
    return false;
  }
  const row = Math.floor(picture[1] / COLUMNS);
  return /^[A-Z]:\\[^>]*>$/.test(textOf(picture, row, 0, picture[1] % COLUMNS));
}

/** Is this a long text that waits for a key after each page? Leaving it loses nothing. */
export function inPager(picture: Int16Array | null): boolean {
  if (!picture || picture[0] !== TEXT_MODE || picture[1] < 0) {
    return false;
  }
  return textOf(picture, Math.floor(picture[1] / COLUMNS), 0, COLUMNS).startsWith('-- More --');
}
