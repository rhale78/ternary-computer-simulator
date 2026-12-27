// The one place that writes elements. `tag` escapes every text and every value, knows what the pages need, and refuses the
// rest. What it makes is `Html`, and nobody else can make that; everything else is a text and gets escaped.
import { Address, isId } from './addresses.mjs';
import { Refusal } from './refusal.mjs';

const KEY = Symbol('html');

export class Html {
  #text;
  constructor(text, key) {
    if (key !== KEY) {
      throw new Error('HTML is made by the functions of html.mjs');
    }
    this.#text = text;
  }

  toString() {
    return this.#text;
  }

  static is(value) {
    return typeof value === 'object' && value !== null && #text in value;
  }

  /** Not `toString`, which an object can have for itself. */
  static textOf(value) {
    return value.#text;
  }
}

const escape = (text) => String(text).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');

const inside = (content) => content.flat(Infinity).map((one) => {
  if (one === null || one === undefined || one === false) {
    return '';
  }
  return Html.is(one) ? Html.textOf(one) : escape(one);
}).join('');

/** Pieces beside each other, without an element around them */
export const together = (...content) => new Html(inside(content), KEY);

// ---- What a value may look like ----
const like = (pattern) => (value) => pattern.test(String(value));
const oneOf = (...values) => (value) => values.includes(value);
const words = (value) => typeof value === 'string';
const NUMBER = '-?(?:\\d+\\.?\\d*|\\.\\d+)';
const number = like(new RegExp(`^${NUMBER}$`));
const numbers = like(new RegExp(`^\\s*${NUMBER}(?:[\\s,]+${NUMBER})*\\s*$`));
const whole = like(/^\d{1,5}$/);
const colour = like(/^(#[0-9a-f]{3}|#[0-9a-f]{6}|none|currentColor)$/i);
const ids = like(/^[a-z0-9-]+( [a-z0-9-]+)*$/);
const marker = like(/^url\(#[a-z0-9-]+\)$/);
const on = (value) => value === true;
const goes = (kinds, pattern = /^/) => (value) => kinds.includes(Address.kindOf(value)) && pattern.test(value);

const ANYWHERE = {
  class: ids, id: isId, title: words, hidden: on, tabindex: oneOf(0, -1), role: oneOf('img', 'status', 'region'),
  'aria-label': words, 'aria-hidden': oneOf('true'), 'aria-current': oneOf('page', 'true'), 'aria-pressed': oneOf('true', 'false'), 'aria-describedby': isId, 'aria-labelledby': ids,
  'data-ref': words, 'data-copy': words,
};
const DRAWN = {
  class: ids, id: isId, role: oneOf('img'), 'aria-label': words, 'aria-hidden': oneOf('true'), 'aria-labelledby': ids,
  fill: colour, stroke: colour, 'stroke-width': number, 'stroke-linecap': oneOf('round', 'butt', 'square'), 'stroke-linejoin': oneOf('round', 'miter', 'bevel'), 'stroke-dasharray': numbers,
  'font-size': number, 'font-weight': like(/^(\d{3}|bold|normal)$/), 'font-family': like(/^[\w ,'-]+$/), 'text-anchor': oneOf('start', 'middle', 'end'), 'paint-order': oneOf('stroke'),
  transform: like(new RegExp(`^(?:(?:translate|rotate|scale)\\(${NUMBER}(?:[ ,]+${NUMBER})*\\)\\s*)+$`)),
};
const many = (names, value) => Object.fromEntries(names.split(' ').map((name) => [name, value]));

const HTML_PARTS = {
  ...many('article aside b blockquote body br code dd details div dl dt em figcaption figure footer h1 h2 h3 h4 h5 h6 head header hr i kbd label legend main nav p pre section small span strong sub summary sup table tbody thead title tr ul', {}),
  html: { lang: oneOf('en'), 'data-root': like(/^\.\/$|^(\.\.\/)+$/) },
  a: { href: goes(['way', 'place', 'outside', 'up']), rel: oneOf('prev', 'next', 'noopener noreferrer') },
  img: { src: goes(['way'], /\.(svg|png|gif|jpe?g)$/), alt: words, width: whole, height: whole, loading: oneOf('lazy') },
  script: { src: goes(['way'], /\/theme\/[a-z]+\.js$/), defer: on },
  link: { rel: oneOf('stylesheet'), href: goes(['way'], /\/theme\/[a-z]+\.css$/) },
  meta: { charset: oneOf('utf-8'), name: oneOf('viewport', 'color-scheme'), content: oneOf('width=device-width, initial-scale=1', 'light dark') },
  button: { type: oneOf('button') },
  input: { type: oneOf('radio'), name: isId, value: like(/^[a-z]$/) },
  fieldset: { 'data-right': like(/^[a-z]$/) },
  ol: { start: whole },
  li: { value: whole },
  td: {},
  th: { scope: oneOf('col', 'row') },
};
const corner = { x: number, y: number };
const DRAWN_PARTS = {
  svg: { xmlns: oneOf('http://www.w3.org/2000/svg'), viewBox: like(new RegExp(`^${NUMBER} ${NUMBER} (?:\\d+\\.?\\d*) (?:\\d+\\.?\\d*)$`)), width: number, height: number },
  g: {}, defs: {}, desc: {}, title: {},
  path: { d: like(/^[MLHVCSQTAZmlhvcsqtaz0-9\s,.-]*$/), 'marker-start': marker, 'marker-end': marker },
  rect: { ...corner, width: number, height: number, rx: number, ry: number },
  circle: { cx: number, cy: number, r: number },
  ellipse: { cx: number, cy: number, rx: number, ry: number },
  line: { x1: number, y1: number, x2: number, y2: number },
  polyline: { points: numbers },
  polygon: { points: numbers },
  text: corner,
  tspan: corner,
  marker: { viewBox: numbers, refX: number, refY: number, markerWidth: number, markerHeight: number, orient: oneOf('auto', 'auto-start-reverse') },
};
const table = (parts, common) => new Map(Object.entries(parts).map(([name, own]) => [name, new Map(Object.entries({ ...common, ...own }))]));
const DRAWN_TABLE = table(DRAWN_PARTS, DRAWN);
const TABLE = new Map([...DRAWN_TABLE, ...table(HTML_PARTS, ANYWHERE)]);
const EMPTY = new Set(['br', 'hr', 'img', 'input', 'link', 'meta']);

function write(known, name, attributes, content) {
  const mine = known.get(name);
  if (!mine) {
    throw new Refusal(`the element "${name}" has no place in the book`);
  }
  let made = name;
  for (const [attribute, value] of Object.entries(attributes)) {
    if (value === undefined || value === null || value === false) {
      continue;
    }
    if (!(['string', 'number', 'boolean'].includes(typeof value) || Address.kindOf(value)) || !mine.get(attribute)?.(value)) {
      throw new Refusal(`${attribute}="${String(value).slice(0, 60)}" is not possible in the element "${name}"`);
    }
    made += value === true ? ` ${attribute}` : ` ${attribute}="${escape(value)}"`;
  }
  const text = inside(content);
  if (text !== '' && (EMPTY.has(name) || name === 'script')) {
    throw new Refusal(`nothing may stand in the element "${name}"`);
  }
  return new Html(EMPTY.has(name) ? `<${made}>` : `<${made}>${text}</${name}>`, KEY);
}

/** tag('p', { class: 'x' }, 'a text', tag('br')): an attribute with null or false is left out */
export const tag = (name, attributes = {}, ...content) => write(TABLE, name, attributes, content);

/** The same with the parts of drawings only */
export const drawn = (name, attributes = {}, ...content) => write(DRAWN_TABLE, name, attributes, content);
export const isDrawn = (name) => DRAWN_TABLE.has(name);

/** A whole page */
export function document(html) {
  if (!Html.is(html) || !Html.textOf(html).startsWith('<html ')) {
    throw new Refusal('a page is an element "html"');
  }
  return `<!doctype html>\n${Html.textOf(html)}\n`;
}

/** A value for a script. Nothing in it can end the script or begin a tag, wherever the script stands. */
export const forScript = (value) => JSON.stringify(value).replace(/[<>&\u2028\u2029]/g, (c) => `\\u${c.charCodeAt(0).toString(16).padStart(4, '0')}`);
