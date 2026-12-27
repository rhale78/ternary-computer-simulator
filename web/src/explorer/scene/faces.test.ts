import { describe, expect, it } from 'vitest';
import type { CellDto, PortDto } from '../../net/protocol';
import { DATAPATH, DFF_9, MUX2, MUX2_9, MUX3, MUX3_18, SUM } from '../layout/fixtures';
import { chosenInput, selectorOf, storedPorts } from './faces';

const port = (name: string, direction: PortDto['direction'], width: number): PortDto => ({ name, direction, width, role: 'data', binary: false });

describe('a selector', () => {
  it('is a gate or a row of equal gates with a common select', () => {
    expect(selectorOf(MUX3)).toEqual({ select: 'S', inputs: ['N', 'Z', 'P'], output: 'Y' });
    expect(selectorOf(MUX3_18)).toEqual({ select: 'S', inputs: ['N', 'Z', 'P'], output: 'Y' });
    expect(selectorOf(MUX2_9)).toEqual({ select: 'S', inputs: ['A', 'B'], output: 'Y' });
    expect(selectorOf(SUM)).toBeNull();
    expect(selectorOf(DATAPATH)).toBeNull();
  });

  it('connects the input that its level asks for', () => {
    const three = selectorOf(MUX3)!;
    expect([0, 1, 2, 3].map((level) => chosenInput(three, level))).toEqual(['N', 'Z', 'P', null]);
    const two = selectorOf(MUX2)!;
    expect([0, 1, 2, 4].map((level) => chosenInput(two, level))).toEqual(['A', null, 'B', null]);
  });

  it('agrees with the truth table that the server sends for the gates', () => {
    // First input counts fastest: S, then the data inputs.
    const table = [0, 1, 0, 1, 1, 0, 2, 1, 0, 0, 1, 1, 1, 1, 1, 2, 1, 1, 0, 1, 2, 1, 1, 2, 2, 1, 2];
    const two = selectorOf(MUX2)!;
    table.forEach((out, row) => {
      const levels: Record<string, number> = { S: row % 3, A: Math.floor(row / 3) % 3, B: Math.floor(row / 9) };
      const input = chosenInput(two, levels['S']!);
      if (input) {
        expect(out).toBe(levels[input]);
      }
    });
  });
});

describe('what a register holds', () => {
  it('is its output Q', () => {
    expect(storedPorts(DFF_9)).toEqual(['Q']);
  });

  it('is every wide field of a register between two stages', () => {
    const cell = {
      ...DFF_9,
      name: 'FetchDecodeRegister',
      vectorOf: undefined,
      ports: [port('LOAD', 'in', 1), port('CLK', 'in', 1), port('NEXT_PC', 'in', 18), port('PC', 'out', 18), port('NEXT_VALID', 'in', 1), port('VALID', 'out', 1)],
    } as CellDto;
    expect(storedPorts(cell)).toEqual(['PC']);
  });

  it('is nothing for a part that only computes', () => {
    expect(storedPorts(MUX3_18)).toEqual([]);
    expect(storedPorts(DATAPATH)).toEqual([]);
  });
});
