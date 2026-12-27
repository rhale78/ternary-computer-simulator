// The whole book: the example pages in site/, and the real texts of the repository.
import assert from 'node:assert/strict';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { buildBook } from '../site.mjs';
import { Refusal } from '../refusal.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, '../../..');
const example = join(here, 'site');
let work;
let out;
let result;

before(() => {
  work = mkdtempSync(join(tmpdir(), 'tern-book-'));
  out = join(work, 'book');
  result = buildBook({ root: example, out });
});
after(() => rmSync(work, { recursive: true, force: true }));

const files = (folder, way = '') => readdirSync(join(folder, way), { withFileTypes: true }).flatMap((one) => (one.isDirectory() ? files(folder, `${way}${one.name}/`) : [way + one.name]));
const read = (name) => readFileSync(join(out, name), 'utf8');
/** What stands on the page, without its frame */
const text = (name) => /<article[\s\S]*<\/article>/.exec(read(name))[0];

/** Copies the example, changes it, and builds it. */
function changed(change, options = {}) {
  const root = mkdtempSync(join(work, 'changed-'));
  cpSync(example, root, { recursive: true });
  change(root);
  const to = join(root, options.teacher ? 'teacher-keys/html' : 'out');
  return { root, out: to, ...buildBook({ root, out: to, ...options }) };
}

test('the example has a page for every text, and nothing to complain about', () => {
  assert.deepEqual(result.complaints, []);
  const pages = files(out).filter((name) => name.endsWith('.html')).sort();
  assert.deepEqual(pages, ['1-weigh/01-scale.html', '1-weigh/code/APPLE.BAS.html', '1-weigh/index.html', '2-look/glossary.html', 'courses/first/diploma.html', 'courses/first/exam-1.html', 'courses/first/lesson-1-slides.html',
    'courses/first/plan.html', 'courses/first/quiz-1.html', 'courses/first/rubric.html', 'courses/first/worksheet-1-answers.html', 'courses/first/worksheet-1.html', 'courses/index.html', 'index.html']);
});

test('building twice gives the same bytes', () => {
  const second = join(work, 'second');
  buildBook({ root: example, out: second });
  assert.deepEqual(files(second), files(out));
  for (const name of files(out)) {
    assert.ok(readFileSync(join(second, name)).equals(readFileSync(join(out, name))), name);
  }
});

test('old pages do not stay in the folder, but a folder that is no book is not cleared', () => {
  writeFileSync(join(out, 'old.html'), 'x');
  buildBook({ root: example, out });
  assert.equal(existsSync(join(out, 'old.html')), false);
  const other = join(work, 'other');
  mkdirSync(other);
  writeFileSync(join(other, 'mine.txt'), 'x');
  assert.throws(() => buildBook({ root: example, out: other }), /not a book/);
  assert.equal(existsSync(join(other, 'mine.txt')), true);
});

test('every link, picture and script of every page is a file beside it, or a link to another site', () => {
  for (const name of files(out).filter((one) => one.endsWith('.html'))) {
    const html = read(name);
    for (const [, attribute, value] of html.matchAll(/\s(href|src)="([^"]*)"/g)) {
      if (attribute === 'href' && /^https?:\/\//.test(value)) {
        continue;
      }
      const [way, place] = value.replace(/&amp;/g, '&').split('#');
      const target = way === '' ? join(out, name) : join(out, dirname(name), decodeURIComponent(way));
      assert.ok(existsSync(target), `${name}: ${value}`);
      if (place) {
        assert.ok(readFileSync(target, 'utf8').includes(`id="${decodeURIComponent(place)}"`), `${name}: ${value}`);
      }
    }
  }
});

test('no page holds a script, a style or a handler of its own, so the policy of the server lets all of it work', () => {
  for (const name of files(out).filter((one) => one.endsWith('.html'))) {
    const html = read(name);
    assert.deepEqual([...html.matchAll(/<script\b([^>]*)>([^<]*)/g)].filter(([, attributes, inside]) => !/ src="/.test(attributes) || inside !== ''), [], name);
    assert.doesNotMatch(html, /<style|\sstyle="|\son[a-z]+="|<iframe|<form|javascript:/i, name);
    const ids = [...html.matchAll(/\sid="([^"]*)"/g)].map((match) => match[1]);
    assert.equal(new Set(ids).size, ids.length, `${name}: an id is there twice`);
    assert.equal([...html.matchAll(/<h1\b/g)].length, 1, `${name}: one heading of the first level`);
    assert.match(html, /<html lang="en"/);
    assert.match(html, /<title>[^<]+<\/title>/);
  }
});

test('the programs of the book ask nobody for anything, and store only what the reader chooses', () => {
  for (const name of files(join(here, '../theme')).filter((one) => one.endsWith('.js'))) {
    const code = readFileSync(join(here, '../theme', name), 'utf8').replace(/\/\*[\s\S]*?\*\/|(^|\s)\/\/.*$/gm, '');
    assert.doesNotMatch(code, /\bfetch\b|XMLHttpRequest|WebSocket|EventSource|sendBeacon|document\.cookie|sessionStorage|indexedDB|caches|serviceWorker|https?:|\beval\b|new Function|innerHTML|outerHTML|insertAdjacentHTML|document\.write|postMessage|import\(/, name);
    assert.ok([...code.matchAll(/localStorage\.setItem/g)].length <= 1, `${name}: one place that stores`);
  }
  const css = readFileSync(join(here, '../theme/book.css'), 'utf8');
  assert.doesNotMatch(css, /@import|https?:|url\((?!['"]?\.\.?\/fonts\/)/);
});

test('the head of a chapter: level, time, what it needs and what it gives', () => {
  const html = text('1-weigh/01-scale.html');
  assert.match(html, /<h1[^>]*>The scale<\/h1>/);
  assert.match(html, /class="levels"[^>]*>[\s\S]*?Start/);
  assert.match(html, /\d+ minutes? to read/);
  assert.match(html, /You will learn[\s\S]*<li>to weigh with three weights<\/li>/);
});

test('where am I: the part is open in the contents, the page is marked, before and next are there', () => {
  const html = read('1-weigh/01-scale.html');
  assert.match(html, /<a href="\.\/01-scale\.html" aria-current="page"/);
  assert.match(html, /aria-label="Where you are"[\s\S]*?Weighing/);
  assert.match(html, /rel="prev" href="\.\/index\.html"/);
  assert.match(html, /rel="next" href="\.\.\/2-look\/glossary\.html"/);
});

test('a drawing that is much wider than the page is there twice: as a whole, and in its real size in a pane that scrolls', () => {
  const { out: to } = changed((root) => {
    const file = join(root, 'docs/book/1-weigh/scale.svg');
    writeFileSync(file, readFileSync(file, 'utf8').replace(/viewBox="[^"]*"/, 'viewBox="0 0 3070 526"'));
  });
  const page = readFileSync(join(to, '1-weigh/01-scale.html'), 'utf8');
  assert.match(page, /<a class="zoom"[^>]*><img [^>]*width="3070"[^>]*><\/a><div class="scroll real-size" tabindex="0" role="region" aria-label="The same picture in its real size\. It scrolls sideways\."><img [^>]*width="3070"[^>]*aria-hidden="true"[^>]*><\/div>/);
  assert.doesNotMatch(read('1-weigh/01-scale.html'), /real-size/);
});

test('boxes, figure, code, drawing and answers of a chapter', () => {
  const html = text('1-weigh/01-scale.html');
  for (const kind of ['try', 'binary', 'careful', 'teachers', 'pause', 'curious']) {
    assert.match(html, new RegExp(`class="box ${kind}"`));
  }
  assert.match(html, /<figure>[\s\S]*?<img src="\.\.\/media\/book\/1-weigh\/scale\.svg" alt="A scale with an apple[^"]*" width="240" height="90"[\s\S]*?<figcaption>Figure 1: [\s\S]*?The picture in words[\s\S]*?The beam is level/);
  assert.match(html, /<svg[^>]*role="img"/);
  assert.match(html, /<details class="answer"><summary>Answer<span class="unseen"> to exercise 1<\/span><\/summary>[\s\S]*?= 6\./);
  assert.match(html, /What to type[\s\S]*TCT \/R APPLE\.TCT/);
  assert.match(html, /<b>TCT \/R APPLE\.TCT<\/b>/);
});

test('paper says how to get the answers, when none of them is open', () => {
  assert.match(text('1-weigh/01-scale.html'), /<p class="on-paper">The answers are not on this sheet\./);
  const css = read('theme/book.css');
  assert.match(css, /\.on-paper \{ display: none; \}/);
  assert.match(css, /main:not\(:has\(\.answer\[open\]\)\) \.on-paper \{ display: block; \}/);
});

test('a word of the glossary is explained once on a page, everyday words are not', () => {
  const html = text('1-weigh/01-scale.html');
  assert.equal([...html.matchAll(/class="term"[^>]*>trits?</g)].length, 1);
  assert.match(html, /href="\.\.\/2-look\/glossary\.html#trit" aria-describedby="tern-frame-meaning-trit"/);
  assert.match(read('1-weigh/01-scale.html'), /id="tern-frame-meaning-trit"[^>]*>[\s\S]*?one digit with three values/);
  assert.doesNotMatch(/id="tern-frame-meaning-trit"[^>]*>(.*?)<\/p>/.exec(read('1-weigh/01-scale.html'))[1], /nine/, 'only the meaning of this word');
  assert.match(html, /class="term"[^>]*>the glossary</, 'a link into the glossary shows its meaning, too');
  assert.match(text('2-look/glossary.html'), /<dt id="trit">trit<\/dt>/);
  assert.doesNotMatch(read('2-look/glossary.html'), /class="term"/);
});

test('a file that the book has is a page, a file that it only names is no link', () => {
  const html = text('1-weigh/01-scale.html');
  assert.match(html, /<a href="\.\/code\/APPLE\.BAS\.html"/);
  assert.match(read('1-weigh/code/APPLE.BAS.html'), /PRINT/);
  assert.match(html, /<span class="source">the system <code>os\/lib\/scale\.c<\/code><\/span>/);
});

test('the search finds words, and its texts cannot end the script', () => {
  const code = read('theme/index.js');
  assert.doesNotMatch(code, /[<>]/);
  const { pages, places } = JSON.parse(/^self\.ternBookIndex=(.*);\n$/.exec(code)[1]);
  const found = places.filter(([, , , words]) => words.includes('gives another number'));
  assert.equal(found.length, 1);
  assert.equal(pages[found[0][0]][0], '1-weigh/01-scale.html');
});

test('a diploma is no sheet: no label, no line for the date above it, but a button to print', () => {
  const page = read('courses/first/diploma.html');
  assert.match(page, /<body class="diploma"/);
  assert.doesNotMatch(page, /class="who"|class="number"/);
  assert.match(page, /class="print needs-js"/);
});

test('a table with empty cells on a sheet has boxes to write in', () => {
  assert.match(read('courses/first/worksheet-1.html'), /<table class="fill">/);
});

test('a worksheet has no answers on it, its second page has them', () => {
  assert.doesNotMatch(read('courses/first/worksheet-1.html'), /another sum|1TT/);
  assert.doesNotMatch(text('courses/first/worksheet-1.html'), />Answers</);
  assert.match(text('courses/first/worksheet-1.html'), /class="write"[\s\S]*class="room cm5"/);
  assert.match(text('courses/first/worksheet-1-answers.html'), /1TT[\s\S]*another sum/);
  assert.doesNotMatch(read('theme/index.js'), /another sum/);
});

test('slides: one section each, the notes marked as notes', () => {
  const html = read('courses/first/lesson-1-slides.html');
  assert.equal([...html.matchAll(/<section class="slide"/g)].length, 4);
  assert.equal([...html.matchAll(/<aside class="notes"/g)].length, 3);
  assert.match(html, /theme\/slides\.js/);
});

test('quiz, exam, rubric and week plan', () => {
  assert.match(text('courses/first/quiz-1.html'), /<fieldset class="choices" data-right="b">[\s\S]*type="radio"/);
  assert.match(text('courses/first/exam-1.html'), /5 points[\s\S]*Name[\s\S]*Date/);
  assert.doesNotMatch(text('courses/first/exam-1.html'), /data-right|class="answer"/);
  assert.match(text('courses/first/rubric.html'), /class="rubric"/);
  assert.match(text('courses/first/plan.html'), /class="weeks"/);
});

test('what is for teachers only never gets into the public book', () => {
  for (const name of files(out)) {
    assert.ok(!readFileSync(join(out, name)).includes('CANARY'), name);
  }
  const linked = (root) => writeFileSync(join(root, 'docs/book/1-weigh/README.md'), '# Part 1\n\n[key](../../../teacher-keys/courses/first/exam-1-key.md)\n');
  assert.throws(() => changed(linked), (error) => error instanceof Refusal && /README\.md:3.*teachers/.test(error.message));
  const pictured = (root) => {
    writeFileSync(join(root, 'teacher-keys/k.svg'), '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1 1"/>');
    writeFileSync(join(root, 'docs/book/1-weigh/README.md'), '# Part 1\n\n![key](../../../teacher-keys/k.svg)\n');
  };
  assert.throws(() => changed(pictured), Refusal);
});

test('a key that lies in the wrong folder, and answers in an exam, stay out and are reported', () => {
  const { root, complaints } = changed((folder) => {
    cpSync(join(folder, 'teacher-keys/courses/first/exam-1-key.md'), join(folder, 'docs/courses/first/key.md'));
    writeFileSync(join(folder, 'docs/courses/first/exam-1.md'), '# Exam 1\n\n**Kind:** Exam\n\n1. One? (1 point)\n\n## Answers\n\n1. CANARY\n');
  });
  assert.equal(complaints.filter((one) => /teacher-keys/.test(one)).length, 2);
  for (const name of files(join(root, 'out'))) {
    assert.ok(!readFileSync(join(root, 'out', name)).includes('CANARY'), name);
  }
});

test('the book for teachers has the keys, says so on each page, and may not lie in the web page', () => {
  const { root, complaints } = changed(() => {}, { teacher: true });
  assert.deepEqual(complaints, []);
  const key = readFileSync(join(root, 'teacher-keys/html/teachers/courses/first/exam-1-key.html'), 'utf8');
  assert.match(key, /CANARY/);
  assert.match(key, /Only for teachers/);
  assert.match(key, /href="\.\.\/\.\.\/\.\.\/courses\/first\/exam-1\.html"/);
  assert.throws(() => buildBook({ root: example, out: join(example, 'web/dist/book'), teacher: true }), /inside of the repository/);
  assert.throws(() => buildBook({ root: example, out: join(example, 'web/dist/book').toUpperCase(), teacher: true }), /inside of the repository/);
  assert.equal(existsSync(join(example, 'web')), false);
});

test('a harmful text stops the build and says where, and writes nothing', () => {
  const bad = (body) => (root) => writeFileSync(join(root, 'docs/book/1-weigh/README.md'), `# Part 1\n\n**a**: ${body}\n`);
  for (const body of ['[x](<\u0001javascript:alert(1)>)', '<img src=x onerror=alert(1)>', '![x](https://evil.example/a.png)', '> [x](../../../../x.md)', '* [x](/api/files)', '| a |\n|---|\n| ![](../../../os/lib/scale.c) |']) {
    assert.throws(() => changed(bad(body)), (error) => error instanceof Refusal && /^docs\/book\/1-weigh\/README\.md:[345]: /.test(error.message), body);
  }
  const root = mkdtempSync(join(work, 'nothing-'));
  cpSync(example, root, { recursive: true });
  bad('<script>')(root);
  assert.throws(() => buildBook({ root, out: join(root, 'out') }), Refusal);
  assert.equal(existsSync(join(root, 'out')), false);
});

test('a link to nothing becomes its words, with a complaint', () => {
  const { root, complaints } = changed((folder) => writeFileSync(join(folder, 'docs/book/1-weigh/README.md'), '# Part 1\n\n[one](nowhere.md) [two](01-scale.md#nowhere)\n\n![three](no.svg)\n'));
  assert.deepEqual(complaints.map((one) => one.split(': ')[0]), ['docs/book/1-weigh/README.md:3', 'docs/book/1-weigh/README.md:3', 'docs/book/1-weigh/README.md:5']);
  assert.match(readFileSync(join(root, 'out/1-weigh/index.html'), 'utf8'), /<p>one two<\/p>/);
});

test('texts with </script> and quotes stay texts, in the page, the glossary and the search', () => {
  const { root } = changed((folder) => writeFileSync(join(folder, 'docs/book/2-look/glossary.md'),
    '# "\'>< glossary\n\n**trit**: `</script><script>alert(1)</script>` and "\' onfocus=x\n\n**balanced ternary**: x\n\n## `"><script>`\n\nx\n'));
  for (const name of files(join(root, 'out')).filter((one) => /\.(html|js)$/.test(one) && !/theme\/(book|slides|early)\.js/.test(one))) {
    const html = readFileSync(join(root, 'out', name), 'utf8');
    assert.doesNotMatch(html, /<script>|<\/script><script>alert/, name);
  }
});

test('the real books: nothing is refused, and they are made in seconds', () => {
  const begin = performance.now();
  const { complaints, pages } = buildBook({ root: repo, out: join(work, 'real') });
  assert.ok(performance.now() - begin < 15_000);
  assert.ok(pages > 90, `${pages} pages`);
  // The texts change every day, and a complaint harms nobody. `node tools/book/build.mjs --strict` is for those who write them.
  assert.ok(complaints.length < 30, complaints.join('\n'));
});
