import ELK from 'elkjs/lib/elk.bundled.js';
import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { ALL, byName } from '../layout/fixtures';
import { Planner } from '../layout/planner';
import type { Geometry } from '../layout/types';
import { TAG_HEIGHT, placeValues, stepOf } from '../layout/values';
import { lettersOf } from '../scene/number';
import { wholeDesign } from './design';
import { keyOfWire, namedByPorts, partsOfTag, obstacles, placeNames, PORT_NAMES_FROM, waitsForWire, type Area, type NameTag } from './place';

/** A part that fills a view of 1400 x 900, as after a double-click on it. */
const fill = (g: Geometry): number => 0.94 * Math.min(1400 / g.w, 900 / g.h);

const numbersAt = (g: Geometry, k: number): Area[] =>
  g.board
    ? []
    : placeValues(g, k, (trits) => lettersOf(trits, 'decimal')).map((tag) => {
        const [w, h] = tag.turn ? [TAG_HEIGHT / k, tag.room] : [tag.room, TAG_HEIGHT / k];
        return { x1: tag.x - w / 2, y1: tag.y - h / 2, x2: tag.x + w / 2, y2: tag.y + h / 2 };
      });

function unnamed(cell: CellDto, g: Geometry, tags: NameTag[], k: number): string[] {
  const seen = new Set(tags.map((tag) => keyOfWire(g.wires[tag.wire]!)));
  const ports = k >= PORT_NAMES_FROM ? namedByPorts(cell, g) : new Set<string>();
  const captions = new Set((g.board?.captions ?? []).map((c) => keyOfWire(g.wires[c.wire]!)));
  return [...new Set(g.wires.map(keyOfWire))].filter((key) => !seen.has(key) && !ports.has(key) && !captions.has(key));
}

/** Pairs of things that lie on each other, one of them a name. */
function collisions(cell: CellDto, g: Geometry, tags: NameTag[], numbers: Area[], k: number): string[] {
  const areas = tags.map((tag) => ({ text: tag.text, x1: (tag.x - tag.w / 2) * k, y1: (tag.y - tag.h / 2) * k, x2: (tag.x + tag.w / 2) * k, y2: (tag.y + tag.h / 2) * k }));
  const others = [...obstacles(cell, g, k), ...numbers.map((n) => ({ x1: n.x1 * k, y1: n.y1 * k, x2: n.x2 * k, y2: n.y2 * k }))];
  const hit = (a: Area, b: Area): boolean => a.x1 < b.x2 - 0.01 && b.x1 < a.x2 - 0.01 && a.y1 < b.y2 - 0.01 && b.y1 < a.y2 - 0.01;
  return areas.flatMap((a, i) => [
    ...areas.slice(i + 1).filter((b) => hit(a, b)).map((b) => `${a.text} on ${b.text}`),
    ...others.filter((b) => hit(a, b)).map((b) => `${a.text} on something at ${Math.round(b.x1)}, ${Math.round(b.y1)}`),
  ]);
}

describe('names in the drawing', () => {
  for (const cell of ALL.filter((c) => c.kind === 'module')) {
    it(`leaves no wire of ${cell.name} without one, and puts none on anything`, async () => {
      const { inside } = await new Planner(byName, new ELK()).layout(cell.name);
      const g = inside!;
      for (const k of [fill(g), fill(g) * 2, fill(g) * 0.5]) {
        const numbers = numbersAt(g, k);
        const tags = placeNames({ cell, g, k, fixed: numbers, all: true, valueLetters: 3 });
        expect(collisions(cell, g, tags, numbers, k)).toEqual([]);
        if (k >= fill(g)) {
          expect(unnamed(cell, g, tags, k)).toEqual([]);
        }
      }
    });
  }

  it('puts the name where the wire leaves its part, and again near a far end', () => {
    const cell = { name: 'M', kind: 'module', ports: [], portNets: {}, nets: [{ id: 0, name: 'next_pc', width: 1, offset: 0, role: 'data', binary: false }], instances: [] } as unknown as CellDto;
    const g: Geometry = { cell: 'M', w: 2000, h: 300, ports: [], bars: [], dots: [], labels: [], nodes: [], wires: [{ net: 0, trits: [[0, 1]], width: 1, points: [300, 150, 1900, 150] }] };
    const tags = placeNames({ cell, g, k: 1, all: true });
    expect(tags[0]).toMatchObject({ text: 'next PC', turn: false, leader: null });
    expect(tags[0]!.x).toBeLessThan(380);
    expect(tags.some((tag) => tag.x > 1800)).toBe(true);
  });

  it('does not write a name on the back of a foreign wire while there is room elsewhere', () => {
    const nets = ['unit', 'count'].map((name, id) => ({ id, name, width: 1, offset: id, role: 'data', binary: false }));
    const cell = { name: 'M', kind: 'module', ports: [], portNets: {}, nets, instances: [] } as unknown as CellDto;
    // The first wire goes down; just below its start the second one crosses it.
    const g: Geometry = {
      cell: 'M', w: 800, h: 600, ports: [], bars: [], dots: [], labels: [], nodes: [],
      wires: [{ net: 0, trits: [[0, 1]], width: 1, points: [400, 100, 400, 500] }, { net: 1, trits: [[1, 1]], width: 1, points: [100, 110, 700, 110] }],
    };
    const tag = placeNames({ cell, g, k: 1, all: true }).find((one) => one.wire === 0)!;
    const below = 110 - (tag.y + tag.h / 2);
    const above = tag.y - tag.h / 2 - 110;
    expect(Math.max(below, above), `${tag.x} ${tag.y}`).toBeGreaterThan(5);
  });

  it('does not write the name of an upright wire on top of a level one, which would take it for its own', () => {
    const nets = ['sum of adder', 'carry'].map((name, id) => ({ id, name, width: 1, offset: id, role: 'data', binary: false }));
    const cell = { name: 'M', kind: 'module', ports: [], portNets: {}, nets, instances: [] } as unknown as CellDto;
    // As behind the adder: the sum turns upwards at once, the carry crosses it and goes on to the right.
    const g: Geometry = {
      cell: 'M', w: 800, h: 600, ports: [], bars: [], dots: [], labels: [], nodes: [{ instance: 0, x: 2, y: 360, w: 98, h: 60, pins: [] }],
      wires: [{ net: 0, trits: [[0, 1]], width: 1, points: [100, 400, 110, 400, 110, 100, 300, 100] }, { net: 1, trits: [[1, 1]], width: 1, points: [100, 390, 700, 390] }],
    };
    for (const tag of placeNames({ cell, g, k: 1, all: true }).filter((one) => one.wire === 0)) {
      const above = 390 - (tag.y + tag.h / 2);
      expect(above < 0 || above > 8, `${tag.x} ${tag.y}, ${above} above the carry`).toBe(true);
    }
  });

  it('turns a name along an upright wire between two others, and draws a line to it where nothing is free', () => {
    const nets = ['first_wire', 'second_wire', 'third_wire'].map((name, id) => ({ id, name, width: 1, offset: id, role: 'data', binary: false }));
    const cell = { name: 'M', kind: 'module', ports: [], portNets: {}, nets, instances: [] } as unknown as CellDto;
    const wires = (step: number): Geometry['wires'] => nets.map((_, i) => ({ net: i, trits: [[i, 1]], width: 1, points: [400 + i * step, 100, 400 + i * step, 500] }));
    const g: Geometry = { cell: 'M', w: 800, h: 600, ports: [], bars: [], dots: [], labels: [], nodes: [], wires: wires(20) };
    expect(placeNames({ cell, g, k: 1, all: true }).find((tag) => tag.wire === 1)).toMatchObject({ turn: true, leader: null });
    const narrow = { ...g, wires: wires(6) };
    expect(placeNames({ cell, g: narrow, k: 1, all: true }).find((tag) => tag.wire === 1)!.leader).not.toBeNull();
    expect(placeNames({ cell, g: narrow, k: 1, all: false }).some((tag) => tag.wire === 1)).toBe(false);
  });
});

/** VITE_TERN_DESIGN: address of a running server. Works out every drawing, which takes some minutes. */
const source = import.meta.env['VITE_TERN_DESIGN'] as string | undefined;
describe.skipIf(!source)('names in the whole design', () => {
  it('leave no wire of any module without one when it fills the view', { timeout: 600_000 }, async () => {
    const { cells } = await wholeDesign(source!);
    const planner = new Planner((name) => Promise.resolve(cells.get(name)!), new ELK());
    const problems: string[] = [];
    let wires = 0;
    let slowest = ['', 0] as [string, number];
    for (const cell of cells.values()) {
      if (cell.kind !== 'module') {
        continue;
      }
      const g = (await planner.layout(cell.name)).inside!;
      for (const k of [stepOf(fill(g)), fill(g)]) {
        const numbers = numbersAt(g, k);
        const start = performance.now();
        const tags = placeNames({ cell, g, k, fixed: numbers, all: true, valueLetters: 3 });
        const took = performance.now() - start;
        slowest = took > slowest[1] ? [cell.name, took] : slowest;
        wires += new Set(g.wires.map(keyOfWire)).size;
        const missing = unnamed(cell, g, tags, k);
        const hits = collisions(cell, g, tags, numbers, k);
        if (missing.length + hits.length > 0) {
          problems.push(`${cell.name}: ${missing.length} without a name, ${hits.length} on something (${hits.slice(0, 2).join('; ')})`);
        }
      }
    }
    expect(problems, `of ${wires} wires; slowest ${slowest[0]} ${slowest[1].toFixed(1)} ms`).toEqual([]);
  });
});

describe('the thin line from a name to its wire', () => {
  it('goes around parts where there is another place', () => {
    // The wire is hemmed in by others; the nearest hole lies behind the box.
    const wires = Array.from({ length: 9 }, (_, i) => ({ net: i, trits: [[i, 1]] as [number, number][], width: 1, points: [2, 100 + 4 * i, 698, 100 + 4 * i] }));
    const cell = { name: 'M', kind: 'module', ports: [], portNets: {}, aliases: [], instances: [{ name: 'box', cell: 'B', connections: {} }], nets: wires.map((w) => ({ id: w.net, name: `wire_${w.net}`, width: 1, offset: w.net, role: 'data' })) } as unknown as CellDto;
    const g = { cell: 'M', w: 700, h: 400, ports: [], nodes: [{ instance: 0, x: 2, y: 78, w: 696, h: 18, pins: [] }], wires, bars: [], dots: [], labels: [] } as Geometry;
    const tags = placeNames({ cell, g, k: 1, all: true });
    const [box] = g.nodes;
    const through = tags.filter(({ leader }) => {
      const [x1, y1, x2, y2] = leader ?? [0, 0, 0, 0];
      return Array.from({ length: 101 }, (_, i) => [x1 + ((x2 - x1) * i) / 100, y1 + ((y2 - y1) * i) / 100] as const).some(([x, y]) => x > box!.x + 1 && x < box!.x + box!.w - 1 && y > box!.y + 1 && y < box!.y + box!.h - 1);
    });
    expect(tags.some((t) => t.leader)).toBe(true);
    expect(through.map((t) => t.text)).toEqual([]);
  });
});

describe('a name far from its wire', () => {
  const tag = (length: number): NameTag => ({ wire: 0, text: 'step', x: 100, y: 50, w: 60, h: 10, turn: false, size: 10, value: 0, leader: [100, 50, 100, 50 + length] });

  it('waits until its wire is pointed at, so that no long lines cover the drawing', () => {
    expect(waitsForWire(tag(80), 1, false)).toBe(true);
    expect(waitsForWire(tag(80), 1, true)).toBe(false);
  });

  it('is there at once when the line is short on the screen, or when it needs none', () => {
    expect(waitsForWire(tag(20), 1, false)).toBe(false);
    expect(waitsForWire(tag(80), 0.4, false)).toBe(false);
    expect(waitsForWire({ ...tag(80), leader: null }, 1, false)).toBe(false);
  });
});

describe('a name with the value of a narrow bus', () => {
  const tag: NameTag = { wire: 0, text: 'step', x: 100, y: 50, w: 60, h: 10, turn: false, size: 10, value: 20, leader: null };

  it('has the value behind it', () => {
    expect(partsOfTag(tag)).toEqual({ name: [90, 50], value: [120, 50] });
  });

  it('has the value above it when it is written upwards, so that the two never overlap', () => {
    expect(partsOfTag({ ...tag, w: 10, h: 60, turn: true })).toEqual({ name: [100, 60], value: [100, 30] });
  });
});
