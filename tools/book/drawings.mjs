// Reads a drawing strictly and writes it anew from the parts that html.mjs knows. What is not understood is refused, so
// nothing can hide in a comment, an entity or a broken letter. Pages show drawings as pictures, where no script runs anyway.
import { drawn, isDrawn, together } from './html.mjs';
import { Refusal } from './refusal.mjs';

const ENTITIES = new Map([['amp', '&'], ['lt', '<'], ['gt', '>'], ['quot', '"'], ['apos', "'"]]);
const HOLDS_WORDS = new Set(['text', 'tspan', 'title', 'desc']);
const XML = /^<\?xml version="1\.0"(?: encoding="(?:UTF|utf)-8")?(?: standalone="(?:yes|no)")?\?>\s*/;
const TAG = /<(\/?)([A-Za-z]+)((?:\s+[A-Za-z][A-Za-z0-9-]*=(?:"[^"<>]*"|'[^'<>]*'))*)\s*(\/?)>/y;

/** @param {string} name for the message @param {Uint8Array} bytes */
export function drawing(name, bytes) {
  const no = (what) => {
    throw new Refusal(`${name}: ${what} is not allowed in a drawing`);
  };
  let text;
  try {
    text = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes);
  } catch {
    no('anything but UTF-8');
  }
  const odd = /[^\t\n\r\P{Cc}]|[\ufffd\ufeff\\]|\p{Cf}|\p{Co}|\p{Cn}/u.exec(text);
  if (odd) {
    no(`the sign ${JSON.stringify(odd[0]).replace(/[^\x20-\x7e]/gu, (c) => `U+${c.codePointAt(0).toString(16)}`)}`);
  }
  text = text.replace(XML, '').trim();

  const said = (raw) => {
    if (/[<>]|&(?!(?:amp|lt|gt|quot|apos);)/.test(raw)) {
      no(JSON.stringify(raw.slice(0, 40)));
    }
    return raw.replace(/&(\w+);/g, (_, entity) => ENTITIES.get(entity));
  };
  let at = 0;
  let root = null;
  /** The inside of an element up to its end */
  const inside = (parent) => {
    const content = [];
    for (;;) {
      const next = text.indexOf('<', at);
      if (next < 0) {
        no(`"${parent}" without an end`);
      }
      const words = said(text.slice(at, next));
      if (words.trim() !== '' && !HOLDS_WORDS.has(parent)) {
        no(`a text outside of "text" (${JSON.stringify(words.trim().slice(0, 40))})`);
      }
      content.push(words);
      at = next;
      const made = element(parent);
      if (made === null) {
        return content;
      }
      content.push(made);
    }
  };
  /** Null at the end of the parent */
  const element = (parent) => {
    TAG.lastIndex = at;
    const match = TAG.exec(text) ?? no(JSON.stringify(text.slice(at, at + 40)));
    const [whole, close, part, rest, alone] = match;
    at += whole.length;
    if (close) {
      return part === parent && rest === '' && !alone ? null : no(`the end of "${part}" here`);
    }
    if (!isDrawn(part) || (part === 'svg') !== (parent === null)) {
      no(`the element "${part}" here`);
    }
    const attributes = {};
    for (const [, attribute, a, b] of rest.matchAll(/([A-Za-z][A-Za-z0-9-]*)=(?:"([^"]*)"|'([^']*)')/g)) {
      if (Object.hasOwn(attributes, attribute)) {
        no(`${attribute} twice`);
      }
      attributes[attribute] = said(a ?? b);
    }
    if (parent === null) {
      root = attributes;
    }
    const content = alone ? [] : inside(part);
    try {
      return drawn(part, attributes, content);
    } catch (error) {
      throw error instanceof Refusal ? new Refusal(`${name}: ${error.message}`) : error;
    }
  };
  const file = text.startsWith('<') ? element(null) : no('something else than a drawing');
  if (file === null || at !== text.length) {
    no('anything beside the element "svg"');
  }
  if (root.xmlns === undefined || root.viewBox === undefined) {
    throw new Refusal(`${name}: the element "svg" needs xmlns and viewBox`);
  }
  const [, , width, height] = root.viewBox.split(' ').map(Number);
  return { file: together(file), width, height };
}
