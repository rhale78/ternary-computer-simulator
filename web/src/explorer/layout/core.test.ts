import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { checkConnections, checkGeometry, crossings, looksJoined, runsTogether, shareTrits } from './check';
import { arrangeCore } from './core';
import { drawnAhead } from './drawn';
import fixture from './core.fixture.json';
import gate from './gate.fixture.json';
import { ALL, byName, CORE } from './fixtures';
import { frame } from './frame';
import { Planner } from './planner';
import type { Outline } from './types';
import ELK from 'elkjs/lib/elk.bundled.js';

const cell = fixture.core as unknown as CellDto;
/** Boxes of the parts as the planner makes them; working them out here would take a minute. */
const outlines = new Map(Object.entries(fixture.outlines as unknown as Record<string, Outline>));
/** What the page shows for the delivered processor. */
const { inside } = frame(cell, (await drawnAhead(cell, outlines))!);
const at = (name: string) => inside.nodes[cell.instances!.findIndex((i) => i.name === name)]!;

describe('the floor plan of the processor core', () => {
  it('has a place for every part and leads every wire from pin to pin', () => {
    expect(inside.nodes).toHaveLength(cell.instances!.length);
    expect(checkGeometry(cell, inside)).toEqual([]);
  });

  it('connects exactly the pins that the netlist connects, also through the bundles', () => {
    expect(checkConnections(cell, inside)).toEqual([]);
  });

  it('puts the stages from left to right, control above and registers below them', () => {
    const stages = ['fetch', 'fetchDecode', 'decode', 'decodeExecute', 'execute', 'executeMemory', 'memory', 'memoryWriteback', 'writeback'].map(at);
    stages.slice(1).forEach((node, i) => expect(node.x).toBeGreaterThan(stages[i]!.x + stages[i]!.w));
    for (const above of ['control', 'hazards']) {
      expect(at(above).y + at(above).h).toBeLessThan(Math.min(...stages.map((n) => n.y)));
    }
    for (const below of ['registers', 'special']) {
      expect(at(below).y).toBeGreaterThan(Math.max(...stages.map((n) => n.y + n.h)));
    }
  });

  it('uses the area of its box', () => {
    const right = Math.max(...inside.nodes.map((n) => n.x + n.w));
    const bottom = Math.max(...inside.nodes.map((n) => n.y + n.h));
    expect(right / inside.w).toBeGreaterThan(0.85);
    expect((bottom - Math.min(...inside.nodes.map((n) => n.y))) / inside.h).toBeGreaterThan(0.7);
  });

  it('gathers parallel control wires in named bundles', () => {
    const names = new Set(inside.wires.flatMap((w) => (w.bundle ? [w.bundle] : [])));
    expect(names).toEqual(new Set(['decoded control', 'control of execute', 'forwarding', 'fetch control', 'memory control', 'pipeline status']));
    for (const wire of inside.wires.filter((w) => w.bundle)) {
      expect(wire.trits.length).toBeGreaterThan(2);
    }
  });

  it('lets no two nets share a line, measured without the checker', () => {
    const pieces = inside.wires.flatMap((wire, i) => {
      const p = wire.points;
      return Array.from({ length: p.length / 2 - 1 }, (_, k) => {
        const flat = Math.abs(p[2 * k + 1]! - p[2 * k + 3]!) < 0.01;
        const [a, b] = flat ? [p[2 * k]!, p[2 * k + 2]!] : [p[2 * k + 1]!, p[2 * k + 3]!];
        return { i, flat, line: flat ? p[2 * k + 1]! : p[2 * k]!, from: Math.min(a, b), to: Math.max(a, b) };
      });
    });
    let shared = 0;
    pieces.forEach((a, n) => {
      for (const b of pieces.slice(n + 1)) {
        if (a.flat === b.flat && Math.abs(a.line - b.line) < 2 && inside.wires[a.i]!.net !== inside.wires[b.i]!.net && !shareTrits(inside.wires[a.i]!, inside.wires[b.i]!)) {
          shared += Math.max(0, Math.min(a.to, b.to) - Math.max(a.from, b.from));
        }
      }
    });
    expect(shared).toBe(0);
  });

  it('never lets wires that are not connected lie on each other or touch', () => {
    expect(runsTogether(cell, inside)).toEqual([]);
    expect(looksJoined(cell, inside)).toEqual([]);
  });

  // The boxes change a little with every switch in Hardware, and the drawing must not depend on luck.
  it.each([0.96, 0.98, 1.03])('keeps the wires apart when the parts are %s times as wide', (factor) => {
    const others = new Map([...outlines].map(([name, o]) => [name, { ...o, w: o.w * factor, pins: o.pins.map((p) => ({ ...p, x: p.x * factor })) }]));
    const drawn = frame(cell, arrangeCore(cell, others)!).inside;
    expect(runsTogether(cell, drawn)).toEqual([]);
    expect(looksJoined(cell, drawn)).toEqual([]);
    expect(checkGeometry(cell, drawn)).toEqual([]);
    expect(checkConnections(cell, drawn)).toEqual([]);
  }, 30_000);

  it('has far fewer crossings than a drawing that has to be ready in a moment', () => {
    const quick = crossings(frame(cell, arrangeCore(cell, outlines)!).inside);
    // 2026-12-26: was 1650. The address translation added a part with more than thirty pins and eight gates around it.
    // 2027-01-01: was 2500. One more gate and three more pins, because the bus is lent while the pipeline works: 2536.
    expect(crossings(inside)).toBeLessThan(2600);
    expect(crossings(inside)).toBeLessThan(quick * 0.9);
  }, 30_000);

  it('is only taken from the shelf for exactly this processor', async () => {
    const [name, outline] = [...outlines][0]!;
    expect(await drawnAhead(cell, new Map([...outlines, [name, { ...outline, w: outline.w + 1 }]]))).toBeNull();
    const instances = cell.instances!.map((i, n) => (n === 3 ? { ...i, connections: cell.instances![4]!.connections } : i));
    expect(await drawnAhead({ ...cell, instances }, outlines)).toBeNull();
    expect(await drawnAhead(CORE, outlines)).toBeNull();
  });

  it('leaves a module with other parts to the general layout', () => {
    expect(arrangeCore(CORE, new Map())).toBeNull();
  });
});

describe('every drawing', () => {
  for (const module of ALL.filter((c) => c.kind === 'module')) {
    it(`connects the pins of ${module.name} as its netlist does`, async () => {
      const drawn = (await new Planner(byName, new ELK()).layout(module.name)).inside!;
      expect(checkConnections(module, drawn)).toEqual([]);
    });

    it(`keeps the wires of ${module.name} apart`, async () => {
      const drawn = (await new Planner(byName, new ELK()).layout(module.name)).inside!;
      expect(runsTogether(module, drawn)).toEqual([]);
      expect(looksJoined(module, drawn)).toEqual([]);
    });
  }
});

describe('a module with many pins on one side', () => {
  it('keeps all its wires apart, also where they come in', async () => {
    const cells = gate as unknown as Record<string, CellDto>;
    const drawn = (await new Planner(async (name) => cells[name]!, new ELK()).layout('InterruptGate')).inside!;
    expect(runsTogether(cells['InterruptGate']!, drawn)).toEqual([]);
  });
});
