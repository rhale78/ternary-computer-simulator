// The book is served from the same address as the page that controls the machine, and strangers may propose texts. Four
// places keep it harmless: html.mjs writes every element, addresses.mjs every address, sources.mjs opens every file, and
// drawings.mjs writes every drawing anew. These tests try to get past each of them, and past all of them together.
import assert from 'node:assert/strict';
import { cpSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { Address, checkAddress, idFrom, outside, placeHere, wayTo } from '../addresses.mjs';
import { drawing } from '../drawings.mjs';
import { document, Html, tag } from '../html.mjs';
import { findTarget } from '../links.mjs';
import { inline, parse } from '../markdown.mjs';
import { Refusal } from '../refusal.mjs';
import { inlineHtml } from '../render.mjs';
import { buildBook } from '../site.mjs';
import { Sources } from '../sources.mjs';
import { ADDRESSES, DRAWINGS, NAMES, TEXTS } from './hostile.mjs';
import { lookAt } from './look.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const tool = resolve(here, '..');
const repo = resolve(here, '../../..');
const refused = (run, note) => assert.throws(run, Refusal, note);
let work;
before(() => (work = mkdtempSync(join(tmpdir(), 'tern-book-'))));
after(() => rmSync(work, { recursive: true, force: true }));

/** A small repository of its own */
function place(files) {
  const root = mkdtempSync(join(work, 'place-'));
  for (const [name, content] of Object.entries(files)) {
    mkdirSync(dirname(join(root, name)), { recursive: true });
    writeFileSync(join(root, name), content);
  }
  return root;
}

// ---- One function writes every element ----

test('texts and values are escaped, whatever they are', () => {
  const evil = `"'><script>alert(1)</script>&`;
  const html = String(tag('p', { title: evil }, evil));
  assert.equal(html, '<p title="&quot;&#39;&gt;&lt;script&gt;alert(1)&lt;/script&gt;&amp;">&quot;&#39;&gt;&lt;script&gt;alert(1)&lt;/script&gt;&amp;</p>');
  assert.equal(String(tag('b', {}, '<i>', tag('i', {}, '<'))), '<b>&lt;i&gt;<i>&lt;</i></b>');
});

test('finished HTML is a type of its own, and nobody else can make it', () => {
  assert.throws(() => new Html('<script>'));
  assert.throws(() => new Html('<script>', Symbol('html')));
  assert.equal(String(tag('p', {}, { toString: () => '<script>' })), '<p>&lt;script&gt;</p>');
  assert.equal(String(tag('p', {}, Object.create(Html.prototype, { toString: { value: () => '<script>' } }))), '<p>&lt;script&gt;</p>');
  assert.throws(() => document('<p>'), Refusal);
});

test('elements and attributes that are not on the list are refused', () => {
  for (const name of ['script', 'iframe', 'object', 'embed', 'form', 'base', 'style', 'template', 'foreignObject', 'image', 'animate', 'a b', 'P']) {
    refused(() => tag(name, {}, 'x'), name);
  }
  for (const [name, attribute, value] of [['p', 'onclick', 'x'], ['p', 'style', 'x'], ['a', 'href', 'javascript:x'], ['a', 'href', 'a.html'], ['a', 'target', '_blank'], ['a', 'ping', 'x'],
    ['img', 'src', 'x'], ['img', 'srcset', 'x'], ['p', 'x" onclick="y', '1'], ['meta', 'http-equiv', 'refresh'], ['svg', 'xmlns', 'x'], ['path', 'd', 'url(x)'], ['path', 'fill', 'url(//x)'],
    ['path', 'marker-end', 'url(//x)'], ['link', 'rel', 'import'], ['p', 'class', 'a"b'], ['p', 'class', 'A'], ['p', 'id', 'a b'], ['p', 'id', 'a.b'], ['input', 'type', 'image'], ['button', 'type', 'submit'],
    ['p', 'tabindex', 'x'], ['svg', 'viewBox', '0 0 url(x) 1'], ['g', 'transform', 'matrix(1)'], ['html', 'data-root', 'x']]) {
    refused(() => tag(name, { [attribute]: value }), `${name} ${attribute}`);
  }
  refused(() => tag('br', {}, 'x'));
});

test('scripts and styles are files of the book, and nothing stands in them', () => {
  assert.equal(String(tag('script', { src: wayTo('a/b.html', 'theme/book.js'), defer: true })), '<script src="../theme/book.js" defer></script>');
  refused(() => tag('script', { src: outside('https://example.org/x.js') }));
  refused(() => tag('script', { src: wayTo('a.html', 'media/x.svg') }));
  refused(() => tag('script', { src: wayTo('a.html', 'theme/book.js') }, 'alert(1)'));
  refused(() => tag('link', { rel: 'stylesheet', href: outside('https://example.org/x.css') }));
  refused(() => tag('img', { src: outside('https://example.org/x.png'), alt: '' }));
});

// ---- One place for addresses ----

test('what is written in a text: only http, https, mailto, and ways to files', () => {
  for (const address of ADDRESSES) {
    refused(() => checkAddress(address), JSON.stringify(address));
    refused(() => checkAddress(address, { image: true }), JSON.stringify(address));
    refused(() => inline(`[x](<${address}>)`), JSON.stringify(address));
    refused(() => inline(`![x](<${address}>)`), JSON.stringify(address));
  }
  for (const good of ['https://example.org/a?b=c#d', 'http://127.0.0.1/', ['mailto:a', 'example.org'].join('@'), 'a.md', '../b/c.md#d-e', '#here']) {
    assert.equal(checkAddress(good), good);
  }
  refused(() => checkAddress('https://example.org/a.png', { image: true }));
});

test('what is written into a page: ./ or ../ and checked names, or a site with http, https or mailto', () => {
  assert.equal(String(wayTo('1-weigh/a.html', '2-look/b.html', 'trit')), '../2-look/b.html#trit');
  assert.equal(String(wayTo('a.html', 'b.html')), './b.html');
  assert.equal(String(wayTo('a.html', 'a.html', 'x')), '#x');
  assert.equal(String(placeHere('x-1')), '#x-1');
  for (const bad of ['javascript:x/a.html', 'a:b.html', '../a.html', '/a.html', 'a//b.html', 'a b.html', '.git/a.html', 'a/./b.html', '', 'a"b.html', 'a%2fb.html']) {
    refused(() => wayTo('a.html', bad), bad);
  }
  refused(() => placeHere('a"b'));
  refused(() => outside('javascript:alert(1)'));
  refused(() => outside('a.html'));
  assert.equal(String(outside('https://example.org/a"b')), 'https://example.org/a%22b');
  assert.throws(() => new Address('javascript:x'));
});

test('ids have only a to z, digits and -, and different names stay different', () => {
  const names = ['the-scale', 'größe', 'grosse', 'a_b', 'a-b', 'π', 'σ', 'x²'];
  const ids = names.map(idFrom);
  ids.forEach((id) => assert.match(id, /^[a-z0-9-]+$/));
  assert.equal(new Set(ids).size, names.length);
  refused(() => idFrom(''));
});

test('addresses over two lines or in another place', () => {
  const html = String(tag('p', {}, inlineHtml(inline('[x](java\nscript:alert(1))'))));
  assert.doesNotMatch(html, /<a/);
  refused(() => parse('[x][y]\n\n[y]: javascript:alert(1)'));
  refused(() => parse('* a\n\n  [y]: https://example.org'));
});

// ---- One place that opens files ----

test('a source is a file below docs/, with a plain name and a known ending', () => {
  const root = place({ 'docs/book/a.md': '# A\n', 'docs/book/.b.md': 'x', 'docs/book/a.exe': 'x', 'docs/book/a b.md': 'x', 'os/x.c': 'x', 'teacher-keys/k.md': 'SECRET', 'secret.txt': 'x' });
  const sources = new Sources(root);
  assert.equal(sources.text('docs/book/a.md'), '# A\n');
  for (const bad of ['docs/book/.b.md', 'docs/book/a.exe', 'docs/book/a b.md', 'os/x.c', 'secret.txt', 'teacher-keys/k.md', 'TEACHER-KEYS/k.md', 'docs/../teacher-keys/k.md', 'docs/../secret.txt', 'docs/book',
    'docs//book/a.md', '/docs/book/a.md', 'docs/book/a.md::$DATA', 'docs\\book\\a.md', 'docs/book/a.md ', 'docs/book/a.md.', 'docs/book/none.md', join(root, 'docs/book/a.md')]) {
    refused(() => sources.read(bad), bad);
  }
  assert.equal(new Sources(root, { teacher: true }).text('teacher-keys/k.md'), 'SECRET');
});

test('a name with other signs in the folders of the texts stops the build', () => {
  for (const name of NAMES.filter((one) => process.platform !== 'win32' || !/[:"<>|*?\\\x00-\x1f]|[. ]$/.test(one))) {
    const root = place({ 'docs/book/README.md': '# A\n', [`docs/book/${name}`]: '# x\n' });
    refused(() => buildBook({ root, out: join(root, 'out') }), name);
  }
});

test('links of the file system are refused, wherever they lead', (t) => {
  const root = place({ 'docs/book/README.md': '# A\n\n[x](in/k.md)\n', 'teacher-keys/k.md': '# K\n\nSECRET\n', 'docs/other/b.md': '# B\n' });
  for (const target of ['teacher-keys', 'docs/other']) {
    try {
      symlinkSync(join(root, target), join(root, 'docs/book/in'), 'junction');
    } catch (error) {
      if (error.code === 'EPERM') {
        t.skip('this computer allows no links');
        return;
      }
      throw error;
    }
    refused(() => new Sources(root).read(target === 'teacher-keys' ? 'docs/book/in/k.md' : 'docs/book/in/b.md'), target);
    refused(() => buildBook({ root, out: join(root, 'out') }), target);
    rmSync(join(root, 'docs/book/in'), { recursive: true });
  }
  // The folder of the texts itself may not be a link into the keys.
  const other = place({ 'teacher-keys/book/README.md': '# A\n\nSECRET\n' });
  symlinkSync(join(other, 'teacher-keys'), join(other, 'docs'), 'junction');
  refused(() => buildBook({ root: other, out: join(other, 'out') }));
});

test('where a link leads: to a file and a place that are there, inside of the repository', () => {
  const root = place({ 'docs/book/a.md': '# A glossary\n\n## Two `x`\n\n```\n# no\n```\n\n**trit**: a digit\n', 'docs/book/b.md': '# B\n', 'teacher-keys/k.md': '# K\n', 'os/x.c': 'x' });
  const sources = new Sources(root);
  const find = (address) => findTarget(sources, 'docs/book/b.md', address);
  assert.deepEqual([find('a.md#two-x').place, find('#b').name, find('a.md#trit').place, find('../../os/x.c').name], ['two-x', 'docs/book/b.md', 'trit', 'os/x.c']);
  for (const [bad, what] of [['c.md', /not there/], ['a.md#three', /no place/], ['a.md#no', /no place/], ['../../../x.md', /outside/], ['%2e%2e/%2e%2e/%2e%2e/x.md', /outside/], ['%zz.md', /proper/],
    ['../../teacher-keys/k.md', /teachers/], ['../../TEACHER-KEYS/k.md', /teachers|not there/], ['a.md::$DATA', /./], ['a%20.md', /./], ['../../.git/config', /./]]) {
    assert.throws(() => find(bad), (error) => error instanceof Refusal && what.test(error.message), bad);
  }
});

// ---- Drawings are written anew ----

test('a drawing keeps its shapes and words, and is written anew', () => {
  const text = '<?xml version="1.0" encoding="UTF-8"?>\n<svg xmlns=\'http://www.w3.org/2000/svg\' viewBox="0 0 2 3"><title id="t">a &lt; b &amp; c</title>\n<path d="M0 0L1 1" fill="#fff"/><text x="1" y="2">−1 → <tspan>2</tspan></text></svg>\n';
  const { file, width, height } = drawing('a.svg', Buffer.from(text));
  assert.equal(String(file), '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2 3"><title id="t">a &lt; b &amp; c</title>\n<path d="M0 0L1 1" fill="#fff"></path><text x="1" y="2">−1 → <tspan>2</tspan></text></svg>');
  assert.deepEqual([width, height], [2, 3]);
});

test('drawings with anything else are refused', () => {
  for (const bad of DRAWINGS) {
    refused(() => drawing('a.svg', Buffer.isBuffer(bad) ? bad : Buffer.from(bad)), String(bad).slice(0, 200));
  }
});

test('every drawing of the repository can be read', () => {
  const sources = new Sources(repo);
  const all = (folder) => sources.list(folder).flatMap((one) => (one.folder ? all(one.name) : one.name.endsWith('.svg') ? [one.name] : []));
  const names = all('docs');
  assert.ok(names.length > 90);
  names.forEach((name) => drawing(name, sources.read(name)));
});

// ---- Everything together ----

test('raw HTML and odd texts: refused, or harmless in the finished page', () => {
  let made = 0;
  for (const text of TEXTS) {
    const root = place({});
    cpSync(join(here, 'site'), root, { recursive: true });
    writeFileSync(join(root, 'docs/book/1-weigh/README.md'), `# Part 1\n\n${text}\n`);
    writeFileSync(join(root, 'docs/courses/first/lesson-1-slides.md'), `# "'><img src=x> ${/[\n<]/.test(text) ? '' : text}\n\n**Kind:** Slides\n\n## a\n\n${text}\n`.replace('<img src=x>', '`<img src=x>`'));
    try {
      buildBook({ root, out: join(root, 'out') });
    } catch (error) {
      assert.ok(error instanceof Refusal, `${text}\n${error.stack}`);
      assert.match(error.message, /^docs\/[\w./-]+:\d+: /, text);
      continue;
    }
    made++;
    lookAt(join(root, 'out'));
  }
  assert.ok(made > 5 && made < TEXTS.length, `${made} of ${TEXTS.length} were made`);
});

test('a last look at every page of the real book, by a reader that knows nothing of the writer', () => {
  buildBook({ root: repo, out: join(work, 'real') });
  assert.ok(lookAt(join(work, 'real')) > 200);
  buildBook({ root: join(here, 'site'), out: join(work, 'example') });
  lookAt(join(work, 'example'));
});

test('the reader of the last look finds what it is there for', () => {
  const whole = (body) => `<!doctype html>\n<html lang="en"><head><title>x</title></head><body>${body}</body></html>\n`;
  const bad = ['<p onclick="x">a</p>', '<a href="javascript:x">a</a>', '<a href="//evil.example">a</a>', '<a href="x.html">a</a>', '<script>x</script>', '<script src="https://x.example/a.js"></script>', '<iframe></iframe>', '<p style="x">a</p>',
    '<img src=x>', '<p title="a" title="b">a</p>', '<!-- x -->', '<p>a', '<svg><script></script></svg>', '<p id="a">a</p><p id="a">b</p>', 'a & b', '<use href="./a.html#x"></use>'];
  bad.forEach((body, i) => {
    const folder = place({ [`page-${i}/a.html`]: whole(body) });
    assert.throws(() => lookAt(folder), body);
  });
  lookAt(place({ 'a.html': whole('<p title="x">a &amp; b</p>') }));
});

test('guard: elements are written in html.mjs only, and files are opened in sources.mjs only', () => {
  for (const name of readdirSync(tool).filter((one) => one.endsWith('.mjs'))) {
    const code = readFileSync(join(tool, name), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[\s;])\/\/.*$/gm, '$1');
    if (name === 'markdown.mjs') {
      // It reads marks and cannot write any: what it gives on are texts, and `tag` escapes texts.
      assert.doesNotMatch(code, /html\.mjs/);
    } else if (name !== 'html.mjs') {
      // A "<" in front of a letter, "/" or "!" inside of quotation marks. Patterns that read Markdown stand between slashes.
      const strings = code.match(/`(?:[^`\\]|\\[\s\S])*`|'(?:[^'\\\n]|\\.)*'|"(?:[^"\\\n]|\\.)*"/g) ?? [];
      assert.deepEqual(strings.filter((one) => /<(?:[a-z/$]|!(?:--|\[cdata|doctype))/i.test(one)), [], `${name} writes an element by itself`);
    }
    if (name !== 'sources.mjs') {
      assert.doesNotMatch(code, /readFile|createReadStream|openSync|readSync|copyFile|cpSync|readlink|realpath/, `${name} opens a file by itself`);
    }
    if (!['sources.mjs', 'output.mjs'].includes(name)) {
      assert.doesNotMatch(code, /['"]node:(fs|child_process|http|https|net)|require\(/, `${name} has no business with files`);
    }
  }
});
