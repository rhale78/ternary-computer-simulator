import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { ALL, DATAPATH } from '../layout/fixtures';
import { tritRoots } from '../layout/netlist';
import type { Outline } from '../layout/types';
import { Kit } from './library';
import { Part } from './part';
import { NetTrace } from './trace';

const box: Outline = { w: 1, h: 1, pins: [] };

/** The parts of a cell without any drawing: tracing only needs the wiring. */
function kitOf(cell: CellDto): Kit {
  const kit = new Kit(cell, box);
  if (cell.kind === 'module') {
    kit.children = cell.instances!.map((i) => kitOf(ALL.find((c) => c.name === i.cell)!));
    kit.roots = tritRoots(cell) as Int32Array<ArrayBuffer>;
  }
  return kit;
}

const root = new Part(null, 0, kitOf(DATAPATH), null);
const child = (part: Part, name: string): Part => part.child(part.kit.cell.instances!.findIndex((i) => i.name === name));
const trits = (part: Part, net: string): number[] => {
  const { offset, width } = part.kit.cell.nets!.find((n) => n.name === net)!;
  return Array.from({ length: width }, (_, i) => offset + i);
};

describe('one wire on all levels', () => {
  it('climbs out through the pins to where the wire belongs', () => {
    const adder = child(root, 'adder');
    const third = child(adder, 'fa3');
    const trace = NetTrace.from(third, trits(third, 'A'));
    expect(trace.owner).toBe(root);
    expect(root.kit.cell.nets![trace.net]!.id).toBe(trace.net);
    expect(trits(root, root.kit.cell.nets![trace.net]!.name)).toContain([...trace.trits][0]);
    // Input A of the adder is the accumulator, and its full adder number 3 takes trit 3.
    const accumulator = trits(root, 'accumulator');
    expect([...trace.trits]).toEqual([root.kit.roots[accumulator[3]!]]);
  });

  it('comes down again into every part that the wire enters', () => {
    const accumulator = trits(root, 'accumulator');
    const trace = NetTrace.from(root, [accumulator[3]!]);
    const adder = child(root, 'adder');
    expect(trace.inside(child(adder, 'fa3'))).not.toBeNull();
    expect(trace.inside(child(adder, 'fa4'))).toBeNull();
    const register = child(root, 'register');
    expect([...trace.inside(register)!]).toEqual([register.kit.roots[trits(register, 'Q')[3]!]]);
  });

  it('stays inside when no pin carries it', () => {
    const adder = child(root, 'adder');
    const second = child(adder, 'fa1');
    const half = second.kit.cell.instances!.find((i) => i.name === 'half')!.connections['Y']![0]!;
    const trace = NetTrace.from(second, [second.kit.cell.nets![half[0]]!.offset]);
    expect(trace.owner).toBe(second);
    expect(trace.inside(adder)).toBeNull();
  });
});
