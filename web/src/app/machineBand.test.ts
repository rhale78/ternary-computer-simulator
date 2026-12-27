import { expect, it } from 'vitest';
import type { CpuBlock } from '../net/protocol';
import { carryWords, changedRegister, isCalm, resultWords } from './machineBand';

const registers: CpuBlock['registers'] = { A: 1, B: 2, C: 3, D: 4, E: 5, X: 6, Y: 7, FP: 8, SP: 9 };

it('finds the register that a step changed, the one with data before the pointers', () => {
  expect(changedRegister(registers, { ...registers, X: 60 })).toBe('X');
  expect(changedRegister(registers, { ...registers, B: 0, X: 60 })).toBe('B');
  expect(changedRegister(registers, { ...registers, SP: 6 })).toBe('SP');
  expect(changedRegister(registers, { ...registers })).toBeNull();
});

it('follows the changes only while they can be followed with the eye', () => {
  expect(isCalm({ running: false, clockHz: 5e6 })).toBe(true);
  expect(isCalm({ running: true, clockHz: 1 })).toBe(true);
  expect(isCalm({ running: true, clockHz: 10 })).toBe(false);
  // 0 means as fast as possible.
  expect(isCalm({ running: true, clockHz: 0 })).toBe(false);
});

it('says the flags in words', () => {
  expect([-1, 0, 1].map((trit) => resultWords(trit as -1 | 0 | 1))).toEqual(['negative', 'zero', 'positive']);
  expect([-1, 0, 1].map((trit) => carryWords(trit as -1 | 0 | 1))).toEqual(['-1', 'none', '+1']);
});
