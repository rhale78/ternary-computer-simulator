import { describe, expect, it } from 'vitest';
import { LESSONS } from '../../lessons/content';
import type { Counters } from '../../net/protocol';
import { biggestChange, causeRows, CAUSES, GROUPS, groupCycles, perInstruction, stackPaths, type CauseId } from './causes';
import { ALL_ON, NOTHING_ON } from './compare';
import { NO_COUNTERS } from './figures';

const counted = (cycles: Partial<Record<CauseId, number>>): Counters => {
  const causes = CAUSES.map(({ id }) => cycles[id] ?? 0);
  return { ...NO_COUNTERS, causes, instructions: cycles.work ?? 0, cycles: causes.reduce((sum, value) => sum + value, 0) };
};

describe('the causes', () => {
  it('stand in the order of the server and each belong to one group', () => {
    expect(CAUSES.map(({ id }) => id)).toEqual(['work', 'instructions', 'data', 'bus', 'loadUse', 'noForwarding', 'mulDiv', 'branch', 'flush', 'trap', 'oneAtATime', 'asleep', 'lent']);
    expect(GROUPS.flatMap(({ causes }) => causes).sort()).toEqual(CAUSES.map(({ id }) => id).sort());
  });
  it('lead to a lesson step that exists', () => {
    for (const { id, lesson } of CAUSES) {
      if (lesson) {
        expect(LESSONS.find((one) => one.id === lesson.id)?.steps.map(({ title }) => title), id).toContain(lesson.step);
      }
    }
  });
  it('recommend the switch only while it is off', () => {
    const helps = (id: CauseId, features = ALL_ON): string => CAUSES.find((cause) => cause.id === id)!.helps(features);
    expect(helps('instructions', NOTHING_ON)).toMatch(/^Switch the instruction cache on/);
    expect(helps('instructions')).not.toMatch(/^Switch/);
    expect(helps('instructions')).toContain('729 trytes');
    expect(helps('instructions', { ...ALL_ON, largeCache: true })).toContain('2,187 trytes');
    expect(helps('data', NOTHING_ON)).toMatch(/^Switch the data cache on/);
    expect(helps('branch', { ...ALL_ON, prediction: false })).toMatch(/^Switch branch prediction on/);
  });
});

describe('the stack', () => {
  it('has the height of the cycles per instruction, without sleep', () => {
    const counters = counted({ work: 100, instructions: 40, bus: 10, loadUse: 20, asleep: 5000 });
    const stack = perInstruction(counters)!;
    expect(stack[GROUPS.findIndex(({ id }) => id === 'fetch')]).toBe(0.5);
    expect(stack.reduce((sum, value) => sum + value, 0)).toBeCloseTo(1.7);
    expect(perInstruction(NO_COUNTERS)).toBeNull();
  });
  it('adds up to all cycles, also when the circuit took a guess back', () => {
    expect(groupCycles(counted({ work: 10, data: 5, asleep: 7 })).reduce((sum, value) => sum + value, 0)).toBe(22);
    expect(groupCycles(counted({ work: 10, branch: -1 })).every((value) => value >= 0)).toBe(true);
  });
  it('is drawn as one column per sample, with holes where nobody measured', () => {
    // Two groups, three places, 30 wide and 20 high, the scale ends at 2.
    expect(stackPaths([[1, 1], null, [2, 0]], 3, 30, 20, 2)).toEqual(['M0 10H10V20H0ZM20 0H30V20H20Z', 'M0 0H10V9H0Z']);
  });
});

it('lists the causes that cost something, the largest first, with work on top', () => {
  const { rows, none } = causeRows(counted({ work: 50, data: 10, mulDiv: 40 }));
  expect(rows.map(({ cause, cycles, share }) => [cause.id, cycles, share])).toEqual([
    ['work', 50, 0.5],
    ['mulDiv', 40, 0.4],
    ['data', 10, 0.1],
  ]);
  expect(none.map(({ id }) => id)).toContain('branch');
});

describe('the largest change between two runs', () => {
  it('names the part that shrank or grew', () => {
    const before = counted({ work: 1000, instructions: 9000, data: 1000 });
    expect(biggestChange(before, counted({ work: 1000, instructions: 500, data: 900 }))).toBe('Waiting for instructions shrank most, from 9,000 to 500 cycles.');
    expect(biggestChange(before, counted({ work: 1000, instructions: 9000, data: 4000 }))).toBe('Waiting for data grew most, from 1,000 to 4,000 cycles.');
  });
  it('is silent when nothing moved', () => {
    const same = counted({ work: 1000, data: 100 });
    expect(biggestChange(same, same)).toBeNull();
  });
});
