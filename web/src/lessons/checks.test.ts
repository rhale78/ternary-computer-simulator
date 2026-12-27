import { describe, expect, it } from 'vitest';
import { isDone, type Moment } from './checks';

const features = { pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true, waitStates: 2, fastAdder: false, largeCache: false };

const calm: Moment = {
  clockHz: 5_000_000,
  running: true,
  cycles: 100,
  instructions: 50,
  features,
  circuitPath: '',
  circuitChosen: '',
  circuitAt: null,
  views: ['lessons', 'screen'],
  screen: 'C:\\>',
  programs: [],
  solved: false,
  bare: null,
  halted: false,
  outside: [],
};
const now = (change: Partial<Moment>): Moment => ({ ...calm, ...change });

describe('noticing that a task is done', () => {
  it('reads the screen without regard to case', () => {
    expect(isDone({ when: 'screen', shows: 'hello from' }, calm, calm)).toBe(false);
    expect(isDone({ when: 'screen', shows: 'hello from' }, now({ screen: 'x\nHello from a computer' }), calm)).toBe(true);
  });

  it('sees which program has the machine to itself, and whether it is over', () => {
    const add = now({ bare: 'ADD.ASM', running: false });
    expect(isDone({ when: 'bare', sample: 'ADD.ASM' }, calm, calm)).toBe(false);
    expect(isDone({ when: 'bare', sample: 'ADD.ASM' }, add, calm)).toBe(true);
    expect(isDone({ when: 'bare', sample: 'SUM.ASM' }, add, calm)).toBe(false);
    expect(isDone({ when: 'bare', sample: 'ADD.ASM', ended: true }, add, calm)).toBe(false);
    expect(isDone({ when: 'bare', sample: 'ADD.ASM', ended: true }, { ...add, halted: true }, calm)).toBe(true);
    // TernDOS halts the processor whenever it has nothing to do.
    expect(isDone({ when: 'bare', sample: null }, add, add)).toBe(false);
    expect(isDone({ when: 'bare', sample: null }, now({ halted: true }), add)).toBe(true);
  });

  it('sees where the switches at the pins stand', () => {
    const check = { when: 'pin', pin: 9, outside: -1 } as const;
    const pins = (level: 1 | 0 | -1 | null) => now({ outside: Array.from({ length: 21 }, (_, i) => (i === 9 ? level : null)) });
    expect(isDone(check, calm, calm)).toBe(false);
    expect([1, 0, -1, null].map((level) => isDone(check, pins(level as 1 | 0 | -1 | null), calm))).toEqual([false, false, true, false]);
  });

  it('accepts a part of the circuit and everything inside it', () => {
    const check = { when: 'circuit', path: 'u1/core/execute/alu' } as const;
    expect(isDone(check, now({ circuitPath: 'u1/core/execute' }), calm)).toBe(false);
    expect(isDone(check, now({ circuitPath: 'u1/core/execute/alu' }), calm)).toBe(true);
    expect(isDone(check, now({ circuitPath: 'u1/core/execute/alu/adder/fa0' }), calm)).toBe(true);
    expect(isDone(check, now({ circuitPath: 'u1/core/execute/alu_op' }), calm)).toBe(false);
    const either = { when: 'circuit', path: 'adder/block0/fa0', simple: 'adder/fa0' } as const;
    expect(isDone(either, now({ circuitPath: 'adder/fa0' }), calm)).toBe(true);
    expect(isDone(either, now({ circuitPath: 'adder/block0/fa0/sum' }), calm)).toBe(true);
    expect(isDone(either, now({ circuitPath: 'adder/fa1' }), calm)).toBe(false);
  });

  it('waits for a deeper part that only the board with every gate has', () => {
    const check = { when: 'circuit', path: 'u4', deeper: 'one_cell', inside: true } as const;
    expect(isDone(check, now({ circuitAt: 'u4' }), calm)).toBe(false);
    expect(isDone(check, now({ circuitAt: 'u4/cells' }), calm)).toBe(false);
    expect(isDone(check, now({ circuitAt: 'u4/one_cell' }), calm)).toBe(true);
    expect(isDone({ when: 'circuit', path: 'u4', deeper: 'select' }, now({ circuitChosen: 'u4/select/lines' }), calm)).toBe(true);
  });

  it('accepts a part that was found with a click, while the view stays outside it', () => {
    const check = { when: 'circuit', path: 'u19' } as const;
    expect(isDone(check, now({ circuitAt: '', circuitChosen: 'u19' }), calm)).toBe(true);
    expect(isDone(check, now({ circuitAt: '', circuitChosen: 'u1' }), calm)).toBe(false);
  });

  it('can ask for the inside of a part, a gate or a block, whoever led the view there', () => {
    for (const path of ['u2/oscillator/amplifier', 'u19/master']) {
      const check = { when: 'circuit', path, inside: true } as const;
      expect(isDone(check, now({ circuitPath: path, circuitChosen: path, circuitAt: '' }), calm)).toBe(false);
      expect(isDone(check, now({ circuitPath: path, circuitAt: null }), calm)).toBe(false);
      expect(isDone(check, now({ circuitAt: path }), calm)).toBe(true);
      expect(isDone(check, now({ circuitAt: `${path}/deeper` }), calm)).toBe(true);
    }
  });

  it('compares the clock; 0 means as fast as possible', () => {
    expect(isDone({ when: 'clock', atMost: 10 }, calm, calm)).toBe(false);
    expect(isDone({ when: 'clock', atMost: 10 }, now({ clockHz: 10 }), calm)).toBe(true);
    expect(isDone({ when: 'clock', atMost: 10 }, now({ clockHz: 0 }), calm)).toBe(false);
  });

  it('counts steps from the moment the task was shown, while the machine stands still', () => {
    const check = { when: 'stepped', count: 'instructions', times: 3 } as const;
    expect(isDone(check, now({ running: false, instructions: 52 }), calm)).toBe(false);
    expect(isDone(check, now({ running: true, instructions: 900 }), calm)).toBe(false);
    expect(isDone(check, now({ running: false, instructions: 53 }), calm)).toBe(true);
  });

  it('knows features, programs, views and solved puzzles', () => {
    expect(isDone({ when: 'feature', name: 'pipeline', is: false }, calm, calm)).toBe(false);
    expect(isDone({ when: 'feature', name: 'pipeline', is: false }, now({ features: { ...features, pipeline: false } }), calm)).toBe(true);
    expect(isDone({ when: 'program', name: 'LOCKS' }, now({ programs: ['locks'] }), calm)).toBe(true);
    expect(isDone({ when: 'program', name: 'LOCKS' }, calm, calm)).toBe(false);
    expect(isDone({ when: 'view', view: 'system' }, now({ views: ['lessons', 'system'] }), calm)).toBe(true);
    expect(isDone({ when: 'solved' }, now({ solved: true }), calm)).toBe(true);
    expect(isDone({ when: 'paused' }, now({ running: false }), calm)).toBe(true);
  });
});
