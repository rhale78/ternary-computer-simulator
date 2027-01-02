import assert from 'node:assert/strict';
import { test } from 'node:test';
import { find, numbersOf, update } from '../../numbers.mjs';
import { parse } from '../markdown.mjs';

const numbers = numbersOf({ counted: { 'board.gates': '17,500', 'board.ns': '189.1', 'u1/core/guard.flops': '634' }, measured: { 'kernel.call': { value: '200', by: 'SpeedTests' } } });

test('a number with a name is replaced, and only that', () => {
  const text = 'It has 17,349<!--=board.gates--> gates, not 17,349, and 190.0<!--=board.ns--> ns; a call takes 203<!--=kernel.call--> cycles.';
  assert.equal(update(text, numbers), 'It has 17,500<!--=board.gates--> gates, not 17,349, and 189.1<!--=board.ns--> ns; a call takes 200<!--=kernel.call--> cycles.');
});

test('twice is the same as once', () => {
  const once = update('1<!--=board.gates-->|2<!--=u1/core/guard.flops-->', numbers);
  assert.equal(once, '17,500<!--=board.gates-->|634<!--=u1/core/guard.flops-->');
  assert.equal(update(once, numbers), once);
});

test('mistakes are named', () => {
  const heard = [];
  update('a\n5<!--=board.gate-->\nmany<!--=board.gates-->', numbers, (line, what) => heard.push(`${line} ${what}`));
  assert.deepEqual(heard, ['2 there is no number with the name board.gate', '3 a name stands behind something that is no number']);
});

test('a name cannot be counted and measured', () => {
  assert.throws(() => numbersOf({ counted: { a: '1' }, measured: { a: { value: '2' } } }), /counted and measured/);
});

test('find shows numbers without a name, but not in code', () => {
  const text = 'has 17,500 gates, 17,500<!--=board.gates--> of them\n```\n17,500\n```\n`17,500` and 117,500 and 189.1 ns, 634';
  assert.deepEqual(
    find(text, numbers).map(({ line, number }) => `${line} ${number}`),
    ['1 17,500', '5 189.1'],
  );
});

test('the book does not show the names', () => {
  const blocks = JSON.stringify(parse('| a | b |\n|---|---|\n| 17,349<!--=board.gates--> gates | 2 |\n\nIt has 17,349<!--=board.gates--> gates.'));
  assert.ok(!blocks.includes('board.gates'), blocks);
  assert.ok(blocks.includes('17,349 gates'), blocks);
});
