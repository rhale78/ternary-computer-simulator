// What a link in a text means: a file of the repository, and a place in it.
import { posix } from 'node:path';
import { checkAddress, Places, shown } from './addresses.mjs';
import { inline, parse, plain } from './markdown.mjs';
import { Missing, Refusal } from './refusal.mjs';
import { isForTeachers } from './sources.mjs';

/** A page with the name "Glossary", also with a number in front or a word before it. */
export const isGlossary = (blocks) => blocks[0]?.type === 'heading' && /\bglossary$/i.test(blocks[0].text);

/** "**EPC**, **EFL**: two registers" explains two words, "**damage** (in WIN): ..." one. */
export function wordsExplained(text) {
  const lead = /^((?:\*\*[^*:]+\*\*(?:,\s*)?)+)(?:\s*\([^)]*\))?:\s/.exec(text);
  return lead ? [...lead[1].matchAll(/\*\*([^*]+)\*\*/g)].map((match) => match[1]) : [];
}

const seen = new WeakMap();

/**
 * The places in a page that a link may name: its headings, and the words that a glossary explains.
 * They are written into the blocks, too (`id`, `ids`). Whoever has parsed the page already gives its blocks.
 */
export function placesOf(sources, name, blocks) {
  if (!seen.has(sources)) {
    seen.set(sources, new Map());
  }
  const pages = seen.get(sources);
  if (blocks || !pages.has(name)) {
    const places = new Places();
    const all = blocks ?? parse(sources.text(name));
    const explains = isGlossary(all);
    (function visit(some) {
      for (const block of some) {
        if (block.type === 'heading') {
          block.id = places.add(plain(inline(block.text)));
        } else if (explains && block.type === 'para' && some === all && wordsExplained(block.text).length) {
          block.ids = wordsExplained(block.text).map((word) => places.add(plain(inline(word))));
        }
        visit(block.blocks ?? []);
        (block.items ?? []).forEach((item) => visit(item.blocks));
      }
    })(all);
    pages.set(name, places);
  }
  return pages.get(name);
}

/**
 * The file that a link in the file `from` means. Refuses what lies outside of the repository or is for teachers only.
 * @returns {{ name: string, kind: 'file' | 'folder', place?: string }} `place` is the id in the page
 */
export function findTarget(sources, from, address) {
  checkAddress(address);
  const [way, ...rest] = address.split('#');
  let decoded;
  let place;
  try {
    decoded = decodeURIComponent(way);
    place = rest.length ? decodeURIComponent(rest.join('#')) : undefined;
  } catch {
    throw new Refusal(`${shown(address)} is not a proper address`);
  }
  if (decoded !== way) {
    checkAddress(decoded);
  }
  const name = decoded === '' ? from : posix.join(posix.dirname(from), decoded).replace(/\/$/, '');
  if (/^\.\.?(\/|$)/.test(name)) {
    throw new Refusal(`${shown(address)} lies outside of the repository`);
  }
  if (isForTeachers(name) && !isForTeachers(from)) {
    throw new Refusal(`${shown(address)} leads to what only teachers may see`);
  }
  const kind = sources.kind(name);
  // Places are known in the pages of the book. What lies elsewhere is only named.
  if (place === undefined || !name.endsWith('.md') || (!name.startsWith('docs/') && !isForTeachers(name))) {
    return { name, kind };
  }
  const id = placesOf(sources, name).get(place);
  if (id === undefined) {
    throw new Missing(`there is no place "${place}" in ${name}`);
  }
  return { name, kind, place: id };
}
