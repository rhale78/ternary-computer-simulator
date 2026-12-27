// The Markdown that the books use, and a complaint about everything else.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { inline, parse, plain } from '../markdown.mjs';
import { inlineHtml } from '../render.mjs';

const html = (text) => String(inlineHtml(inline(text)));
function read(text) {
  const complaints = [];
  return { blocks: parse(text, (line, what) => complaints.push(`${line}: ${what}`)), complaints };
}

test('marks inside of a line', () => {
  assert.equal(html('a **bold** and *slanted* word'), 'a <strong>bold</strong> and <em>slanted</em> word');
  assert.equal(html('**Exactly *here*.**'), '<strong>Exactly <em>here</em>.</strong>');
  assert.equal(html('***both***'), '<em><strong>both</strong></em>');
  assert.equal(html('2 * 3 * 4 and snake_case_name'), '2 * 3 * 4 and snake_case_name');
  assert.equal(html('`a < b` and ``x ` y``'), '<code>a &lt; b</code> and <code>x ` y</code>');
  assert.equal(html('`**not bold**`'), '<code>**not bold**</code>');
  assert.equal(html('a \\* b \\| c'), 'a * b | c');
  assert.equal(html('x < 3 & y > 4'), 'x &lt; 3 &amp; y &gt; 4');
  assert.equal(html('one<br/>two<br>three'), 'one<br>two<br>three');
  assert.equal(html('m<sup>2</sup>, H<sub>2</sub>O, <kbd>Esc</kbd>'), 'm<sup>2</sup>, H<sub>2</sub>O, <kbd>Esc</kbd>');
});

test('links and pictures', () => {
  const link = (node, words) => ['[', words, ` to ${node.href}]`];
  const image = (node) => `(${node.alt}: ${node.src})`;
  const linked = (text) => String(inlineHtml(inline(text), { link, image }));
  assert.equal(linked('see [the `MEM` page](a.md#mem)'), 'see [the <code>MEM</code> page to a.md#mem]');
  assert.equal(linked('![A gate](g.svg)'), '(A gate: g.svg)');
  assert.equal(html('<https://example.org/a>'), '<a class="out" href="https://example.org/a" rel="noopener noreferrer">https://example.org/a</a>');
  assert.equal(html('an [open] bracket and f(x)'), 'an [open] bracket and f(x)');
  assert.equal(linked('[a [b] c](d.md)'), '[a [b] c to d.md]');
});

test('the plain text of a line, for names and the search', () => {
  assert.equal(plain(inline('The **`MEM`** [page](a.md) ![x](y.svg)')), 'The MEM page x');
});

test('footnotes are reported', () => {
  const said = [];
  inline('Look[^1]', (what) => said.push(what));
  assert.match(said[0], /footnote/);
});

test('headings, paragraphs, code', () => {
  const { blocks, complaints } = read('# One\n\ntext\nmore\n```c file=A.C\nint a;\n\n  b\n```\n\n## Two `x`\n');
  assert.deepEqual(complaints, []);
  assert.deepEqual(blocks.map((one) => one.type), ['heading', 'para', 'code', 'heading']);
  assert.equal(blocks[1].text, 'text\nmore');
  assert.deepEqual([blocks[2].lang, blocks[2].info, blocks[2].text], ['c', 'file=A.C', 'int a;\n\n  b']);
  assert.deepEqual([blocks[3].level, blocks[3].text, blocks[3].line], [2, 'Two `x`', 11]);
});

test('lists with numbers, points, paragraphs and code inside', () => {
  const { blocks } = read('1. one\n2. two\n\n   more\n\n   ```text\n   code\n     deep\n   ```\n3. three\n   * a\n   * b\n\nend');
  assert.deepEqual(blocks.map((one) => one.type), ['list', 'para']);
  const [list] = blocks;
  assert.equal(list.ordered, true);
  assert.deepEqual(list.items.map((one) => one.number), [1, 2, 3]);
  assert.deepEqual(list.items[1].blocks.map((one) => one.type), ['para', 'para', 'code']);
  assert.equal(list.items[1].blocks[2].text, 'code\n  deep');
  assert.equal(list.items[2].blocks[1].items.length, 2);
});

test('a line that goes on without being moved in belongs to the point above', () => {
  const { blocks } = read('* one\ngoes on\n* two');
  assert.equal(blocks[0].items.length, 2);
  assert.equal(blocks[0].items[0].blocks[0].text, 'one\ngoes on');
});

test('a line that is moved in by four is code', () => {
  assert.deepEqual(read('a\n\n    b = 1\n      c\n\nd').blocks.map((one) => [one.type, one.text]), [['para', 'a'], ['code', 'b = 1\n  c'], ['para', 'd']]);
});

test('a list with a number in front of a sentence does not break a paragraph', () => {
  assert.deepEqual(read('In the year\n1986. It was').blocks.map((one) => one.type), ['para']);
});

test('tables with marks for left and right, and a bar inside', () => {
  const { blocks, complaints } = read('| A | B |\n|:--|--:|\n| `a \\| b` | 2 |\n| x | |\n');
  assert.deepEqual(complaints, []);
  assert.deepEqual(blocks[0].align, ['left', 'right']);
  assert.deepEqual(blocks[0].head, ['A', 'B']);
  assert.deepEqual(blocks[0].rows, [['`a | b`', '2'], ['x', '']]);
});

test('a row with too many cells is reported', () => {
  assert.match(read('| A | B |\n|---|---|\n| 1 | 2 | 3 |').complaints[0], /^3: .*3 cells/);
});

test('quotes hold blocks', () => {
  const { blocks } = read('> **Careful.** hot\n> goes on\n>\n> * a\n> * b\n\nout');
  assert.deepEqual(blocks.map((one) => one.type), ['quote', 'para']);
  assert.deepEqual(blocks[0].blocks.map((one) => one.type), ['para', 'list']);
});

test('an answer that opens on a click', () => {
  const { blocks } = read('<details>\n<summary>Answer</summary>\n\nIt is **6**.\n\n</details>\n\nafter');
  assert.deepEqual(blocks.map((one) => one.type), ['details', 'para']);
  assert.equal(blocks[0].summary, 'Answer');
  assert.equal(blocks[0].blocks[0].text, 'It is **6**.');
});

test('comments vanish, also between the rows of a table; in code they stay', () => {
  const { blocks, complaints } = read('| A |\n|---|\n<!-- a mark -->\n| 1 |\n<!-- its end -->\n| 2 | <!-- a line -->\n\na <!-- b -->c\n\n```\n<!-- d -->\n```');
  assert.deepEqual(complaints, []);
  assert.deepEqual(blocks[0].rows, [['1'], ['2']]);
  assert.equal(blocks[1].text, 'a c');
  assert.equal(blocks[2].text, '<!-- d -->');
});

test('lines to write on and rules', () => {
  const { blocks } = read('a\n\n______\n\n___\n\n---\n');
  assert.deepEqual(blocks.map((one) => [one.type, one.write]), [['para', undefined], ['rule', true], ['rule', true], ['rule', false]]);
});

test('what is not known is reported with its line', () => {
  assert.match(read('a\n\nTitle\n===\n').complaints[0], /^4: /);
  assert.match(read('```c\nint a;').complaints[0], /^1: .*never closed/);
});
