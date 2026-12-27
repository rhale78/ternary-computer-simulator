// The drawings of WIN. node --test os/bin/win/art/icons.test.mjs
import test from 'node:test';
import assert from 'node:assert/strict';
import { icons } from './icons.mjs';

test('every icon is a drawing with a face, not only an outline', () => {
  const empty = Object.entries(icons).filter(([, rows]) => rows.flat().filter((colour) => colour !== null).length < 250);
  assert.deepEqual(empty.map(([name]) => name), []);
});

test('the globe of WEB has sea, land and lines inside its edge', () => {
  assert.ok(new Set(icons.web.slice(8, 24).flatMap((row) => row.slice(8, 24))).size >= 3);
});
