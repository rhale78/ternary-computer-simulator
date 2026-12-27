import { describe, expect, it } from 'vitest';
import type { CellDto, TransistorDto } from '../../net/protocol';
import { ALL, FULL_ADDER, gate } from '../layout/fixtures';
import { leafOutline } from '../layout/outline';
import { Kit } from './library';
import { Part } from './part';
import { Schematic } from './schematic';
import sti from './sti.fixture.json';

const MINUS = 0;
const ZERO = 1;
const PLUS = 2;
const FLOATING = 3;

const partOf = (cell: CellDto): Part => new Part(null, 0, new Kit(cell, leafOutline(cell)), null);

/** Lets one wire take some levels, so many milliseconds apart, and tells after each which way it was seen to go. */
function watch(levels: number[], apart: number): number[] {
  const part = partOf(ALL[0]!);
  part.setLevels(Uint8Array.of(levels[0]!), 0);
  return levels.slice(1).map((level, i) => {
    part.setLevels(Uint8Array.of(level), (i + 1) * apart);
    return part.rose[0]!;
  });
}

it('takes no levels that were meant for another circuit', () => {
  // When the processor is built again, the server speaks of the new one while the old one is still on the screen.
  const part = partOf(FULL_ADDER);
  const trits = FULL_ADDER.nets!.reduce((sum, net) => sum + net.width, 0);
  part.setLevels(new Uint8Array(trits - 2).fill(PLUS), 0);
  expect(part.levels).toBeNull();
  part.setLevels(new Uint8Array(trits).fill(PLUS), 1);
  part.setLevels(new Uint8Array(trits + 5).fill(MINUS), 2);
  expect([...part.levels!]).toEqual(Array(trits).fill(PLUS));
});

describe('the direction in which a wire changed', () => {
  it('follows a clock of two cycles per second through its four quarters', () => {
    expect(watch([MINUS, ZERO, PLUS, ZERO, MINUS, ZERO], 125)).toEqual([1, 1, -1, -1, 1]);
  });

  it('follows data that turns with every cycle at 10 Hz', () => {
    expect(watch([MINUS, PLUS, MINUS, PLUS], 100)).toEqual([1, -1, 1]);
  });

  it('holds still while a wire changes faster than anybody can see', () => {
    expect(watch([MINUS, PLUS, MINUS, PLUS], 30)).toEqual([1, 1, 1]);
  });

  it('is none when the driver only lets go of the wire, because its charge stays', () => {
    expect(watch([PLUS, FLOATING], 1000)).toEqual([0]);
    expect(watch([FLOATING, MINUS], 1000)).toEqual([0]);
  });
});

describe('a gate whose inputs changed places in the drawing around it', () => {
  it('leads each wire to its own input all the same', () => {
    const cell = FULL_ADDER;
    const adder = new Kit(cell, { w: 100, h: 60, pins: [] });
    const sum = new Kit(ALL.find((c) => c.name === 'SUM')!, leafOutline(ALL.find((c) => c.name === 'SUM')!));
    const { w, h, pins } = sum.outline;
    const [a, b] = [pins.find((p) => p.port === 'A')!, pins.find((p) => p.port === 'B')!];
    const turned = pins.map((p) => (p === a ? { ...a, y: b.y } : p === b ? { ...b, y: a.y } : p));
    const flat = { cell: cell.name, w: 100, h: 60, ports: [], wires: [], bars: [], dots: [], labels: [] };
    adder.children = [sum, sum];
    adder.inside = { ...flat, nodes: [{ instance: 0, x: 0, y: 0, w, h, pins }, { instance: 1, x: 0, y: 0, w, h, pins: turned }] };
    // Any drawing with these two inputs will do.
    const drawing = { ...(sti as unknown as TransistorDto) };
    drawing.pins = [{ ...drawing.pins[0]!, name: 'A', y: 5 }, { ...drawing.pins[0]!, name: 'B', y: 15 }];
    sum.schematic = new Schematic(drawing, sum.outline);
    const root = new Part(null, 0, adder, null);
    const start = (index: number, port: string): number => {
      const schematic = root.child(index).schematic!;
      return (schematic.leads.find((l) => l.name === port)!.points[1]! * h) / schematic.h;
    };
    expect(root.child(0).schematic).toBe(sum.schematic);
    expect(start(0, 'A')).toBeCloseTo(a.y, 6);
    expect(start(1, 'A')).toBeCloseTo(b.y, 6);
    expect(start(1, 'B')).toBeCloseTo(a.y, 6);
    expect(root.child(1).schematic).toBe(root.child(1).schematic);
  });
});

describe('what the camera goes to when it enters a part', () => {
  it('is the drawing of the transistors, not the empty space around it', () => {
    const cell = gate('STI', 'inverter', ['A']);
    const part = partOf(cell);
    const schematic = new Schematic(sti as unknown as TransistorDto, part.kit.outline);
    part.kit.schematic = schematic;
    const { x, y, w, h } = part.innerRect({ x: 100, y: 50, w: schematic.w * 2, h: schematic.h * 2 });
    const { width, height } = schematic.drawing;
    expect(x).toBeLessThan(100 + schematic.ox * 2);
    expect(y).toBeLessThan(50 + schematic.oy * 2);
    expect(x + w).toBeGreaterThan(100 + (schematic.ox + width) * 2);
    expect(y + h).toBeGreaterThan(50 + (schematic.oy + height) * 2);
    expect(w).toBeLessThan((width + 14) * 2);
    expect(h).toBeLessThan((height + 14) * 2);
  });

  it('is the whole box of an ordinary module', () => {
    const box = { x: 1, y: 2, w: 30, h: 20 };
    expect(partOf(FULL_ADDER).innerRect(box)).toEqual(box);
  });
});

it('opens a memory cell to its transistors, but not a part that is only numbers', () => {
  const cellOf = (transistors: number): CellDto => ({ ...FULL_ADDER, name: 'SOMETHING', kind: 'macro', instances: undefined, nets: undefined, totals: { gates: 0, flops: 0, transistors } }) as unknown as CellDto;
  expect(partOf(cellOf(22)).kit.opens).toBe(true);
  expect(partOf(cellOf(0)).kit.opens).toBe(false);
});
