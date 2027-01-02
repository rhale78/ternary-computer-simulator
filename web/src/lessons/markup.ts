export type Piece =
  | { kind: 'text' | 'bold' | 'code' | 'trits'; text: string }
  /** Opens a part of the circuit. */
  | { kind: 'link'; text: string; path: string }
  /** Opens a chapter of the readable book in another tab. */
  | { kind: 'book'; text: string; path: string };

/** `1-counting/01-the-balance-scale#exercises` is the way of a chapter without its ending; an empty one means the first page. */
export function bookAddress(path: string): string {
  if (path === '') {
    return `${import.meta.env.BASE_URL}book/`;
  }
  const [, chapter, place] = /^((?:[\w-]+\/)*[\w-]+)(#[a-z0-9-]+)?$/.exec(path) ?? [];
  if (chapter === undefined) {
    throw new Error(`"${path}" is no chapter of the book`);
  }
  return `${import.meta.env.BASE_URL}book/${chapter}.html${place ?? ''}`;
}

/** Paragraphs are separated by blank lines; line breaks inside one do not count. */
export const paragraphs = (text: string): string[] =>
  text
    .split(/\n\s*\n/)
    .map((paragraph) => paragraph.replace(/\s+/g, ' ').trim())
    .filter((paragraph) => paragraph.length > 0);

const MARKUP = /\*\*(.+?)\*\*|<([^<>]+)>|\{([-0+]+)\}|\[\[([^|\]]*)\|(.+?)\]\]/g;

/** **bold**, <code>, {+0-} for coloured trits, [[path|words]] for a link into the circuit, [[book:chapter|words]] for one into the book. */
export function parse(paragraph: string): Piece[] {
  const pieces: Piece[] = [];
  let at = 0;
  for (const match of paragraph.matchAll(MARKUP)) {
    if (match.index > at) {
      pieces.push({ kind: 'text', text: paragraph.slice(at, match.index) });
    }
    const [, bold, code, trits, path, words] = match;
    if (bold !== undefined) {
      pieces.push({ kind: 'bold', text: bold });
    } else if (code !== undefined) {
      pieces.push({ kind: 'code', text: code });
    } else if (trits !== undefined) {
      pieces.push({ kind: 'trits', text: trits });
    } else if (path?.startsWith('book:')) {
      pieces.push({ kind: 'book', text: words ?? '', path: path.slice('book:'.length) });
    } else {
      pieces.push({ kind: 'link', text: words ?? '', path: path ?? '' });
    }
    at = match.index + match[0].length;
  }
  if (at < paragraph.length) {
    pieces.push({ kind: 'text', text: paragraph.slice(at) });
  }
  return pieces;
}
