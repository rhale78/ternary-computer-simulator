// The one place where addresses are made. An address in a page is an `Address`, and only the functions here can make one;
// html.mjs takes nothing else. Ids are made here too, because an address may end in one.
import { posix } from 'node:path';
import { Refusal } from './refusal.mjs';

const KEY = Symbol('address');

export class Address {
  #text;
  #kind;
  constructor(key, kind, text) {
    if (key !== KEY) {
      throw new Error('An address is made by a function of addresses.mjs');
    }
    this.#kind = kind;
    this.#text = text;
  }

  toString() {
    return this.#text;
  }

  /** 'way' to a file of the book, 'place' in this page, 'outside', or 'up' to what lies above the book; undefined for anything else */
  static kindOf(value) {
    return typeof value === 'object' && value !== null && #kind in value ? value.#kind : undefined;
  }
}

/** A letter of a name of a file or folder: nothing that a browser, Windows or a shell reads in a way of its own. */
export const isPlainName = (name) => typeof name === 'string' && /^[A-Za-z0-9_-][A-Za-z0-9_.-]*$/.test(name) && !name.endsWith('.');
export const isId = (text) => typeof text === 'string' && /^[a-z0-9-]+$/.test(text);

/** Browsers take blanks and control characters out before they read an address, and see "\" as "/". No address here needs any. */
const HIDDEN = /[\s\\\p{Cc}\p{Cf}\p{Z}]/u;

export const shown = (address) => JSON.stringify(address).replace(/[^\x20-\x7e]/g, (c) => `\\u${c.charCodeAt(0).toString(16).padStart(4, '0')}`);

/** Gives an address of a text back when its form is allowed: http, https, mailto, or a way inside of the repository. */
export function checkAddress(address, { image = false } = {}) {
  if (typeof address !== 'string' || address === '' || HIDDEN.test(address)) {
    throw new Refusal(`the address ${shown(address)} is empty or has a blank, a "\\" or a sign in it that nobody sees`);
  }
  const scheme = /^([^/?#]*?):/.exec(address)?.[1];
  if (scheme !== undefined) {
    if (image || !/^(https?|mailto)$/i.test(scheme) || (/^http/i.test(scheme) && !/^https?:\/\/[^/]/i.test(address))) {
      throw new Refusal(`${image ? 'a picture' : 'a link'} may not lead to ${shown(address)}`);
    }
  } else if (address.startsWith('/') || (image && /^[?#]/.test(address))) {
    throw new Refusal(`${shown(address)} does not begin beside the text; write the way from there, for example ../3-programming/binary.md`);
  }
  return address;
}

export const isOutside = (address) => /^[^/?#]*:/.test(address);

/** Another site, or a letter to somebody. */
export function outside(address) {
  checkAddress(address);
  if (!isOutside(address) || !URL.canParse(address)) {
    throw new Refusal(`${shown(address)} is no address of a site`);
  }
  const { href, protocol } = new URL(address);
  if (!(/^https?:$/.test(protocol) && /^https?:\/\/[a-z0-9[]/.test(href)) && !(protocol === 'mailto:' && /^mailto:[a-z0-9]/i.test(href))) {
    throw new Refusal(`a link may not lead to ${shown(address)}`);
  }
  return new Address(KEY, 'outside', href);
}

function partsOf(name) {
  const parts = typeof name === 'string' ? name.split('/') : [''];
  if (!parts.every(isPlainName)) {
    throw new Refusal(`${shown(name)} is no name for a file of the book; names have only a to z, A to Z, digits, "-", "_" and "."`);
  }
  return parts;
}

const ending = (place) => {
  if (!isId(place)) {
    throw new Refusal(`${shown(place)} is no name for a place in a page`);
  }
  return `#${place}`;
};

/** From one file of the book to another one. Both are named from the folder of the book. */
export function wayTo(from, to, place) {
  const [a, b] = [partsOf(from), partsOf(to)];
  if (from === to && place !== undefined) {
    return placeHere(place);
  }
  const way = posix.relative(a.slice(0, -1).join('/') || '.', b.join('/')).split('/').map((part) => (part === '..' ? part : encodeURIComponent(part))).join('/');
  return new Address(KEY, 'way', (way.startsWith('../') ? way : `./${way}`) + (place === undefined ? '' : ending(place)));
}

export const placeHere = (place) => new Address(KEY, 'place', ending(place));

/** To what lies above the book: the page of the machine, when the machine serves the book. */
export const wayUp = (from) => new Address(KEY, 'up', '../'.repeat(partsOf(from).length));

/** Ids that the pages need for themselves begin like this, and none that comes from a text does. */
const OWN = 'tern-frame-';
export const ownId = (name) => `${OWN}${ending(name).slice(1)}`;

/** Only a to z, digits and "-". Other letters become their number, so that two different names stay different. */
export function idFrom(name) {
  const id = [...name].map((c) => (/[a-z0-9-]/.test(c) ? c : `-u${c.codePointAt(0).toString(16)}-`)).join('');
  if (id === '') {
    throw new Refusal('a place needs a name');
  }
  return id.startsWith(OWN) ? `text-${id}` : id;
}

/** GitHub calls a place like its heading. The texts use these names in their links. */
export const slug = (words) => words.toLowerCase().replace(/[^\p{L}\p{N}\s_-]/gu, '').trim().replace(/\s/g, '-');

/** The places of a page, in their order. Who goes through the same page gets the same ids. */
export class Places {
  #ids = new Map();
  #used = new Set();

  /** @returns {string} the id for the next heading or word with this text */
  add(text) {
    const name = slug(text) || 'place';
    let unique = name;
    for (let i = 1; this.#ids.has(unique); i++) {
      unique = `${name}-${i}`;
    }
    const id = idFrom(unique);
    let free = id;
    for (let i = 2; this.#used.has(free); i++) {
      free = `${id}-${i}`;
    }
    this.#ids.set(unique, free);
    this.#used.add(free);
    return free;
  }

  /** @returns {string | undefined} the id of the place that a link calls so */
  get(name) {
    return this.#ids.get(name);
  }
}
