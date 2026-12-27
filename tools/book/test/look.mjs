// Looks at a finished book as a stranger: it reads the files, knows nothing of the code that wrote them, and has lists of
// its own. The writer has one way to write an element, so anything that is written differently is a fault by itself.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, posix } from 'node:path';

const ELEMENTS = new Set(('a article aside b blockquote body br button code dd details div dl dt em fieldset figcaption figure footer h1 h2 h3 h4 h5 h6 head header hr html i img input kbd label legend li link main meta nav ol p '
  + 'pre script section small span strong sub summary sup table tbody td th thead title tr ul circle defs desc ellipse g line marker path polygon polyline rect svg text tspan').split(' '));
const SHAPES = new Set('svg title desc defs g path rect circle ellipse line polyline polygon text tspan marker'.split(' '));
const VOID = new Set('br hr img input link meta'.split(' '));
const ATTRIBUTE = /^(alt|aria-[a-z]+|class|content|charset|data-(root|ref|copy|right)|defer|hidden|href|id|lang|loading|name|rel|role|scope|src|start|tabindex|title|type|value|width|height|viewBox|xmlns|cx|cy|r|rx|ry|x|y|x1|x2|y1|y2|d|points|fill|stroke|stroke-(width|linecap|linejoin|dasharray)|font-(size|weight|family)|text-anchor|paint-order|transform|opacity|marker-(start|end)|refX|refY|markerWidth|markerHeight|orient)$/;

function readElements(name, text, allowed) {
  const elements = [];
  const open = [];
  let at = 0;
  const element = /<(\/?)([a-zA-Z][a-zA-Z0-9]*)((?: [a-zA-Z][a-zA-Z0-9-]*(?:="[^"<>]*")?)*)>/y;
  while (at < text.length) {
    if (text[at] !== '<') {
      const end = text.indexOf('<', at);
      const words = text.slice(at, end < 0 ? undefined : end);
      assert.doesNotMatch(words, />|&(?!(amp|lt|gt|quot|#39);)/, `${name}: a sign that is not escaped in ${JSON.stringify(words.slice(0, 80))}`);
      assert.ok(open.at(-1) !== 'script', `${name}: something stands in a script`);
      at += words.length;
      continue;
    }
    element.lastIndex = at;
    const match = element.exec(text);
    assert.ok(match, `${name}: ${JSON.stringify(text.slice(at, at + 80))} is not written like the others`);
    const [whole, close, tag, rest] = match;
    assert.ok(allowed.has(tag), `${name}: <${tag}>`);
    if (close) {
      assert.equal(open.pop(), tag, `${name}: </${tag}>`);
    } else {
      const attributes = new Map();
      for (const [, attribute, value = ''] of rest.matchAll(/ ([a-zA-Z][a-zA-Z0-9-]*)(?:="([^"]*)")?/g)) {
        assert.match(attribute, ATTRIBUTE, `${name}: ${attribute} in <${tag}>`);
        assert.ok(!attributes.has(attribute), `${name}: ${attribute} twice`);
        assert.doesNotMatch(value, /&(?!(amp|lt|gt|quot|#39);)/, `${name}: ${attribute}="${value}"`);
        attributes.set(attribute, value);
      }
      elements.push({ tag, attributes });
      if (!VOID.has(tag)) {
        open.push(tag);
      }
    }
    at += whole.length;
  }
  assert.deepEqual(open, [], `${name}: not closed`);
  return elements;
}

/** @returns {number} how many files were looked at */
export function lookAt(folder) {
  const files = [];
  (function walk(way) {
    for (const one of readdirSync(join(folder, way), { withFileTypes: true })) {
      if (one.isDirectory()) {
        walk(`${way}${one.name}/`);
      } else {
        files.push(way + one.name);
      }
    }
  })('');
  const there = new Set(files);
  for (const name of files) {
    assert.match(name, /^([A-Za-z0-9_-][A-Za-z0-9_.-]*\/)*[A-Za-z0-9_-][A-Za-z0-9_.-]*\.(html|svg|png|gif|jpe?g|js|css|woff2)$/, `the name ${name}`);
    const content = readFileSync(join(folder, name));
    assert.ok(!content.includes('CANARY'), `${name} has a text for teachers`);
    if (name.endsWith('.svg')) {
      for (const { attributes } of readElements(name, content.toString('utf8'), SHAPES)) {
        assert.ok(!attributes.has('href') && !attributes.has('src'), name);
        attributes.forEach((value, attribute) => assert.doesNotMatch(value, /url\(|:(?!\/\/www\.w3\.org\/2000\/svg$)/, `${name}: ${attribute}`));
      }
    } else if (name.endsWith('.html')) {
      const text = content.toString('utf8');
      assert.ok(text.startsWith('<!doctype html>\n<html'), name);
      const elements = readElements(name, text.slice('<!doctype html>\n'.length), ELEMENTS);
      const ids = elements.map(({ attributes }) => attributes.get('id')).filter((id) => id !== undefined);
      ids.forEach((id) => assert.match(id, /^[a-z0-9-]+$/, name));
      assert.equal(new Set(ids).size, ids.length, `${name}: an id is there twice`);
      for (const { tag, attributes } of elements) {
        for (const attribute of ['href', 'src']) {
          const value = attributes.get(attribute);
          if (value === undefined) {
            continue;
          }
          if (tag === 'a' && /^(https?:\/\/[a-z0-9]|mailto:[a-z0-9])/i.test(value)) {
            continue;
          }
          assert.match(value, /^(#[a-z0-9-]+|\.\.?\/[A-Za-z0-9_.\/-]*(#[a-z0-9-]+)?)$/, `${name}: ${attribute}="${value}"`);
          if (value !== '../' && !/^(\.\.\/)+$/.test(value)) {
            const target = value.startsWith('#') ? name : posix.join(posix.dirname(name), value.split('#')[0]);
            assert.ok(there.has(target), `${name}: ${value} is not there`);
          }
          if (tag === 'script' || tag === 'link') {
            assert.match(value, /^(\.\.?\/)+theme\/[a-z]+\.(js|css)$/, `${name}: ${value}`);
          }
        }
        if (tag === 'meta') {
          assert.ok(!attributes.has('http-equiv'), name);
        }
        if (tag === 'script') {
          assert.ok(attributes.has('src'), `${name}: a script of its own`);
        }
        const marker = attributes.get('marker-end') ?? attributes.get('marker-start');
        assert.ok(marker === undefined || /^url\(#[a-z0-9-]+\)$/.test(marker), `${name}: ${marker}`);
        attributes.forEach((value, attribute) => assert.ok(attribute.startsWith('marker-') || ['title', 'alt', 'content', 'data-copy', 'data-ref', 'href'].includes(attribute) || attribute === 'aria-label' || !/url\(|script:/i.test(value), `${name}: ${attribute}="${value}"`));
      }
    }
  }
  return files.length;
}
