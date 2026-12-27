// Every exam of a course has an answer key in teacher-keys/, and so has every quiz that does not show its answers itself.
// The folder is not in the repository: without it, as in the public copy, the test is skipped.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { join, resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { graded, missingKeys } from '../../teacher-keys.mjs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');

test('the courses have exams', () => {
  assert.ok(graded(root).length >= 12, `found ${graded(root).length} exams and quizzes`);
});

test('every exam and quiz has an answer key', { skip: !existsSync(join(root, 'teacher-keys')) }, () => {
  assert.deepEqual(missingKeys(root), []);
});
