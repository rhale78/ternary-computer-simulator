// The page for the writers shows forms that the generator really knows, and the link checker knows the same places.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { KINDS, LEVELS, readPage } from '../forms.mjs';
import { parse } from '../markdown.mjs';

const root = join(dirname(fileURLToPath(import.meta.url)), '../../..');

test('every example of docs/simulator/book-format.md is understood without a complaint', () => {
  const text = readFileSync(join(root, 'docs/simulator/book-format.md'), 'utf8').replace(/\r/g, '');
  const examples = [...text.matchAll(/^````markdown\n([\s\S]*?)\n````$/gm)].map((match) => match[1]);
  assert.ok(examples.length >= 14, `${examples.length} examples`);
  const kinds = new Set();
  const boxes = new Set();
  for (const example of examples) {
    const complaints = [];
    const complain = (line, what) => complaints.push(`${line}: ${what}`);
    const page = readPage(parse(example.startsWith('# ') ? example : `# Example\n\n${example}`, complain), { complain, teacher: /Answer key/.test(example) });
    assert.deepEqual(complaints, [], example);
    kinds.add(page.head.kind);
    page.blocks.filter((one) => one.type === 'box').forEach((one) => boxes.add(one.kind));
  }
  Object.keys(KINDS).forEach((kind) => assert.ok(kinds.has(kind), `no example of ${kind}`));
  ['try', 'binary', 'careful', 'curious', 'teachers', 'pause'].forEach((box) => assert.ok(boxes.has(box), `no example of the box ${box}`));
  LEVELS.forEach((level) => assert.ok(text.includes(level), level));
});

test('the link checker knows the words of a glossary as places, and reads no links in code', () => {
  const folder = mkdtempSync(join(tmpdir(), 'tern-links-'));
  try {
    mkdirSync(join(folder, 'a'));
    writeFileSync(join(folder, 'glossary.md'), '# 3. Glossary\n\n**balanced ternary**: three signs.\n\n**EPC**, **EFL**: two registers.\n');
    writeFileSync(join(folder, 'a/good.md'), '# Good\n\n[one](../glossary.md#balanced-ternary) [two](../glossary.md#efl) [`three`](good.md) and `[no](nothing.md)`\n\n````markdown\n```text\n[no](nothing.md)\n```\n[no](nothing.md)\n````\n');
    const run = () => spawnSync(process.execPath, [join(root, 'tools/book-links.mjs'), folder], { encoding: 'utf8' });
    const good = run();
    assert.equal(good.stdout.trim(), '2 files, 3 links, 0 bad');
    assert.equal(good.status, 0);
    writeFileSync(join(folder, 'a/bad.md'), '# Bad\n\n**word**: not a glossary.\n\n[one](../glossary.md#nothing) [two](#word)\n');
    assert.equal(run().status, 1);
    assert.match(run().stdout, /no anchor \.\.\/glossary\.md#nothing[\s\S]*no anchor #word[\s\S]*2 bad/);
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});
