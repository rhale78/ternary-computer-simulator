// From the shaped blocks of a page to HTML. The policy of the server allows no style and no script inside of a page,
// so everything that looks or moves is named by a class and lives in theme/.
import { isOutside, outside, ownId, placeHere } from './addresses.mjs';
import { codeHtml } from './code.mjs';
import { diagram } from './diagram.mjs';
import { LEVELS, SHEETS, levelsOf } from './forms.mjs';
import { tag, together } from './html.mjs';
import { wordsExplained } from './links.mjs';
import { inline, plain } from './markdown.mjs';
import { Missing, Refusal } from './refusal.mjs';

const AGES = ['age 8 to 11', 'age 12 to 17', 'first years at a university', 'late studies, engineers', 'open questions'];

/** Signs for the boxes, drawn for this book. */
const line = (d) => tag('path', { d });
const SIGNS = new Map([
  ['try', line('M5 3l8 5-8 5z')],
  ['binary', line('M4 4v8M9 4h4v8H9z')],
  ['careful', line('M8 2l6.5 12h-13zM8 6.500v4M8 12v.5')],
  ['curious', together(tag('circle', { cx: 7, cy: 7, r: 4.5 }), line('M10.500 10.500L14 14'))],
  ['teachers', line('M2 3h12v8H2zM5 14l3-3 3 3')],
  ['pause', line('M4 2v12M4 3h8l-2 2.500L12 8H4')],
  ['plain', line('M4 3h8v10H4zM6 6h4M6 9h4')],
]);

/** A column of text is 704 points wide. In a picture much wider than that the letters get too small to read. */
const WIDE = 1000;

export const levelName = ([low, high]) => (low === 0 && high === LEVELS.length - 1 ? 'all levels' : low === high ? LEVELS[low] : `${LEVELS[low]} to ${LEVELS[high]}`);

/** Five steps, and the ones a text is for. */
export function levelMark(levels) {
  const [low, high] = levels;
  return tag('span', { class: 'levels', title: low === high ? AGES[low] : levelName(levels) },
    tag('span', { class: 'steps', 'aria-hidden': 'true' }, LEVELS.map((_, i) => tag('i', { class: i >= low && i <= high && 'on' }))), levelName(levels));
}

const outsideLink = (address, words) => tag('a', { class: 'out', href: outside(address), rel: 'noopener noreferrer' }, words);

/**
 * The marks inside of a line. `link` and `image` answer with HTML, `text` may put marks around words (the glossary).
 * Without them a link inside of the book is only its words, and a picture its description.
 */
export function inlineHtml(nodes, { link, image, text } = {}) {
  const all = (some) => some.map(one);
  const one = (node) => {
    switch (node.type) {
      case 'text':
        return text ? text(node.value) : node.value;
      case 'code':
        return tag('code', {}, node.value);
      case 'break':
        return tag('br');
      case 'image':
        return image ? image(node) : tag('em', {}, node.alt);
      case 'link': {
        // No link and no glossary word inside of a link
        const words = inlineHtml(node.children, { image });
        return isOutside(node.href) ? outsideLink(node.href, words) : link ? link(node, words) : words;
      }
      case 'tag':
        return tag(node.name, {}, all(node.children));
      default:
        return tag(node.type, {}, all(node.children));
    }
  };
  return together(all(nodes));
}

/**
 * @typedef {object} Site what a page has to know of the others
 * @property {(address: string) => { href: Address, ref?: string, term?: string } | { source: string }} link
 * @property {(address: string) => { src: Address, width?: number, height?: number }} image
 * @property {(text: string, known: Set<string>) => { before: string, word: string, term: string, href: Address } | null} nextTerm
 * @property {(term: string) => string} idOfTerm
 * @property {(text: string) => string | null} fileOf the name of the file in the book that holds this program
 */

/** The hidden place on a page where the meaning of a glossary word stands */
export const meaningId = (id) => ownId(`meaning-${id}`);

export class Renderer {
  /** @param {{ glossary?: boolean, showAnswers?: boolean, kind?: string }} page @param {Site} site @param {(line: number, what: string) => void} complain */
  constructor(page, site, complain) {
    this.page = page;
    this.site = site;
    this.complain = complain;
    this.line = 1;
    this.headings = [];
    this.meanings = new Set();
    this.questions = 0;
    this.drawings = 0;
  }

  /** Runs with the line of a block, so that a refusal inside of it can say where. */
  at(line, run) {
    const before = this.line;
    this.line = line ?? before;
    try {
      return run();
    } catch (error) {
      if (error instanceof Refusal && error.line === undefined) {
        error.line = this.line;
      }
      throw error;
    } finally {
      this.line = before;
    }
  }

  words(text, { terms = false, inTable = false } = {}) {
    const nodes = inline(text, (what) => this.complain(this.line, what));
    return inlineHtml(nodes, {
      link: (node, words) => this.link(node, words, inTable),
      image: (node) => this.image(node.src, node.alt, true),
      text: terms && !this.page.glossary ? (value) => this.withTerms(value) : undefined,
    });
  }

  link(node, words, inTable) {
    const target = this.found(() => this.site.link(node.href));
    if (target === null) {
      return words;
    }
    if (target.source !== undefined) {
      const said = plain(node.children).includes(target.source.split('/').at(-1) || target.source);
      return tag('span', { class: 'source' }, words, !said && [' ', tag('code', {}, target.source)]);
    }
    if (target.term && !this.page.glossary) {
      this.meanings.add(target.term);
      return this.term(target.term, target.href, words);
    }
    return tag('a', { href: target.href, 'data-ref': !inTable && target.ref }, words);
  }

  /** Null, and a complaint, when something is missing. */
  found(run) {
    try {
      return run();
    } catch (error) {
      if (!(error instanceof Missing)) {
        throw error;
      }
      this.complain(this.line, error.message);
      return null;
    }
  }

  term(term, href, words) {
    return tag('a', { class: 'term', href, 'aria-describedby': meaningId(this.site.idOfTerm(term)) }, words);
  }

  withTerms(text) {
    const made = [];
    let rest = text;
    for (let found = this.site.nextTerm(rest, this.meanings); found; found = this.site.nextTerm(rest, this.meanings)) {
      this.meanings.add(found.term);
      made.push(found.before, this.term(found.term, found.href, found.word));
      rest = rest.slice(found.before.length + found.word.length);
    }
    return [...made, rest];
  }

  image(address, alt, small = false) {
    const found = this.found(() => this.site.image(address));
    if (found === null) {
      return tag('em', {}, alt);
    }
    const { src, width, height } = found;
    const size = { width: width && Math.round(width), height: height && Math.round(height), loading: 'lazy' };
    const picture = tag('img', { src, alt, ...size });
    if (small) {
      return picture;
    }
    const whole = tag('a', { class: 'zoom', href: src }, picture);
    return !(width > WIDE) ? whole : [whole, tag('div', { class: 'scroll real-size', tabindex: 0, role: 'region', 'aria-label': 'The same picture in its real size. It scrolls sideways.' },
      tag('img', { src, alt: '', ...size, 'aria-hidden': 'true' }))];
  }

  blocks(blocks) {
    const made = [];
    for (let i = 0; i < blocks.length; i++) {
      if (blocks[i].ids) {
        let end = i;
        while (end < blocks.length && blocks[end].ids) {
          end++;
        }
        made.push(tag('dl', { class: 'glossary' }, blocks.slice(i, end).map((one) => this.at(one.line, () => this.explained(one)))));
        i = end - 1;
      } else if (this.page.kind !== 'worksheet' || blocks[i].type !== 'heading' || blocks[i + 1]?.type !== 'answers') {
        // On a worksheet the answers stand in its second page, below their questions, so their heading would stand alone.
        made.push(this.at(blocks[i].line, () => this.block(blocks[i])));
      }
    }
    return together(made);
  }

  explained(block) {
    const lead = /^((?:\*\*[^*:]+\*\*(?:,\s*)?)+(?:\s*\([^)]*\))?):\s*([\s\S]*)$/.exec(block.text);
    const more = /\(([^)]*)\)$/.exec(lead[1])?.[0];
    return [wordsExplained(block.text).map((word, i) => tag('dt', { id: block.ids[i] }, this.words(word), more && [' ', tag('small', {}, this.words(more))])), tag('dd', {}, this.words(lead[2]))];
  }

  block(block) {
    switch (block.type) {
      case 'heading': {
        // The page has one heading of the first level, its name.
        const level = Math.min(6, Math.max(2, block.level));
        this.headings.push({ id: block.id, level, text: plain(inline(block.text)) });
        return tag(`h${level}`, { id: block.id }, this.words(block.text), tag('a', { class: 'here needs-js', href: placeHere(block.id), 'aria-label': 'Link to this place' }, '#'));
      }
      case 'para':
        return tag('p', {}, this.words(block.text, { terms: true }));
      case 'code':
        return (block.lang === 'mermaid' && this.found(() => diagram(block.text, ++this.drawings))) || codeHtml(block, { fileOf: this.site.fileOf, complain: (what) => this.complain(block.line, what) });
      case 'rule':
        return block.write ? tag('p', { class: 'write' }, tag('span', { class: 'unseen' }, 'Room to write')) : tag('hr');
      case 'room':
        return tag('div', { class: `room cm${block.cm}` }, tag('span', { class: 'unseen' }, 'Room to draw'));
      case 'list':
        return this.list(block);
      case 'table':
        return this.table(block);
      case 'quote':
        return tag('blockquote', {}, this.blocks(block.blocks));
      case 'details':
        return tag('details', { class: /^answer/i.test(block.summary) ? 'answer' : 'more' }, tag('summary', {}, this.words(block.summary)), tag('div', {}, this.blocks(block.blocks)));
      case 'box':
        return this.box(block);
      case 'figure':
        return this.figure(block);
      case 'exercises':
        return this.exercises(block);
      case 'answers':
        return this.answers(block);
      default:
        throw new Error(`No picture of ${block.type}`);
    }
  }

  list(block) {
    const items = block.items.map((item) => {
      const [first, ...others] = item.blocks;
      return tag('li', {}, !block.loose && first?.type === 'para' ? [this.at(first.line, () => this.words(first.text, { terms: true })), this.blocks(others)] : this.blocks(item.blocks));
    });
    return block.ordered ? tag('ol', { start: block.items[0].number !== 1 && block.items[0].number }, items) : tag('ul', {}, items);
  }

  table(block, name = this.page.kind === 'plan' ? 'weeks' : this.page.kind === 'rubric' ? 'rubric' : null) {
    const fill = !name && SHEETS.includes(this.page.kind) && block.rows.some((row) => row.some((cell) => cell === ''));
    const levelColumn = block.head.findIndex((cell) => /^level$/i.test(cell));
    const align = (i) => ['right', 'center'].includes(block.align[i]) && block.align[i];
    const heads = block.head.map((cell) => this.words(cell, { inTable: true }));
    const rows = block.rows.map((row) => tag('tr', {}, row.map((cell, i) => {
      const levels = i === levelColumn && cell.length < 40 ? levelsOf(cell) : null;
      const inside = levels ? levelMark(levels) : this.words(cell, { inTable: true });
      if (name && i === 0) {
        return tag('th', { scope: 'row' }, inside);
      }
      // On a telephone the cells of a week stand below each other and need their name.
      return tag('td', { class: align(i) }, name === 'weeks' && tag('span', { class: 'cell-name', 'aria-hidden': 'true' }, heads[i]), inside);
    })));
    const empty = block.head.every((cell) => cell === '');
    const head = !empty && tag('thead', {}, tag('tr', {}, block.head.map((cell, i) => (cell === '' ? tag('td') : tag('th', { scope: 'col', class: align(i) }, heads[i])))));
    return tag('div', { class: 'scroll' }, tag('table', { class: name ?? (fill && 'fill') }, head, tag('tbody', {}, rows)));
  }

  box(block) {
    const sign = tag('svg', { viewBox: '0 0 16 16', 'aria-hidden': 'true' }, SIGNS.get(block.kind) ?? SIGNS.get('plain'));
    return tag('aside', { class: `box ${SIGNS.has(block.kind) ? block.kind : 'plain'}`, 'aria-label': block.title },
      tag('p', { class: 'box-name' }, sign, tag('span', {}, block.title), block.levels && levelMark(block.levels)), this.blocks(block.blocks));
  }

  figure(block) {
    return tag('figure', {}, block.images.map((one) => this.image(one.src, one.alt)), block.caption && tag('figcaption', {}, this.words(block.caption)),
      block.words && tag('details', { class: 'words' }, tag('summary', {}, 'The picture in words'), this.blocks(block.words)));
  }

  exercises(block) {
    return tag('ol', { class: 'exercises' }, block.items.map((item) => this.at(item.line, () => {
      const chip = item.levels && [levelMark(item.levels), ' '];
      const [first, ...others] = item.blocks;
      const text = first?.type === 'para' ? [tag('p', {}, chip, this.words(first.text)), this.blocks(others)] : [chip, this.blocks(item.blocks)];
      return tag('li', { value: item.number }, text, item.choices && this.choices(item), this.answer(item));
    })));
  }

  answer(item) {
    if (!item.answer) {
      return null;
    }
    const letter = item.right && tag('p', {}, tag('b', {}, item.right), ' is right.');
    if (this.page.kind === 'worksheet') {
      return this.page.showAnswers && tag('div', { class: 'answer shown' }, letter, this.blocks(item.answer));
    }
    return tag('details', { class: 'answer' }, tag('summary', {}, 'Answer', tag('span', { class: 'unseen' }, ` to exercise ${item.number}`)), tag('div', {}, letter, this.blocks(item.answer)));
  }

  choices(item) {
    const name = `question-${++this.questions}`;
    return tag('fieldset', { class: 'choices', 'data-right': item.right && this.page.kind !== 'worksheet' && item.right }, tag('legend', { class: 'unseen' }, 'Choose one'),
      item.choices.map((one) => tag('label', {}, tag('input', { type: 'radio', name, value: one.letter }), tag('span', {}, tag('b', {}, one.letter), ' ', this.words(one.text)))),
      tag('p', { class: 'verdict', role: 'status' }));
  }

  answers(block) {
    if (this.page.kind === 'worksheet') {
      return null;
    }
    return [
      block.count > 0 && tag('p', { class: 'answers-note' }, 'Each answer waits below its exercise. Try first. ', tag('button', { type: 'button', class: 'open-answers needs-js', 'aria-pressed': 'false' }, 'Open all answers')),
      block.count > 0 && tag('p', { class: 'on-paper' }, 'The answers are not on this sheet. To print them, too, choose "Open all answers" on the page first.'),
      block.blocks.length > 0 && tag('details', { class: 'answer' }, tag('summary', {}, block.count ? 'More answers' : 'The answers'), tag('div', {}, this.blocks(block.blocks))),
    ];
  }
}
