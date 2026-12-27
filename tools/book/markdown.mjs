// Reads Markdown into a tree of blocks, and a line of text into a tree of marks. It knows what the books use; everything
// else is reported through `complain`, so that no page looks broken without anybody hearing of it. What could become a
// program in the page (tags, odd addresses) is refused: it stops the build. No packages.
import { checkAddress } from './addresses.mjs';
import { Refusal } from './refusal.mjs';

const FENCE = /^( {0,3})(`{3,}|~{3,})\s*([^`]*)$/;
const HEADING = /^ {0,3}(#{1,6})\s+(.*?)\s*#*\s*$/;
const RULE = /^ {0,3}(?:(?:-\s*){3,}|(?:\*\s*){3,}|(_\s*){3,})$/;
const POINT = /^( {0,3})([-*+]|\d{1,9}[.)])( +|$)(.*)$/;
const TABLE_LINE = /^ {0,3}\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/;
const TAG = /^ {0,3}<\/?([a-zA-Z][\w-]*)[^>]*>/;
/** Tags that may stand inside of a line. They have no attributes, so nothing can hide in them. */
const LINE_TAG = /^<(\/?)(sub|sup|kbd|br)\s*\/?>/i;

const indentOf = (line) => line.length - line.trimStart().length;
const blank = (line) => line.trim() === '';

/** Takes out comments, but not in code. A line that held nothing else goes completely, so it does not cut a table in two. */
function withoutComments(lines) {
  const kept = [];
  let fence = null;
  let open = false;
  for (const { text, line } of lines) {
    if (!open) {
      const mark = FENCE.exec(text.trimStart());
      if (mark && (fence === null ? true : mark[2].startsWith(fence) && mark[3].trim() === '')) {
        fence = fence === null ? mark[2] : null;
        kept.push({ text, line });
        continue;
      }
      if (fence !== null) {
        kept.push({ text, line });
        continue;
      }
    }
    let rest = text;
    let now = '';
    let changed = open;
    while (rest !== '') {
      if (open) {
        const end = rest.indexOf('-->');
        rest = end < 0 ? '' : rest.slice(end + 3);
        open = end < 0;
        continue;
      }
      const start = commentAt(rest);
      if (start < 0) {
        now += rest;
        break;
      }
      now += rest.slice(0, start);
      rest = rest.slice(start + 4);
      open = true;
      changed = true;
    }
    if (!changed || now.trim() !== '') {
      kept.push({ text: changed ? now.trimEnd() : now, line });
    }
  }
  return kept;
}

/** Where a comment begins that does not stand between backticks. */
function commentAt(text) {
  let at = 0;
  while (at < text.length) {
    if (text[at] === '`') {
      const run = /^`+/.exec(text.slice(at))[0];
      const end = text.indexOf(run, at + run.length);
      at = end < 0 ? at + run.length : end + run.length;
    } else if (text.startsWith('<!--', at)) {
      return at;
    } else {
      at++;
    }
  }
  return -1;
}

/** The blocks of a text. `complain(line, what)` hears of everything that is not known. */
export function parse(source, complain = () => {}) {
  const lines = source.replace(/^\uFEFF/, '').split(/\r?\n/).map((text, i) => ({ text: text.replace(/\t/g, '    '), line: i + 1 }));
  return blocksOf(withoutComments(lines), complain);
}

function blocksOf(lines, complain) {
  const blocks = [];
  let at = 0;
  while (at < lines.length) {
    const { text, line } = lines[at];
    if (blank(text)) {
      at++;
      continue;
    }
    if (indentOf(text) >= 4) {
      const taken = [];
      while (at < lines.length && (blank(lines[at].text) || indentOf(lines[at].text) >= 4)) {
        taken.push(lines[at++].text.slice(4));
      }
      blocks.push({ type: 'code', lang: '', info: '', text: taken.join('\n').trimEnd(), line });
      continue;
    }
    const fence = FENCE.exec(text);
    if (fence) {
      const [, before, mark, after] = fence;
      const taken = [];
      let closed = false;
      for (at++; at < lines.length && !closed; at++) {
        const end = FENCE.exec(lines[at].text);
        closed = end !== null && end[2].startsWith(mark) && end[3].trim() === '';
        if (!closed) {
          taken.push(lines[at].text.slice(Math.min(before.length, indentOf(lines[at].text))));
        }
      }
      if (!closed) {
        complain(line, 'this code is never closed with ```');
      }
      const [lang = '', ...info] = after.trim().split(/\s+/);
      blocks.push({ type: 'code', lang, info: info.join(' '), text: taken.join('\n'), line });
      continue;
    }
    const heading = HEADING.exec(text);
    if (heading) {
      blocks.push({ type: 'heading', level: heading[1].length, text: heading[2], line });
      at++;
      continue;
    }
    const rule = RULE.exec(text);
    if (rule) {
      blocks.push({ type: 'rule', write: rule[1] !== undefined, line });
      at++;
      continue;
    }
    if (/^ {0,3}>/.test(text)) {
      const taken = [];
      while (at < lines.length && !blank(lines[at].text) && (/^ {0,3}>/.test(lines[at].text) || !beginsBlock(lines, at))) {
        taken.push({ text: lines[at].text.replace(/^ {0,3}> ?/, ''), line: lines[at].line });
        at++;
      }
      blocks.push({ type: 'quote', blocks: blocksOf(taken, complain), line });
      continue;
    }
    if (POINT.test(text)) {
      at = list(lines, at, blocks, complain);
      continue;
    }
    if (/^ {0,3}<details>\s*$/i.test(text)) {
      at = details(lines, at, blocks, complain);
      continue;
    }
    if (isTable(lines, at)) {
      at = table(lines, at, blocks, complain);
      continue;
    }
    if (TAG.test(text) && !LINE_TAG.test(text.trimStart())) {
      throw new Refusal(`the tag ${TAG.exec(text)[0].trim()} is not allowed here`, line);
    }
    if (/^ {0,3}\[[^\]]+\]:\s/.test(text)) {
      throw new Refusal('links with their address in another place are not allowed here; write [words](address)', line);
    }
    const taken = [];
    while (at < lines.length && !blank(lines[at].text) && (taken.length === 0 || !beginsBlock(lines, at))) {
      if (taken.length > 0 && /^ {0,3}(=+|-+)\s*$/.test(lines[at].text)) {
        complain(lines[at].line, 'headings that are underlined are not known here; begin the line with #');
      }
      taken.push(lines[at++].text.trim());
    }
    blocks.push({ type: 'para', text: taken.join('\n'), line });
  }
  return blocks;
}

/** Whether something new begins here that ends a paragraph without an empty line. */
function beginsBlock(lines, at) {
  const { text } = lines[at];
  const point = POINT.exec(text);
  return (
    FENCE.test(text) || HEADING.test(text) || (RULE.test(text) && !/^ {0,3}-+\s*$/.test(text)) || /^ {0,3}>/.test(text) ||
    /^ {0,3}<\/?details>/i.test(text) || isTable(lines, at) ||
    // A year at the start of a line ("1986. It was") is no list; only 1 may begin one here.
    (point !== null && point[4] !== '' && (/^[-*+]$/.test(point[2]) || parseInt(point[2], 10) === 1))
  );
}

function list(lines, at, blocks, complain) {
  const first = POINT.exec(lines[at].text);
  const kind = first[2].at(-1);
  const made = { type: 'list', ordered: /\d/.test(first[2]), items: [], loose: false, line: lines[at].line };
  while (at < lines.length) {
    const mark = POINT.exec(lines[at].text);
    if (!mark || mark[2].at(-1) !== kind || RULE.test(lines[at].text)) {
      break;
    }
    const blanks = mark[3].length > 4 ? 1 : Math.max(mark[3].length, 1);
    const inner = mark[1].length + mark[2].length + blanks;
    const taken = [{ text: lines[at].text.slice(inner), line: lines[at].line }];
    const { line } = lines[at];
    at++;
    let fence = null;
    while (at < lines.length) {
      const { text } = lines[at];
      if (blank(text)) {
        let next = at;
        while (next < lines.length && blank(lines[next].text)) {
          next++;
        }
        if (next >= lines.length || indentOf(lines[next].text) < inner) {
          break;
        }
      } else if (indentOf(text) < inner && (fence !== null || beginsBlock(lines, at) || POINT.test(text) || blank(lines[at - 1].text))) {
        break;
      }
      const code = FENCE.exec(text.slice(Math.min(inner, indentOf(text))));
      if (code) {
        fence = fence === null ? code[2] : null;
      }
      taken.push({ text: text.slice(Math.min(inner, indentOf(text))), line: lines[at].line });
      at++;
    }
    made.items.push({ number: made.ordered ? parseInt(mark[2], 10) : null, blocks: blocksOf(taken, complain), line });
    // Empty lines between two points
    let next = at;
    while (next < lines.length && blank(lines[next].text)) {
      next++;
    }
    const again = next < lines.length ? POINT.exec(lines[next].text) : null;
    if (next > at && again && again[2].at(-1) === kind) {
      made.loose = true;
      at = next;
    }
  }
  made.loose ||= made.items.some((item) => item.blocks.filter((one) => one.type === 'para').length > 1);
  blocks.push(made);
  return at;
}

function details(lines, at, blocks, complain) {
  const { line } = lines[at];
  const taken = [];
  let summary = null;
  let deep = 1;
  let closed = false;
  for (at++; at < lines.length; at++) {
    const { text } = lines[at];
    deep += /^ {0,3}<details>\s*$/i.test(text) ? 1 : /^ {0,3}<\/details>\s*$/i.test(text) ? -1 : 0;
    if (deep === 0) {
      closed = true;
      at++;
      break;
    }
    const named = summary === null ? /^\s*<summary>(.*)<\/summary>\s*$/i.exec(text) : null;
    if (named) {
      summary = named[1];
    } else {
      taken.push(lines[at]);
    }
  }
  if (!closed || summary === null) {
    complain(line, '<details> needs a line <summary>words</summary> and </details> on a line of its own');
  }
  blocks.push({ type: 'details', summary: summary ?? 'More', blocks: blocksOf(taken, complain), line });
  return at;
}

const isTable = (lines, at) =>
  lines[at].text.includes('|') && at + 1 < lines.length && lines[at + 1].text.includes('-') && TABLE_LINE.test(lines[at + 1].text) &&
  cells(lines[at].text).length === cells(lines[at + 1].text).length && (lines[at + 1].text.includes('|') || /^\s*\|/.test(lines[at].text));

/** `\|` is a bar inside a cell, also in code. */
function cells(text) {
  const inner = text.trim().replace(/^\|/, '').replace(/(^|[^\\])\|$/, '$1');
  return inner.split(/(?<!\\)\|/).map((cell) => cell.trim().replace(/\\\|/g, '|'));
}

function table(lines, at, blocks, complain) {
  const { line } = lines[at];
  const head = cells(lines[at].text);
  const align = cells(lines[at + 1].text).map((cell) => (cell.startsWith(':') ? (cell.endsWith(':') ? 'center' : 'left') : cell.endsWith(':') ? 'right' : null));
  const rows = [];
  for (at += 2; at < lines.length && !blank(lines[at].text) && !beginsBlock(lines, at); at++) {
    const row = cells(lines[at].text);
    if (row.length > head.length) {
      complain(lines[at].line, `this row has ${row.length} cells, the table has ${head.length} columns; a bar inside of a cell is written \\|`);
    }
    rows.push(Array.from(head, (_, i) => row[i] ?? ''));
  }
  blocks.push({ type: 'table', head, align, rows, line });
  return at;
}

const PUNCTUATION = /[\p{P}\p{S}]/u;
const ENTITY = { __proto__: null, amp: '&', lt: '<', gt: '>', quot: '"', nbsp: '\u00a0', times: '×', minus: '−' };

/** The marks inside of a line, as a tree: text, code, strong, em, link, image, break, tag. */
export function inline(source, complain = () => {}) {
  const nodes = [];
  const text = (value) => {
    const last = nodes.at(-1);
    if (last?.type === 'text') {
      last.value += value;
    } else {
      nodes.push({ type: 'text', value });
    }
  };
  let at = 0;
  while (at < source.length) {
    const c = source[at];
    const rest = source.slice(at);
    if (c === '\\' && /[!-/:-@[-`{-~]/.test(source[at + 1] ?? '')) {
      text(source[at + 1]);
      at += 2;
    } else if (c === '`') {
      const run = /^`+/.exec(rest)[0];
      const end = endOfCode(source, at + run.length, run.length);
      if (end < 0) {
        text(run);
        at += run.length;
      } else {
        let code = source.slice(at + run.length, end).replace(/\n/g, ' ');
        if (code.startsWith(' ') && code.endsWith(' ') && code.trim() !== '') {
          code = code.slice(1, -1);
        }
        nodes.push({ type: 'code', value: code });
        at = end + run.length;
      }
    } else if ((c === '!' && source[at + 1] === '[') || c === '[') {
      const image = c === '!';
      const open = image ? at + 1 : at;
      if (source[open + 1] === '^') {
        complain('footnotes are not known here');
      }
      const close = endOfWords(source, open);
      const target = close < 0 ? null : /^\([ \n]*(?:<([^>]*)>|((?:[^\s()]|\([^\s()]*\))*))(?:[ \n]+"([^"]*)")?[ \n]*\)/.exec(source.slice(close + 1));
      if (!target) {
        text(image ? '![' : '[');
        at = open + 1;
        continue;
      }
      const words = source.slice(open + 1, close);
      const href = target[1] ?? target[2];
      at = close + 1 + target[0].length;
      checkAddress(href, { image });
      if (image) {
        nodes.push({ type: 'image', src: href, alt: plain(inline(words)) });
      } else {
        nodes.push({ type: 'link', href, children: inline(words, complain) });
      }
    } else if (c === '<') {
      const address = /^<(https?:\/\/[^\s<>]+)>/.exec(rest);
      const tag = LINE_TAG.exec(rest);
      const other = /^<\/?[a-zA-Z][^<>]*>/.exec(rest);
      if (address) {
        nodes.push({ type: 'link', href: checkAddress(address[1]), children: [{ type: 'text', value: address[1] }] });
        at += address[0].length;
      } else if (tag) {
        const name = tag[2].toLowerCase();
        const end = name === 'br' || tag[1] ? -1 : rest.toLowerCase().indexOf(`</${name}>`);
        if (name === 'br') {
          nodes.push({ type: 'break' });
          at += tag[0].length;
        } else if (end < 0) {
          throw new Refusal(`the tag ${tag[0]} has no partner`);
        } else {
          nodes.push({ type: 'tag', name, children: inline(rest.slice(tag[0].length, end), complain) });
          at += end + name.length + 3;
        }
      } else if (other) {
        throw new Refusal(`the tag ${other[0]} is not allowed here; write it between backticks when it is meant as text`);
      } else {
        text(c);
        at++;
      }
    } else if (c === '&' && /^&(#\d+|\w+);/.test(rest)) {
      const [whole, name] = /^&(#\d+|\w+);/.exec(rest);
      const known = name.startsWith('#') ? String.fromCodePoint(Number(name.slice(1))) : ENTITY[name];
      if (known === undefined) {
        complain(`${whole} is not known here`);
      }
      text(known ?? whole);
      at += whole.length;
    } else if (c === '*' || c === '_') {
      const run = c === '*' ? /^\*+/.exec(rest)[0] : /^_+/.exec(rest)[0];
      const before = source[at - 1] ?? ' ';
      const after = source[at + run.length] ?? ' ';
      const left = !/\s/.test(after) && (!PUNCTUATION.test(after) || /\s/.test(before) || PUNCTUATION.test(before));
      const right = !/\s/.test(before) && (!PUNCTUATION.test(before) || /\s/.test(after) || PUNCTUATION.test(after));
      nodes.push({
        type: 'mark', mark: c, count: run.length, whole: run.length,
        opens: left && (c === '*' || !right || PUNCTUATION.test(before)),
        closes: right && (c === '*' || !left || PUNCTUATION.test(after)),
      });
      at += run.length;
    } else {
      const plainText = /^[^\\`![<&*_]+/.exec(rest)?.[0] ?? c;
      text(plainText);
      at += plainText.length;
    }
  }
  return emphasised(nodes);
}

function endOfCode(source, from, length) {
  for (const run of source.slice(from).matchAll(/`+/g)) {
    if (run[0].length === length) {
      return from + run.index;
    }
  }
  return -1;
}

/** The bracket that closes the one at `open`. Code in between may have brackets of its own. */
function endOfWords(source, open) {
  let deep = 0;
  for (let at = open; at < source.length; at++) {
    if (source[at] === '\\') {
      at++;
    } else if (source[at] === '`') {
      const run = /^`+/.exec(source.slice(at))[0].length;
      const end = endOfCode(source, at + run, run);
      at = (end < 0 ? at : end) + run - 1;
    } else if (source[at] === '[') {
      deep++;
    } else if (source[at] === ']' && --deep === 0) {
      return at;
    }
  }
  return -1;
}

/** Pairs of * and _, by the rules of CommonMark. */
function emphasised(nodes) {
  for (let at = 0; at < nodes.length; at++) {
    const close = nodes[at];
    if (close.type !== 'mark' || !close.closes) {
      continue;
    }
    for (let from = at - 1; from >= 0; from--) {
      const open = nodes[from];
      const odd = (close.opens || open.closes) && (open.whole + close.whole) % 3 === 0 && (open.whole % 3 !== 0 || close.whole % 3 !== 0);
      if (open.type !== 'mark' || !open.opens || open.mark !== close.mark || odd) {
        continue;
      }
      const used = open.count >= 2 && close.count >= 2 ? 2 : 1;
      const children = nodes.slice(from + 1, at).map(asText);
      open.count -= used;
      close.count -= used;
      const made = { type: used === 2 ? 'strong' : 'em', children: joined(children) };
      nodes.splice(from + 1, at - from - 1, made);
      at = from + 2;
      if (open.count === 0) {
        nodes.splice(from, 1);
        at--;
      }
      if (close.count === 0) {
        nodes.splice(at, 1);
      }
      at--;
      break;
    }
  }
  return joined(nodes.map(asText));
}

const asText = (node) => (node.type === 'mark' ? { type: 'text', value: node.mark.repeat(node.count) } : node);

function joined(nodes) {
  const made = [];
  for (const node of nodes) {
    if (node.type === 'text' && made.at(-1)?.type === 'text') {
      made[made.length - 1] = { type: 'text', value: made.at(-1).value + node.value };
    } else {
      made.push(node);
    }
  }
  return made;
}

/** What is left of a line without its marks. */
export const plain = (nodes) =>
  nodes
    .map((node) => (node.type === 'text' || node.type === 'code' ? node.value : node.type === 'image' ? node.alt : node.type === 'break' ? ' ' : plain(node.children)))
    .join('')
    .replace(/\s+/g, ' ');
