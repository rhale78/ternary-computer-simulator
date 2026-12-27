import { describe, expect, it } from 'vitest';
import { ALL, DATAPATH } from '../layout/fixtures';
import { tritRoots } from '../layout/netlist';
import { ends, levelText, mainNet, textValue } from './nets';

const cells = new Map(ALL.map((c) => [c.name, c]));
const children = DATAPATH.instances!.map((i) => cells.get(i.cell)!);
const net = (name: string) => DATAPATH.nets!.find((n) => n.name === name)!;
const roots = tritRoots(DATAPATH);
const traced = (name: string) => {
  const { offset, width } = net(name);
  return new Set(Array.from({ length: width }, (_, i) => roots[offset + i]!));
};

describe('a wire', () => {
  it('knows who drives and who reads it', () => {
    const { drivers, readers } = ends(DATAPATH, children, roots, traced('accumulator'));
    expect(drivers.map((e) => `${e.name}.${e.port}`)).toEqual(['register.Q']);
    expect(readers.map((e) => `${e.name}.${e.port}`).sort()).toEqual(['adder.A', 'choose.B', 'drive1.A', 'invert.A']);
  });

  it('counts several drivers of a shared bus and the pins of the module itself', () => {
    const { drivers, readers, ports } = ends(DATAPATH, children, roots, traced('bus'));
    expect(drivers.map((e) => e.name)).toEqual(['drive1', 'drive2']);
    expect(readers).toEqual([]);
    expect(ports.map((p) => p.name)).toEqual(['BUS']);
  });

  it('has the name of the net that holds most of it', () => {
    expect(mainNet(DATAPATH, roots, traced('accumulator')).name).toBe('accumulator');
  });
});

describe('levels as text', () => {
  it('writes the highest trit first', () => {
    // Trits 0, 1, 2 are +, 0, -.
    expect(levelText(new Uint8Array([2, 1, 0]), [0, 1, 2])).toBe('-0+');
    expect(levelText(new Uint8Array([3, 4]), [0, 1])).toBe('!~');
  });

  it('has a value only while every trit has a level', () => {
    expect(textValue('-0+')).toBe(-8);
    expect(textValue('0~+')).toBeNull();
    expect(textValue('')).toBeNull();
  });
});
