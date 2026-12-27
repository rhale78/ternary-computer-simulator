import { expect, it } from 'vitest';
import type { Change } from '../../net/protocol';
import { ageText, neighbour, outcomeOf, showValue } from './card';

const change = (before: number | null, after: number | null, kind: Change['kind'] = 'register'): Change => ({ kind, name: 'A', before, after, address: null, trits: 18 });

it('tells a new value from the same one written again', () => {
  expect(outcomeOf(change(41, 42))).toBe('changed');
  expect(outcomeOf(change(42, 42))).toBe('same');
  expect(outcomeOf(change(0, 0))).toBe('same');
});

it('does not guess about places whose old value nobody knows', () => {
  expect(outcomeOf(change(null, 5, 'port'))).toBe('unknown');
  expect(outcomeOf(change(null, null, 'guard'))).toBe('unknown');
});

it('shows flags as trits and numbers with their real minus sign', () => {
  expect(showValue(-1, 'flag')).toBe('-');
  expect(showValue(0, 'flag')).toBe('0');
  expect(showValue(1, 'flag')).toBe('+');
  expect(showValue(-1234567, 'register')).toBe('-1,234,567');
  expect(showValue(null, 'port')).toBe('?');
});

it('says how old an execution is', () => {
  expect(ageText(100, 100)).toBe('just now');
  expect(ageText(99, 100)).toBe('1 instruction ago');
  expect(ageText(100, 5312)).toBe('5,212 instructions ago');
  // After a step back the count of the machine is lower.
  expect(ageText(100, 98)).toBe('before the step back');
});

it('walks through the executions that are still known', () => {
  const entries = [{ id: 4 }, { id: 5 }, { id: 6 }];
  expect(neighbour(entries, null, -1)).toBe(5);
  expect(neighbour(entries, 5, -1)).toBe(4);
  expect(neighbour(entries, 4, -1)).toBeNull();
  expect(neighbour(entries, 5, 1)).toBe(6);
  expect(neighbour(entries, null, 1)).toBeNull();
  // One that has left the list meanwhile.
  expect(neighbour(entries, 1, 1)).toBe(4);
  expect(neighbour([], null, -1)).toBeNull();
});
