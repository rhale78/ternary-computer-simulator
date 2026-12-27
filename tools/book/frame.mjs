// What stands around the text of a page: the head line, the contents, where the reader is, and the way on.
import { outside, ownId, placeHere, wayTo, wayUp } from './addresses.mjs';
import { KINDS } from './forms.mjs';
import { document, tag } from './html.mjs';
import { levelMark, meaningId } from './render.mjs';

const DIGITS = new Map([[-1, ['T', 'minus']], [0, ['0', 'zero']], [1, ['1', 'plus']]]);

/** The number of a chapter, written as the machine of this book writes it. */
export function tritsOf(value) {
  const trits = [];
  for (let rest = value; rest !== 0; ) {
    const trit = ((((rest + 1) % 3) + 3) % 3) - 1;
    trits.unshift(trit);
    rest = (rest - trit) / 3;
  }
  return trits.length ? trits : [0];
}

function tiles(value) {
  const trits = tritsOf(value).map((trit) => DIGITS.get(trit));
  return tag('span', { class: 'trits', title: `${value} in balanced ternary: ${trits.map(([digit]) => digit).join('')}`, 'aria-hidden': 'true' }, trits.map(([digit, name]) => tag('i', { class: name }, digit)));
}

const button = (name, words) => tag('button', { type: 'button', id: ownId(name), class: 'needs-js' }, words);
const link = (href, words, more = {}) => tag('a', { href, ...more }, words);

/**
 * The names of the elements that the pages need for themselves are made by `ownId`. No heading of a text gets such a name.
 * @returns {string} the whole page
 */
export function frame(page) {
  const way = (other) => wayTo(page.url, other.url);
  const theme = (name) => wayTo(page.url, `theme/${name}`);
  const title = page.showAnswers ? `${page.titleText}: answers` : page.titleText;
  const { site } = page;
  const book = site.shelves.find((one) => one.id === 'book') ?? site.shelves[0];
  const name = book.first.titleText;
  const isFront = page.url === 'index.html';
  const depth = page.url.split('/').length - 1;
  return document(tag('html', { lang: 'en', 'data-root': depth ? '../'.repeat(depth) : './' }, '\n', tag('head', {},
    tag('meta', { charset: 'utf-8' }),
    tag('meta', { name: 'viewport', content: 'width=device-width, initial-scale=1' }),
    tag('meta', { name: 'color-scheme', content: 'light dark' }),
    tag('title', {}, isFront ? title : `${title} · ${name}`),
    tag('script', { src: theme('early.js') }),
    tag('link', { rel: 'stylesheet', href: theme('book.css') }),
    tag('script', { src: theme('book.js'), defer: true }),
    page.slides && tag('script', { src: theme('slides.js'), defer: true })), '\n',
  tag('body', { class: `${page.kind ?? 'chapter'}${isFront ? ' front' : ''}` },
    link(placeHere(ownId('text')), 'Skip to the text', { class: 'skip' }), '\n',
    tag('header', { class: 'top' },
      link(wayTo(page.url, 'index.html'), name, { class: 'brand' }),
      tag('nav', { 'aria-label': 'Shelves' }, site.shelves.length > 1 && site.shelves.map((shelf) => link(way(shelf.first), shelf.name, { 'aria-current': shelf === page.shelf && 'true' }))),
      tag('div', { class: 'tools' }, link(placeHere(ownId('contents')), 'Contents', { class: 'to-contents' }), button('search', 'Search'), button('settings', 'Reading'), link(wayUp(page.url), 'The machine', { id: ownId('machine'), hidden: true }))), '\n',
    page.shelf.secret && [tag('p', { class: 'for-teachers' }, 'Only for teachers. This page has answers; do not pass it on or put it on a public website.'), '\n'],
    tag('div', { class: 'frame' }, '\n',
      tag('main', { id: ownId('text'), tabindex: -1 }, '\n', page.slides ? deck(page) : article(page, way, isFront), '\n'), '\n',
      contents(page, way), '\n', places(page)), '\n',
    page.meanings.length > 0 && [tag('div', { class: 'meanings', hidden: true }, page.meanings.map((one) => tag('p', { id: meaningId(one.id) }, tag('b', {}, one.term), `: ${one.meaning}`))), '\n'],
    tag('footer', { class: 'foot' }, tag('p', {}, 'The texts are under ', link(outside('https://creativecommons.org/licenses/by-sa/4.0/'), 'CC BY-SA 4.0', { class: 'out', rel: 'noopener noreferrer' }),
      '. This book asks no other computer for anything, and it remembers only what you choose under Reading.'))), '\n'));
}

function where(page, way) {
  const steps = [];
  if (page.shelf.first.url !== page.url) {
    steps.push(link(way(page.shelf.first), page.shelf.name));
  }
  const { section } = page;
  if (section) {
    const words = section.number ? `Part ${section.number}: ${section.name}` : section.name;
    const [first] = section.pages;
    steps.push(first && first.url !== page.url ? link(way(first), words) : words);
  }
  for (const other of [page.parent, page.sheet]) {
    if (other) {
      steps.push(link(way(other), other.titleText));
    }
  }
  return steps.length > 0 && [tag('nav', { class: 'where', 'aria-label': 'Where you are' }, tag('ol', {}, steps.map((step) => tag('li', {}, step)))), '\n'];
}

function facts(page) {
  const { head, headHtml = {} } = page;
  const all = [
    head.levels && levelMark(head.levels),
    page.minutes && tag('span', {}, `${page.minutes} ${page.minutes === 1 ? 'minute' : 'minutes'} to read`),
    headHtml.time && tag('span', {}, page.slides ? '' : 'Time: ', headHtml.time),
    headHtml.points && tag('span', {}, headHtml.points, ' points'),
  ].filter(Boolean);
  return all.length > 0 && tag('p', { class: 'facts' }, all);
}

function article(page, way, isFront) {
  const { headHtml = {}, kind } = page;
  const card = (name, value) => value && tag('div', {}, tag('dt', {}, name), tag('dd', {}, value));
  const cards = [
    card('Level', headHtml.level), card('For', headHtml.for), card('You need', headHtml.need), card('You will have', headHtml.have),
    card('You will learn', headHtml.learn && tag('ul', { class: 'goals' }, headHtml.learn.map((one) => tag('li', {}, one)))),
  ].filter(Boolean);
  const kicker = page.number
    ? tag('p', { class: 'number' }, /^\d+$/.test(page.number) && tiles(Number(page.number)), tag('span', {}, `Chapter ${page.number}`))
    : kind && kind !== 'diploma' && tag('p', { class: 'number' }, tag('span', {}, KINDS[kind]));
  const paper = ['worksheet', 'exam', 'quiz', 'rubric'].includes(kind) && !page.showAnswers
    && tag('p', { class: 'who' }, tag('span', {}, 'Name'), tag('span', {}, 'Date'), kind === 'exam' && tag('span', {}, 'Points'));
  const print = ['worksheet', 'exam', 'rubric', 'plan', 'diploma'].includes(kind) && tag('p', { class: 'paper-tools' }, tag('button', { type: 'button', class: 'print needs-js' }, 'Print'),
    page.answers && [' ', link(way(page.answers), 'The same with answers')], page.sheet && [' ', link(way(page.sheet), 'The sheet without answers')]);
  const steps = [['prev', 'Before', page.before], ['next', 'Next', page.next]].filter(([, , other]) => other)
    .map(([rel, words, other]) => tag('a', { rel, href: way(other) }, tag('small', {}, words), other.number ? `${other.number}. ${other.titleText}` : other.titleText));
  return tag('article', {}, '\n', where(page, way),
    tag('header', { class: 'title' }, isFront && scale(), kicker, tag('h1', { id: page.id }, page.titleHtml, page.showAnswers && ': answers'), '\n',
      facts(page), print, cards.length > 0 && tag('dl', { class: 'cards' }, cards)), '\n',
    paper, page.body, '\n', steps.length > 0 && tag('nav', { class: 'steps', 'aria-label': 'Before and next' }, steps), '\n');
}

function deck(page) {
  const all = page.slides.length;
  const slide = (one, i) => tag('section', { class: 'slide', id: ownId(`slide-${i + 1}`), 'aria-label': `Slide ${i + 1} of ${all}` },
    tag('div', { class: 'board' }, i === 0 ? [tag('h1', { id: page.id }, page.titleHtml), facts(page)] : tag('h2', { id: one.id }, one.title), one.body),
    one.notes && tag('aside', { class: 'notes', 'aria-label': 'Notes for the teacher' }, tag('p', { class: 'box-name' }, 'Notes for the teacher'), one.notes));
  return tag('article', { class: 'deck' }, '\n',
    tag('div', { class: 'deck-tools needs-js' }, tag('button', { type: 'button', id: ownId('show') }, 'Show the slides'), tag('button', { type: 'button', id: ownId('notes'), 'aria-pressed': 'true' }, 'Notes'),
      tag('button', { type: 'button', class: 'print' }, 'Print'), tag('span', {}, 'Arrow keys turn the slides, N shows the notes, Escape ends.')), '\n',
    page.slides.map((one, i) => [slide(one, i), '\n']),
    tag('p', { id: ownId('slide-place'), class: 'unseen', role: 'status' }), '\n');
}

/** The parts of this shelf; the one the reader is in shows its chapters. */
function contents(page, way) {
  const numbered = (number, words) => [number && tag('span', { class: 'n' }, number), words];
  const entry = (one, i, list) => tag('li', {}, link(way(one), one.number ? numbered(one.number, one.titleText) : list?.length > 1 && isAbout(one) ? 'About this part' : one.titleText.replace(/^Part \d+\.\s*/, ''), { 'aria-current': one.url === page.url && 'page' }));
  const { shelf } = page;
  // The first page of a part has the name of the part, which stands right above it.
  const isAbout = (one) => one.section?.pages[0] === one && one.titleText.replace(/^Part \d+\.\s*/, '') === one.section.name;
  const parts = shelf.sections.map((section) => {
    const name = numbered(section.number && `Part ${section.number}`, section.name);
    const open = section === page.section || shelf.sections.length === 1 || (shelf.first.url === page.url && shelf.pages.length < 40);
    return open ? tag('li', { class: 'open' }, tag('p', {}, name), tag('ul', {}, section.pages.map(entry))) : tag('li', {}, link(way(section.pages[0]), name));
  });
  const first = !shelf.sections.some((section) => section.pages.includes(shelf.first)) && entry(shelf.first);
  return tag('nav', { id: ownId('contents'), class: 'contents', 'aria-label': 'Contents', tabindex: -1 }, tag('h2', {}, shelf.name), tag('ul', {}, first, parts));
}

function places(page) {
  const list = page.headings.filter((one) => one.level === 2);
  return list.length > 1 && tag('nav', { class: 'places', 'aria-label': 'On this page' }, tag('h2', {}, 'On this page'), tag('ul', {}, list.map((one) => tag('li', {}, link(placeHere(one.id), one.text)))));
}

/** The first page: 2 = 3 - 1, weighed. */
function scale() {
  const line = (d) => tag('path', { class: 'line', d });
  return tag('svg', { class: 'scale', viewBox: '0 0 420 210', role: 'img', 'aria-label': 'A balance scale at rest: an apple of 2 grams and the weight 1 on the left, the weight 3 on the right.' },
    line('M210 40V178M150 186h120M60 58h300M60 58l-42 74h84zM360 58l-42 74h84z'),
    tag('path', { class: 'pan', d: 'M10 132h100a50 30 0 0 1-100 0zM310 132h100a50 30 0 0 1-100 0z' }), tag('circle', { class: 'pan', cx: 210, cy: 42, r: 7 }),
    tag('path', { class: 'apple', d: 'M46 98c-10-8-24 0-22 14 2 12 12 22 20 19 2-1 4-1 6 0 8 3 18-7 20-19 2-14-12-22-24-14z' }), line('M47 98c0-6 3-10 8-12'),
    tag('rect', { class: 'minus', x: 76, y: 108, width: 24, height: 24, rx: 3 }), tag('text', { x: 88, y: 126 }, '1'),
    tag('rect', { class: 'plus', x: 340, y: 92, width: 40, height: 40, rx: 3 }), tag('text', { class: 'big', x: 360, y: 121 }, '3'));
}
