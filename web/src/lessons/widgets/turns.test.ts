import { describe, expect, it } from 'vitest';
import { BEGIN, mayGoOn, next, outcome, PROGRAMS, type Moment } from './turns';

/** Lets the threads go on in this order; a thread that cannot is left out. */
const play = (kind: keyof typeof PROGRAMS, order: string): Moment =>
  [...order].reduce((moment, who) => next(PROGRAMS[kind], moment, who === '1' ? 0 : 1), BEGIN);

describe('two threads that take turns', () => {
  it('count to 2 when nobody comes in between', () => {
    const end = play('counter', '111222');
    expect(end.counter).toBe(2);
    expect(outcome(PROGRAMS.counter, end)).toBe('correct');
  });

  it('lose an addition when the second one loads before the first one has stored', () => {
    const middle = play('counter', '112');
    expect(middle.registers).toEqual([1, 0]);
    expect(outcome(PROGRAMS.counter, middle)).toBe('running');
    const end = play('counter', '112221');
    expect(end.counter).toBe(1);
    expect(outcome(PROGRAMS.counter, end)).toBe('lost');
  });

  it('cannot lose one with a mutex, in whatever order they go on', () => {
    for (let bits = 0; bits < 1024; bits++) {
      const order = bits.toString(2).padStart(10, '0').replaceAll('0', '2');
      const end = play('mutex', `${order}${'12'.repeat(12)}`);
      expect(outcome(PROGRAMS.mutex, end), order).toBe('correct');
    }
  });

  it('hand a mutex to the one who waits for it', () => {
    const waiting = play('mutex', '12');
    expect(waiting.waits).toEqual([null, 'door']);
    expect(mayGoOn(PROGRAMS.mutex, waiting, 1)).toBe(false);
    expect(play('mutex', '122')).toEqual(waiting);
    const after = play('mutex', '121111');
    expect(after.waits).toEqual([null, null]);
    expect(after.holders).toEqual({ door: 1 });
    expect(after.at).toEqual([5, 1]);
  });

  it('are stuck when each has what the other one wants', () => {
    const end = play('two', '1212');
    expect(outcome(PROGRAMS.two, end)).toBe('stuck');
    expect([0, 1].some((who) => mayGoOn(PROGRAMS.two, end, who as 0 | 1))).toBe(false);
    expect(outcome(PROGRAMS.two, play('two', '11112222'))).toBe('correct');
  });
});
