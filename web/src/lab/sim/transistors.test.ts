import { describe, expect, it } from 'vitest';
import type { TransistorDto } from '../../net/protocol';
import drawings from '../fixtures/transistors.json';
import { inside } from './transistors';

const drawing = (name: string): TransistorDto => (drawings as unknown as Record<string, TransistorDto>)[name]!;
const node = (cell: TransistorDto, name: string): number => cell.nodes.find((other) => other.name === name)!.id;

describe('transistors of a cell', () => {
  it.each(['STI', 'SUM', 'MUX3', 'MUX2', 'NAND2'])('of %s conduct as the server says', (name) => {
    const cell = drawing(name);
    const inputs = cell.nodes.filter((n) => n.kind === 'input');
    for (const state of cell.states) {
      const pins = Object.fromEntries(inputs.map((n) => [n.name, state.levels[n.id]!]));
      const found = [...inside(cell, pins, null, null)];
      expect(found.slice(0, cell.nodes.length)).toEqual(state.levels);
      expect(cell.devices.filter((d) => found[cell.nodes.length + d.id] === 1).map((d) => d.id)).toEqual(state.on);
    }
  });

  it('of a driver let go of the bus or drive it', () => {
    const cell = drawing('TBUF');
    const y = node(cell, 'Y');
    expect(inside(cell, { A: 2, EN: 2 }, null, null)[y]).toBe(2);
    expect(inside(cell, { A: 0, EN: 2 }, null, null)[y]).toBe(0);
    expect(inside(cell, { A: 2, EN: 0, Y: 3 }, null, null)[y]).toBe(3);
    expect(inside(cell, { A: 2, EN: 0, Y: 0 }, null, null)[y]).toBe(0);
  });

  it.each(['DFF', 'DFFERZ'])('of %s hold and pass on a trit through a clock cycle', (name) => {
    const cell = drawing(name);
    const control: Record<string, number> = name === 'DFF' ? {} : { EN: 2, RST: 0 };
    const [q, master] = [node(cell, 'Q'), node(cell, 'master')];
    let state = inside(cell, { ...control, D: 1, CLK: 0 }, { master: 0, slave: 2 }, null);
    // While the clock is at - the first latch is open and the second one keeps its trit.
    expect([state[master], state[q]]).toEqual([1, 2]);
    for (const [d, clock, first, second] of [
      [0, 0, 0, 2],
      [0, 1, 0, 2],
      [2, 1, 0, 2],
      [2, 2, 0, 0],
      [2, 1, 0, 0],
      [2, 0, 2, 0],
    ]) {
      state = inside(cell, { ...control, D: d!, CLK: clock! }, null, state);
      expect([state[master], state[q]]).toEqual([first, second]);
    }
  });

  it('of a flip-flop start from the trits it holds', () => {
    const cell = drawing('DFF');
    for (const slave of [0, 1, 2]) {
      const state = inside(cell, { D: 2, CLK: 1 }, { master: 2 - slave, slave }, null);
      expect([state[node(cell, 'master')], state[node(cell, 'Q')]]).toEqual([2 - slave, slave]);
    }
  });
});
