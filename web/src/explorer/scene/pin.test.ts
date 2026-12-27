import { describe, expect, it } from 'vitest';
import type { CellDto, PortDto } from '../../net/protocol';
import type { Geometry, Pin } from '../layout/types';
import { leafOutline } from '../layout/outline';
import { pinFacts } from '../names/facts';
import { Kit } from './library';
import { Part } from './part';
import { pinAt } from './pin';

const pin = (port: string, side: Pin['side'], x: number, y: number): Pin => ({ port, side, x, y, width: 1 });
const chip = { instance: 0, x: 100, y: 100, w: 80, h: 60, pins: [pin('READY', 'E', 80, 10), pin('READ', 'E', 80, 30), pin('CLK', 'N', 40, 0)] };
const g: Geometry = { cell: 'M', w: 400, h: 300, ports: [pin('OUTSIDE', 'W', 0, 50)], bars: [], dots: [], labels: [], nodes: [chip], wires: [] };

describe('the pin under the pointer', () => {
  it('is found at its pad and on its name, beside the border of the chip', () => {
    expect(pinAt(g, 180, 110, 1.5)).toEqual({ child: 0, port: 'READY' });
    expect(pinAt(g, 165, 131, 1.5)).toEqual({ child: 0, port: 'READ' });
    expect(pinAt(g, 140, 101, 1.5)).toEqual({ child: 0, port: 'CLK' });
  });

  it('is the nearest of two', () => {
    expect(pinAt(g, 180, 119, 0.3)).toEqual({ child: 0, port: 'READY' });
    expect(pinAt(g, 180, 121, 0.3)).toEqual({ child: 0, port: 'READ' });
  });

  it('is none in the middle of the chip, on a wire far from it, and between pins', () => {
    expect(pinAt(g, 115, 130, 1.5)).toBeNull();
    expect(pinAt(g, 220, 110, 1.5)).toBeNull();
    expect(pinAt(g, 180, 150, 1.5)).toBeNull();
  });

  it('may belong to the open part itself, at the edge of its drawing', () => {
    expect(pinAt(g, 2, 51, 1.5)).toEqual({ child: -1, port: 'OUTSIDE' });
  });
});

it('finds the legs of an open chip, each with all its trits and its name', () => {
  const spread = (x: number, y: number) => ({ x, y, dx: 0, dy: 6 });
  const bond = (port: string, x: number, y: number, count: number) => ({ port, side: x === 0 ? ('W' as const) : ('E' as const), net: 0, first: 0, count, leg: spread(x, y), pad: spread(x, y), around: [], lane: 0 });
  const open: Geometry = { ...g, nodes: [], ports: [], die: { x: 100, y: 50, w: 200, h: 200, wall: 20, bonds: [bond('A', 0, 100, 9), bond('READY', 0, 160, 1), bond('RED', 400, 100, 3)] } };
  expect(pinAt(open, 10, 122, 1.5)).toEqual({ child: -1, port: 'A' });
  expect(pinAt(open, 30, 154, 1.5)).toEqual({ child: -1, port: 'READY' });
  expect(pinAt(open, 390, 94, 1.5)).toEqual({ child: -1, port: 'RED' });
  expect(pinAt(open, 200, 100, 1.5)).toBeNull();
});

describe('the card about a pin', () => {
  const ports: PortDto[] = [
    { name: 'READY', direction: 'out', width: 1, role: 'control', binary: true, doc: 'A plus ends the wait.' },
    { name: 'D', direction: 'inout', width: 9, role: 'data', binary: false, doc: 'One tryte.' },
    { name: 'NC', direction: 'in', width: 1, role: 'data', binary: false, doc: 'Free.' },
  ];
  const child = { name: 'Chip', title: 'Memory controller', summary: '', doc: '', kind: 'macro', ports, totals: { gates: 0, flops: 0, transistors: 0 } } as CellDto;
  const nets: NonNullable<CellDto['nets']> = [
    { id: 0, name: 'ready', width: 1, role: 'control', binary: true, offset: 0 },
    { id: 1, name: 'data', width: 9, role: 'data', binary: false, offset: 1 },
  ];
  const cell = {
    ...child, name: 'Top', kind: 'module', ports: [], nets, portNets: {}, aliases: [],
    instances: [{ name: 'u3', cell: 'Chip', title: 'Memory controller', kind: 'macro', connections: { READY: [[0, 0, 1]], D: [[1, 0, 9]] } }],
  } as CellDto;
  const top = new Part(null, 0, new Kit(cell, leafOutline(cell)), null);
  top.kit.children.push(new Kit(child, leafOutline(child)));
  const u3 = new Part(top, 0, top.kit.children[0]!, cell.instances![0]!);

  it('says what the pin is for, which way it goes and what it carries', () => {
    top.setLevels(new Uint8Array(10).fill(2), 0);
    expect(pinFacts(u3, 'READY', null)).toMatchObject({ name: 'ready', own: 'Pin of u3, output', about: 'A plus ends the wait.' });
    expect(pinFacts(u3, 'READY', null)!.values![0]!.facts!.signs).toBe('+');
    expect(pinFacts(u3, 'D', null)!.values![0]!).toMatchObject({ trits: 9 });
    expect(pinFacts(u3, 'D', null)!.own).toBe('Pin of u3, both ways');
  });

  it('says so when nothing is connected, and is silent about a pin without a text', () => {
    expect(pinFacts(u3, 'NC', null)).toMatchObject({ rows: [{ label: 'Driven by', text: 'nobody, it is not connected' }] });
    delete ports[2]!.doc;
    expect(pinFacts(u3, 'NC', null)).toBeNull();
  });
});
