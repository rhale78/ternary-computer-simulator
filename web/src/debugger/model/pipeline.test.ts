import { describe, expect, it } from 'vitest';
import type { PipelineBlock } from '../../net/protocol';
import { film } from '../../datapath/model/film';
import { explain, followInstructions, letters, summary, withPresent } from './pipeline';

type History = PipelineBlock['history'];
const cycle = (at: number, slots: (number | null)[], event: string | null = null): History[number] => ({ cycle: at, slots, event });

describe('following instructions through the stages', () => {
  it('gives each instruction one row and moves it on every cycle', () => {
    const rows = followInstructions([cycle(1, [10, null, null, null, null]), cycle(2, [11, 10, null, null, null]), cycle(3, [12, 11, 10, null, null])]);
    expect(rows.map((row) => [row.address, letters(row)])).toEqual([
      [10, 'FDE'],
      [11, 'FD'],
      [12, 'F'],
    ]);
    expect(rows[1].from).toBe(2);
  });

  it('keeps an instruction in its stage while it waits', () => {
    const rows = followInstructions([
      cycle(1, [12, 11, 10, 9, null], 'waits for a register'),
      cycle(2, [12, 11, null, 10, 9]),
      cycle(3, [13, 12, 11, null, 10]),
    ]);
    expect(rows.map((row) => [row.address, letters(row)])).toEqual([
      [9, 'MW'],
      [10, 'EMW'],
      [11, 'DDE'],
      [12, 'FFD'],
      [13, 'F'],
    ]);
  });

  it('knows a loop of one instruction apart from a waiting one', () => {
    const rows = followInstructions([cycle(1, [5, 5, 5, 5, 5]), cycle(2, [5, 5, 5, 5, 5])]);
    expect(rows.map(letters)).toEqual(['W', 'MW', 'EM', 'DE', 'FD', 'F']);
    const waiting = followInstructions([cycle(1, [5, 5, 5, 5, 5], 'waits for memory'), cycle(2, [5, 5, 5, 5, 5])]);
    expect(waiting.map(letters)).toEqual(['WW', 'MM', 'EE', 'DD', 'FF']);
  });

  it('marks instructions of a wrong guess as thrown away', () => {
    const rows = followInstructions([cycle(1, [22, 21, 20, null, null], 'wrong guess'), cycle(2, [40, null, null, 20, null])]);
    expect(rows.map((row) => [row.address, letters(row), row.dropped])).toEqual([
      [20, 'EM', false],
      [21, 'D', true],
      [22, 'F', true],
      [40, 'F', false],
    ]);
  });

  it('starts anew where cycles are missing', () => {
    const rows = followInstructions([cycle(1, [10, null, null, null, null]), cycle(900, [11, 10, null, null, null])]);
    expect(rows.map((row) => [row.address, letters(row), row.dropped])).toEqual([
      [10, 'F', false],
      [10, 'D', false],
      [11, 'F', false],
    ]);
  });
});

const text = (address: number): string => ({ 10: 'LD A, [total]', 11: 'ADD A, 1', 20: 'JLE sort+37', 21: 'MOV B, 2', 22: 'NOP' })[address] ?? '';
const block = (history: History, more: Partial<PipelineBlock> = {}): PipelineBlock => ({ live: true, stages: [], stall: null, forwards: [], prediction: null, history, cacheUses: [], ...more });

describe('the sentence under the diagram', () => {
  it('names both instructions of a load and use', () => {
    const said = explain(block([cycle(1, [12, 11, 10, 9, null], 'waits for a register'), cycle(2, [12, 11, null, 10, 9])]), text);
    expect(said).toEqual({ cycle: 1, text: "'ADD A, 1' had to wait in decode: it needs A, and 'LD A, [total]' was still getting it from memory." });
  });

  it('says what a wrong guess cost', () => {
    const said = explain(block([cycle(5, [22, 21, 20, null, null], 'wrong guess')]), text);
    expect(said?.text).toBe("The guess for 'JLE sort+37' was wrong. 2 instructions fetched after it were thrown away, and fetching starts again at the right place.");
  });

  it('explains a forward of the present cycle first', () => {
    const now = block([cycle(1, [12, 11, 10, 9, null], 'waits for memory')], {
      stages: [
        { name: 'fetch', valid: true, address: 13, text: 'NOP', note: '' },
        { name: 'decode', valid: true, address: 12, text: 'NOP', note: '' },
        { name: 'execute', valid: true, address: 11, text: 'ADD A, 1', note: '' },
        { name: 'memory', valid: true, address: 8, text: 'MOV A, B', note: '' },
        { name: 'writeback', valid: false, address: 0, text: '', note: '' },
      ],
      forwards: [{ from: 'memory', operand: 'A', register: 'A' }],
    });
    expect(explain(now, text)?.text).toBe("'ADD A, 1' needs A, which 'MOV A, B' has only just computed. The value is passed on directly instead of waiting for the register to be written.");
    now.stages[3].text = 'LD A, [total]';
    expect(explain(now, text)?.text).toMatch(/^'ADD A, 1' needs A, which 'LD A, \[total\]' has only just loaded\. /);
  });

  it('has nothing to say when all flows', () => {
    expect(explain(block([cycle(1, [12, 11, 10, 9, null])]), text)).toBeNull();
  });
});

it('sums up the cycles on show', () => {
  const history = [cycle(1, [12, 11, 10, 9, 8]), cycle(2, [13, 12, 11, 10, 9], 'waits for memory'), cycle(3, [13, 12, 11, 10, 9]), cycle(4, [14, 13, 12, 11, 10])];
  expect(summary(history)).toEqual({ cycles: 4, finished: 3, waiting: 1 });
});

describe('the present cycle', () => {
  const stage = (name: 'fetch' | 'decode' | 'execute' | 'memory' | 'writeback', address: number | null, note = '') => ({ name, valid: address !== null, address: address ?? 0, text: address === null ? '' : text(address), note });
  const now = (more: Partial<PipelineBlock> = {}): PipelineBlock =>
    block([cycle(7, [12, 11, 10, 9, 8])], {
      stages: [stage('fetch', 13), stage('decode', 12), stage('execute', 11), stage('memory', 10), stage('writeback', 9)],
      ...more,
    });

  it('becomes the last column, so that the table ends with what the boxes above it show', () => {
    const { history } = withPresent(now(), 8);
    expect(history.map((column) => column.cycle)).toEqual([7, 8]);
    expect(history[1]).toEqual({ cycle: 8, slots: [13, 12, 11, 10, 9], event: null });
    expect(letters(followInstructions(history).find((row) => row.address === 11)!)).toBe('DE');
  });

  it('counts on from the table when the clock is not known, and stands alone after a jump', () => {
    expect(withPresent(now(), null).history.at(-1)!.cycle).toBe(8);
    expect(withPresent(now(), 5000).history.map((column) => column.cycle)).toEqual([7, 5000]);
    expect(withPresent({ ...now(), history: [] as PipelineBlock['history'] }, 41).history.map((column) => column.cycle)).toEqual([41]);
  });

  it('is left out while the stages are unknown', () => {
    const fast = { ...now(), live: false, stages: [] };
    expect(withPresent(fast, 8)).toBe(fast);
  });

  it('names what happens in the words the server uses for finished cycles', () => {
    for (const name of ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'interrupt'] as const) {
      const frames = film(name);
      for (let i = 1; i < frames.length; i++) {
        const recorded = frames[i]!.pipeline.history.at(-1);
        // A sleeping processor is not recorded cycle by cycle.
        if (recorded && frames[i]!.cycle === frames[i - 1]!.cycle + 1) {
          const before = { ...block([]), ...frames[i - 1]!.pipeline };
          expect(withPresent(before, frames[i - 1]!.cycle).history.at(-1), `${name} ${i}`).toEqual(recorded);
        }
      }
    }
  });
});
