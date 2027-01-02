import assert from 'node:assert/strict';
import { test } from 'node:test';
import { codeHtml } from '../code.mjs';

const classes = (text, lang = 'text') => /<pre class="([^"]*)"/.exec(String(codeHtml({ lang, info: '', text })))[1].split(' ');

test('on paper a block with long lines gets smaller letters, so that a screen of 80 columns keeps its shape', () => {
  assert.deepEqual(classes('short'), ['text']);
  assert.deepEqual(classes('x'.repeat(70)), ['text']);
  assert.deepEqual(classes('x'.repeat(71)), ['text', 'c84']);
  assert.deepEqual(classes(`a\n${'x'.repeat(84)}\nb`), ['text', 'c84']);
  assert.deepEqual(classes('x'.repeat(85)), ['text', 'c100']);
  assert.deepEqual(classes('x'.repeat(101)), ['text', 'c120']);
  assert.deepEqual(classes('x'.repeat(300)), ['text', 'c120']);
  assert.deepEqual(classes(`┌${'─'.repeat(78)}┐`), ['text', 'art', 'c84']);
});

test('a listing that is longer than a page may go on to the next one', () => {
  assert.ok(!classes('a\n'.repeat(39) + 'a', 'c').includes('long'));
  assert.ok(classes('a\n'.repeat(40) + 'a', 'c').includes('long'));
});
