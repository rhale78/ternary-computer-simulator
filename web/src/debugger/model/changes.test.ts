import { expect, it } from 'vitest';
import type { CpuBlock, TraceBlock } from '../../net/protocol';
import { describeChanges, trailOf } from './changes';

const cpu = (part: Partial<CpuBlock> & { A?: number }): CpuBlock => ({
  registers: { A: part.A ?? 0, B: 0, C: 0, D: 0, E: 0, X: 0, Y: 0, FP: 0, SP: 100 },
  pc: 5,
  s: 0,
  c: 0,
  i: 1,
  mode: 1,
  special: { EPC: 0, EFL: 0, IVEC: 0, CFG: 0, CYC: 7, CAUSE: 0, SCR0: 0, SCR1: 0 },
  ...part,
});
const entry = (id: number, address: number, changes: string): TraceBlock['entries'][number] => ({ id, address, text: '', line: null, changes });

it('says what an instruction did', () => {
  expect(describeChanges(cpu({ A: 41 }), cpu({ A: 42, s: 1 }))).toBe('A 41 to 42, sign 0 to +');
  expect(describeChanges(cpu({}), cpu({}))).toBe('');
});

it('shows the last visit of each address, newest first', () => {
  const trail = trailOf([entry(7, 1, 'old'), entry(8, 2, 'b'), entry(9, 1, 'new')]);
  expect([...trail]).toEqual([
    [1, { text: 'new', age: 0, id: 9 }],
    [2, { text: 'b', age: 1, id: 8 }],
  ]);
});
