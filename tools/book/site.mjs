// The whole book: finds the texts, puts them in the order of their tables of contents, and makes a folder of plain files
// that works beside the server and without one. Nothing is written before every page has been made.
import { basename, posix, resolve } from 'node:path';
import { checkAddress, isOutside, ownId, placeHere, wayTo } from './addresses.mjs';
import { languageOf, codeHtml } from './code.mjs';
import { drawing } from './drawings.mjs';
import { EVERYDAY } from './everyday-words.mjs';
import { readPage } from './forms.mjs';
import { frame } from './frame.mjs';
import { forScript } from './html.mjs';
import { findTarget, isGlossary, placesOf, wordsExplained } from './links.mjs';
import { inline, parse, plain } from './markdown.mjs';
import { checkFolder, write } from './output.mjs';
import { inFile, Refusal } from './refusal.mjs';
import { Renderer } from './render.mjs';
import { fontFile, isForTeachers, Sources, themeFiles } from './sources.mjs';

const FONTS = [
  ['saira', 'saira-latin-wdth-normal'], ['saira', 'saira-latin-ext-wdth-normal'], ['saira', 'saira-latin-wdth-italic'],
  ['red-hat-mono', 'red-hat-mono-latin-wght-normal'], ['red-hat-mono', 'red-hat-mono-latin-ext-wght-normal'],
];

/** The shelves, in the order in which they are offered. `to` is the folder in the book. */
const SHELVES = [
  { id: 'start', name: 'Start here', folders: [['docs/start', 'start/']] },
  { id: 'book', name: 'The book', folders: [['docs/book', '']] },
  { id: 'courses', name: 'Courses', folders: [['docs/courses', 'courses/']] },
  {
    id: 'reference', name: 'Reference', to: 'reference/',
    folders: ['guide', 'hardware', 'toolchain', 'os', 'simulator', 'spec'].map((name) => [`docs/${name}`, `reference/${name}/`]),
  },
];
const PROGRAM = /^[A-Z0-9_]{1,8}\.(BAS|C|ASM|TCT)$/;
const PICTURE = /\.(svg|png|gif|jpe?g)$/i;
const KEYS = { id: 'teachers', name: 'For teachers', secret: true, folders: [['teacher-keys', 'teachers/']] };

/**
 * @param {{ root: string, out: string, teacher?: boolean }} options `root`: the repository; `teacher`: with the answer keys, for a folder that is not published
 * @returns {{ pages: number, complaints: string[], fonts: boolean }}
 */
export function buildBook({ root, out, teacher = false }) {
  out = resolve(out);
  checkFolder(root, out, teacher);
  const complaints = [];
  const sources = new Sources(root, { teacher });
  const site = new Site(sources, teacher, (file, line, what) => complaints.push(`${file}:${line}: ${what}`));
  const files = site.build();
  const fonts = addTheme(root, files);
  if (!teacher) {
    sources.checkPublic();
  }
  write(out, files);
  return { pages: [...files.keys()].filter((name) => name.endsWith('.html')).length, complaints, fonts };
}

/** Reads every line once, so that a refusal can name its line. */
function checkMarks(blocks) {
  for (const block of blocks) {
    try {
      const texts = block.type === 'table' ? [block.head, ...block.rows].flat() : [block.type === 'code' ? '' : (block.text ?? block.summary ?? '')];
      texts.forEach((text) => inline(text));
    } catch (error) {
      error.line ??= block.line;
      throw error;
    }
    checkMarks(block.blocks ?? []);
    (block.items ?? []).forEach((item) => checkMarks(item.blocks));
  }
}

class Site {
  constructor(sources, teacher, complain) {
    this.sources = sources;
    this.teacher = teacher;
    this.complain = complain;
    this.pages = new Map();
    this.media = new Map();
    this.codeFiles = new Map();
    this.shelves = [];
  }

  build() {
    for (const shelf of this.teacher ? [...SHELVES, KEYS] : SHELVES) {
      this.readShelf(shelf);
    }
    this.shelves.forEach((shelf) => this.order(shelf));
    this.readGlossaries();
    this.readPrograms();
    const files = new Map();
    const index = { pages: [], places: [] };
    for (const shelf of this.shelves) {
      shelf.pages.forEach((page, i) => {
        page.before = shelf.pages[i - 1];
        page.next = shelf.pages[i + 1];
        this.render(page, files, index);
      });
    }
    // Pages of programs come at the end, because the texts say which are wanted.
    for (const page of this.codeFiles.values()) {
      files.set(page.url, frame({ ...page, site: this, headings: [], meanings: [] }));
    }
    for (const [url, { content }] of this.media) {
      files.set(url, content);
    }
    files.set('theme/index.js', `self.ternBookIndex=${forScript(index)};\n`);
    return files;
  }

  readShelf(shelf) {
    const made = { ...shelf, pages: [], sections: [] };
    for (const [from, to] of shelf.folders) {
      for (const file of this.sources.all(from).filter((one) => one.endsWith('.md'))) {
        const way = file.slice(from.length + 1);
        const say = (line, what) => this.complain(file, line, what);
        const read = inFile(file, () => {
          const blocks = parse(this.sources.text(file), say);
          checkMarks(blocks);
          placesOf(this.sources, file, blocks);
          return { ...readPage(blocks, { complain: say, teacher: shelf.secret }), glossary: isGlossary(blocks), all: blocks };
        });
        if (read.secret) {
          continue;
        }
        const page = {
          ...read, id: read.all[0]?.id, file, shelf: made, from, kind: read.head.kind,
          url: to + (basename(way) === 'README.md' ? `${way.slice(0, -'README.md'.length)}index.html` : way.replace(/\.md$/, '.html')),
          minutes: minutesOf(read),
        };
        page.titleText = plain(inline(page.title));
        made.pages.push(page);
        this.pages.set(file, page);
      }
    }
    if (made.pages.length > 0) {
      this.shelves.push(made);
    }
  }

  /** The order of a shelf is the one of the tables and lists in its README files. */
  order(shelf) {
    const placed = new Set();
    for (const [from] of shelf.folders) {
      const contents = this.pages.get(`${from}/README.md`);
      const mine = shelf.pages.filter((page) => page.from === from);
      const own = mine.length && shelf.folders.length > 1 ? { name: contents?.titleText ?? from, number: null, pages: [] } : null;
      if (own) {
        shelf.sections.push(own);
      }
      if (contents) {
        placed.add(contents);
        own?.pages.push(contents);
        this.readContents(contents, shelf, placed, own);
      }
      for (const page of mine.filter((one) => !placed.has(one))) {
        this.placeLost(page, shelf, placed, own, contents);
      }
    }
    const first = this.pages.get(`${shelf.folders[0][0]}/README.md`);
    const inSections = shelf.sections.flatMap((section) => section.pages.map((page) => Object.assign(page, { section })));
    shelf.pages = first && !inSections.includes(first) ? [first, ...inSections] : inSections;
    shelf.first = shelf.pages[0];
  }

  readContents(contents, shelf, placed, own) {
    let section = own;
    const add = (address) => {
      if (address === undefined || isOutside(address) || address.startsWith('#')) {
        return;
      }
      const page = this.pages.get(posix.join(posix.dirname(contents.file), decodeURIComponent(address.split('#')[0])));
      if (page && page.shelf === shelf && page !== contents && !placed.has(page)) {
        placed.add(page);
        section.pages.push(page);
      }
    };
    const firstLink = (text) => linksOf(inline(text)).at(0);
    const begin = (text) => {
      const words = plain(inline(text)).split(' · ')[0];
      const part = /^Part (\d+)\.\s+(.*)$/.exec(words);
      section = { name: part ? part[2] : words, number: part ? Number(part[1]) : null, pages: [] };
      shelf.sections.push(section);
    };
    let heading = null;
    const visit = (block) => {
      if (block.type === 'heading') {
        heading = block;
      } else if (block.type === 'table' || block.type === 'list') {
        const texts = block.type === 'table' ? block.rows.map((row) => row.join(' ')) : block.items.map((item) => item.blocks.map((one) => one.text ?? '').join(' '));
        if (!own) {
          if (heading) {
            begin(heading.text);
            linksOf(inline(heading.text)).forEach(add);
          } else if (!section) {
            begin(contents.title);
          }
          heading = null;
        }
        texts.map(firstLink).forEach(add);
      }
    };
    contents.all.forEach(visit);
    shelf.sections = shelf.sections.filter((one) => one.pages.length > 0 || one === own);
  }

  /** A page that no table names stands beside the pages of its folder. */
  placeLost(page, shelf, placed, own, contents) {
    placed.add(page);
    const folder = posix.dirname(page.file);
    const isContents = page.file.endsWith('/README.md');
    const near = (one) => posix.dirname(one.file) === folder || (isContents && one.file.startsWith(`${folder}/`));
    let section = own ?? shelf.sections.find((one) => one.pages.some(near)) ?? shelf.sections.find((one) => one.pages.some((other) => folder.startsWith(posix.dirname(other.file))));
    if (!section) {
      section = { name: contents ? 'More' : page.titleText, number: null, pages: [] };
      shelf.sections.push(section);
    }
    const beside = section.pages.map(near);
    const at = isContents && beside.includes(true) ? beside.indexOf(true) : beside.includes(true) ? beside.lastIndexOf(true) + 1 : section.pages.length;
    section.pages.splice(at, 0, page);
    if (!isContents && contents && shelf.id !== 'reference') {
      this.complain(page.file, 1, `this page is in no table of ${contents.file}, so nobody finds it there`);
    }
  }

  readGlossaries() {
    this.terms = new Map();
    for (const page of [...this.pages.values()].filter((one) => one.glossary)) {
      for (const block of page.all.filter((one) => one.type === 'para')) {
        const text = plain(inline(block.text.replace(/\s*\((?:[^()]|\([^()]*\))*\]\((?:[^()]|\([^()]*\))*\)\s*$/, '')));
        // "**trit**: a digit. **tryte**: nine of them." The meaning of the first word ends where the next one begins.
        const [, next] = /^\*\*[\s\S]*?:\s[\s\S]*?\s\*\*([^*]+)\*\*:\s/.exec(block.text) ?? [];
        const meaning = text.slice(text.indexOf(':') + 1, next ? text.indexOf(` ${next}: `, text.indexOf(':')) : undefined).trim();
        wordsExplained(block.text).forEach((word, i) => {
          if (!this.terms.has(word)) {
            this.terms.set(word, { page, id: block.ids[i], meaning });
          }
        });
      }
    }
    const marked = [...this.terms.keys()].filter((word) => !EVERYDAY.has(word.toLowerCase())).sort((a, b) => b.length - a.length || (a < b ? -1 : 1));
    const pattern = marked.map((word) => word.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&').replace(/\s+/g, '\\s+')).join('|');
    this.termPattern = marked.length ? new RegExp(`(?<![\\p{L}\\p{N}_.\\\\/-])(${pattern})(e?s)?(?![\\p{L}\\p{N}_]|[-./\\\\][\\p{L}\\p{N}])`, 'giu') : null;
    this.marked = marked;
  }

  /** The next word of the glossary in this text that the page has not explained yet. */
  nextTerm(page, text, known) {
    for (const match of this.termPattern ? text.matchAll(this.termPattern) : []) {
      const word = match[1].replace(/\s+/g, ' ');
      const term = this.marked.find((one) => one === word) ?? this.marked.find((one) => one === one.toLowerCase() && one === word.toLowerCase());
      if (term && !known.has(term)) {
        return { before: text.slice(0, match.index), word: match[0], term, href: wayTo(page.url, this.terms.get(term).page.url, this.terms.get(term).id) };
      }
    }
    return null;
  }

  /** Programs of the book that are files, so that a printed program knows its name. */
  readPrograms() {
    this.programs = new Map();
    for (const name of [...this.sources.all('docs/book'), ...this.sources.all('docs/courses')].filter((one) => PROGRAM.test(basename(one)))) {
      this.programs.set(squeezed(this.sources.text(name)), basename(name));
    }
  }

  /** What a link in a text becomes. */
  link(page, address) {
    const target = findTarget(this.sources, page.file, address);
    const isFolder = target.kind === 'folder';
    const other = this.pages.get(isFolder ? `${target.name}/README.md` : target.name);
    if (other) {
      const term = other.glossary && target.place ? [...this.terms.entries()].find(([, one]) => one.id === target.place && one.page === other)?.[0] : undefined;
      const href = other === page && !target.place ? placeHere(ownId('text')) : wayTo(page.url, other.url, target.place);
      return { href, term, ref: other === page ? undefined : refOf(other) };
    }
    if (PICTURE.test(target.name) && target.name.startsWith('docs/')) {
      return { href: wayTo(page.url, this.addMedia(target.name)) };
    }
    const inBook = SHELVES.find((shelf) => shelf.id !== 'reference' && shelf.folders.some(([from]) => target.name.startsWith(`${from}/`)));
    if (!isFolder && inBook && languageOf(target.name) !== undefined && !target.name.endsWith('.md')) {
      return { href: wayTo(page.url, this.addProgram(target.name, page, inBook).url) };
    }
    return { source: isFolder ? `${target.name}/` : target.name };
  }

  addProgram(file, page, shelf) {
    if (!this.codeFiles.has(file)) {
      const [from, to] = shelf.folders.find(([folder]) => file.startsWith(`${folder}/`));
      const name = basename(file);
      this.codeFiles.set(file, {
        url: `${to}${file.slice(from.length + 1)}.html`, titleText: name, titleHtml: name, number: null, shelf: page.shelf, section: page.section, head: {}, parent: page,
        body: codeHtml({ lang: languageOf(name), info: '', text: this.sources.text(file).trimEnd() }, { fileOf: () => (PROGRAM.test(name) ? name : null) }),
      });
    }
    return this.codeFiles.get(file);
  }

  image(page, address) {
    checkAddress(address, { image: true });
    const { name, kind } = findTarget(this.sources, page.file, address);
    if (kind !== 'file' || !PICTURE.test(name)) {
      throw new Refusal(`${name} is no picture that the book can show`);
    }
    if (!name.startsWith('docs/') && !(this.teacher && isForTeachers(name))) {
      throw new Refusal(`${name} does not lie in docs/, so it is not put into the book`);
    }
    const url = this.addMedia(name);
    const { width, height } = this.media.get(url);
    return { src: wayTo(page.url, url), width, height };
  }

  /** @returns {string} the name of the picture in the book */
  addMedia(name) {
    const url = `media/${name.replace(/^docs\//, '')}`;
    if (!this.media.has(url)) {
      this.media.set(url, picture(name, this.sources.read(name)));
    }
    return url;
  }

  render(page, files, index) {
    inFile(page.file, () => {
      this.renderAs(page, files, {});
      if (page.kind === 'worksheet' && page.blocks.some((one) => one.type === 'exercises' && one.items.some((item) => item.answer))) {
        const url = page.url.replace(/\.html$/, '-answers.html');
        page.answers = { ...page, url, showAnswers: true, sheet: page };
        this.renderAs(page.answers, files, { showAnswers: true });
        this.renderAs(page, files, {});
      }
      addToIndex(page, index);
    });
  }

  renderAs(page, files, more) {
    const renderer = new Renderer(
      { glossary: page.glossary, kind: page.kind, ...more },
      {
        link: (address) => this.link(page, address),
        image: (address) => this.image(page, address),
        nextTerm: (text, known) => this.nextTerm(page, text, known),
        idOfTerm: (term) => this.terms.get(term).id,
        fileOf: (text) => this.programs.get(squeezed(text)) ?? null,
      },
      (line, what) => (more.showAnswers ? undefined : this.complain(page.file, line, what)),
    );
    const titleHtml = renderer.at(page.all[0]?.line, () => renderer.words(page.title));
    const headHtml = renderer.at(page.all[1]?.line, () => ({
      level: page.head.level === undefined || /^[^.]*\.?$/.test(page.head.level) && page.head.level.length < 22 ? null : renderer.words(page.head.level),
      ...Object.fromEntries(['need', 'have', 'time', 'points', 'for'].filter((key) => page.head[key]).map((key) => [key, renderer.words(page.head[key])])),
      learn: page.head.learn?.map((one) => renderer.words(one)),
    }));
    const slides = page.slides?.map((slide) => renderer.at(slide.line, () => ({
      id: slide.id, title: slide.title === null ? null : renderer.words(slide.title), body: renderer.blocks(slide.blocks), notes: slide.notes.length > 0 && renderer.blocks(slide.notes),
    })));
    const body = slides ? null : renderer.blocks(page.blocks);
    const meanings = [...renderer.meanings].map((term) => ({ term, ...this.terms.get(term) }));
    files.set(page.url, frame({ ...page, ...more, titleHtml, headHtml, body, slides, headings: renderer.headings, meanings, site: this }));
  }
}

const squeezed = (text) => text.replace(/^\uFEFF/, '').replace(/\s+/g, ' ').trim();
const linksOf = (nodes) => nodes.flatMap((node) => (node.type === 'link' ? [node.href] : node.children ? linksOf(node.children) : []));

/** How a printed page names another one. */
export function refOf(page) {
  const part = page.section?.number ? `Part ${page.section.number}` : page.shelf.id === 'book' ? null : page.shelf.name;
  const chapter = page.number ? `chapter ${page.number}` : page.titleText.replace(/^Part \d+\.\s*/, '');
  return [part, chapter].filter(Boolean).join(', ');
}

/** Words of the text; tables are read more quickly, code and answers are not counted. */
function countWords(blocks) {
  const count = (text) => plain(inline(text)).split(/\s+/).filter(Boolean).length;
  return blocks.reduce((sum, block) => {
    switch (block.type) {
      case 'para':
      case 'heading':
        return sum + count(block.text);
      case 'list':
      case 'exercises':
        return sum + block.items.reduce((all, item) => all + countWords(item.blocks), 0);
      case 'table':
        return sum + block.rows.flat().reduce((all, cell) => all + count(cell), 0) / 2;
      case 'box':
      case 'quote':
        return sum + countWords(block.blocks);
      default:
        return sum;
    }
  }, 0);
}

const READ_IN_A_MINUTE = [110, 160, 190, 190, 190];

function minutesOf(page) {
  if (page.head.kind || page.glossary) {
    return null;
  }
  return Math.max(1, Math.round(countWords(page.blocks) / READ_IN_A_MINUTE[page.head.levels?.[0] ?? 2]));
}

function addToIndex(page, index) {
  const at = index.pages.length;
  index.pages.push([page.url, page.titleText, page.section?.number ? `Part ${page.section.number}` : page.shelf.name, page.shelf.id]);
  let place = ['', page.titleText, []];
  const flush = () => index.places.push([at, place[0], place[1], place[2].join(' ').replace(/\s+/g, ' ').trim()]);
  const text = (value) => place[2].push(plain(inline(value)));
  const visit = (blocks) => {
    for (const block of blocks) {
      if (block.type === 'heading') {
        flush();
        place = [block.id, plain(inline(block.text)), []];
      } else if (block.ids) {
        flush();
        place = [block.ids[0], plain(inline(wordsExplained(block.text)[0])), []];
        text(block.text.slice(block.text.indexOf(':') + 1));
      } else if (block.type === 'para') {
        text(block.text);
      } else if (block.type === 'table') {
        [block.head, ...block.rows].forEach((row) => row.forEach(text));
      } else if (block.type === 'figure') {
        block.images.forEach((image) => place[2].push(image.alt));
        text(block.caption ?? '');
      } else if (block.type === 'code' && block.lang !== 'mermaid') {
        place[2].push(block.text.length < 2000 ? block.text : '');
      } else if (block.items) {
        // Answers are not in the search: whoever looks for a word should not find the solution by accident.
        block.items.forEach((item) => visit(item.blocks));
      } else if (block.blocks && block.type !== 'answers') {
        visit(block.blocks);
      }
    }
  };
  [page.head.need, page.head.have, ...(page.head.learn ?? [])].filter(Boolean).forEach(text);
  if (page.slides) {
    page.slides.forEach((slide) => {
      if (slide.title) {
        text(slide.title);
      }
      visit(slide.blocks);
    });
  } else {
    visit(page.blocks);
  }
  flush();
}

/** A drawing is written anew; another picture has to be what its name says. */
function picture(name, content) {
  if (/\.svg$/i.test(name)) {
    const { file, width, height } = drawing(name, content);
    return { content: String(file), width, height };
  }
  const begin = content.subarray(0, 8).toString('latin1');
  if (/\.png$/i.test(name) && begin === '\x89PNG\r\n\x1a\n' && content.length > 24) {
    return { content, width: content.readUInt32BE(16), height: content.readUInt32BE(20) };
  }
  if ((/\.gif$/i.test(name) && begin.startsWith('GIF8')) || (/\.jpe?g$/i.test(name) && begin.startsWith('\xff\xd8\xff'))) {
    return { content };
  }
  throw new Refusal(`${name} is not the kind of picture that its name says`);
}

function addTheme(root, files) {
  themeFiles().forEach(([name, content]) => files.set(`theme/${name}`, content));
  let found = true;
  for (const [family, name] of FONTS) {
    const content = fontFile(root, family, `${name}.woff2`);
    if (content) {
      files.set(`fonts/${name}.woff2`, content);
    } else {
      found = false;
    }
  }
  return found;
}
