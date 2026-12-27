import { describe, expect, it } from 'vitest';
import type { TransistorDto } from '../../net/protocol';
import drawings from '../fixtures/transistors.json';
import { changesOf, momentAt, simulate, voltsOf, type Change } from './analog';

const drawing = (name: string): TransistorDto => (drawings as unknown as Record<string, TransistorDto>)[name]!;
const node = (cell: TransistorDto, name: string): number => cell.nodes.find((other) => other.name === name)!.id;
const step = (pins: Record<string, number>, pin: string, to: number, more: Partial<Change> = {}): Change => ({ pins, pin, to, rampPs: 200, readers: 1, ...more });

const BINARY: Readonly<Record<string, string[]>> = { MUX2: ['S'], NAND2: ['A', 'B'] };

describe('voltages inside a gate', () => {
  it.each(['STI', 'SUM', 'MUX3', 'MUX2', 'NAND2'])('of %s end at the levels the server lists, for every change of one input', (name) => {
    const cell = drawing(name);
    const output = cell.nodes.find((other) => other.kind === 'output')!.id;
    let count = 0;
    for (const change of changesOf(cell, BINARY[name])) {
      const trace = simulate(cell, { ...change, rampPs: 200, readers: 1 });
      const goal = cell.states.find((state) => cell.nodes.every((n) => n.kind !== 'input' || state.levels[n.id] === (n.name === change.pin ? change.to : change.pins[n.name])))!;
      expect(trace.volts.at(-1)![output], `${name} ${JSON.stringify(change)}`).toBeCloseTo(voltsOf(goal.levels[output]!), 1);
      count++;
    }
    expect(count).toBeGreaterThan(0);
  });

  const slowest = (name: string): number => {
    const cell = drawing(name);
    return Math.max(...changesOf(cell, BINARY[name]).map((change) => simulate(cell, { ...change, rampPs: 1, readers: 1 }).delayPs ?? 0));
  };
  // The delays of docs/hardware/gates.md, at one reader and for the slowest input.
  it.each([['STI', 842], ['MUX3', 1936], ['MUX2', 879], ['NAND2', 970], ['SUM', 4087]])('of %s need no longer than the timing model says', (name, table) => {
    expect(slowest(name)).toBeGreaterThan(table * 0.25);
    expect(slowest(name)).toBeLessThan(table);
  });

  it('change more slowly with more to charge', () => {
    const cell = drawing('STI');
    const one = simulate(cell, step({ A: 0 }, 'A', 2));
    const many = simulate(cell, step({ A: 0 }, 'A', 2, { readers: 16 }));
    expect(many.delayPs!).toBeGreaterThan(one.delayPs! * 5);
    expect(many.edgePs!).toBeGreaterThan(one.edgePs! * 5);
    expect(many.heatFj).toBeGreaterThan(one.heatFj * 5);
  });

  it('do not depend on the size of the steps in time', () => {
    const cell = drawing('SUM');
    const rough = simulate(cell, step({ A: 0, B: 1 }, 'A', 1));
    const fine = simulate(cell, step({ A: 0, B: 1 }, 'A', 1), 0.5);
    expect(rough.delayPs! / fine.delayPs!).toBeCloseTo(1, 1);
    expect(rough.heatFj / fine.heatFj).toBeCloseTo(1, 1);
  });

  it('turn the energy of the load into heat, half of C times V squared', () => {
    // 16 readers are 480 fF, moved by 10 V: 24,000 fJ, and the nodes inside add a little.
    const { heatFj } = simulate(drawing('STI'), step({ A: 0 }, 'A', 2, { readers: 16, rampPs: 1 }));
    expect(heatFj).toBeGreaterThan(24000);
    expect(heatFj).toBeLessThan(24000 * 1.25);
  });

  it('have no delay to tell when the output stays', () => {
    const trace = simulate(drawing('NAND2'), step({ A: 0, B: 0 }, 'A', 2));
    expect(trace.delayPs).toBeNull();
    expect(trace.edgePs).toBeNull();
  });

  it('are shown in the drawing as the nearest levels, with the channels that conduct', () => {
    const cell = drawing('STI');
    const trace = simulate(cell, step({ A: 0 }, 'A', 2));
    const [first, last] = [momentAt(cell, trace, 0), momentAt(cell, trace, trace.times.length - 1)];
    const state = (a: number) => cell.states.find((s) => s.levels[node(cell, 'A')] === a)!;
    const shown = (moment: Uint8Array) => cell.devices.filter((d) => moment[cell.nodes.length + d.id] === 1).map((d) => d.id);
    expect(first[node(cell, 'Y')]).toBe(2);
    expect(last[node(cell, 'Y')]).toBe(0);
    expect(shown(first)).toEqual(state(0).on);
    expect(shown(last)).toEqual(state(2).on);
  });
});
