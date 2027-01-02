import ELK from 'elkjs/lib/elk.bundled.js';
import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { ALL, byName, CORE, DATAPATH, FULL_ADDER, MUX3_18, RIPPLE9 } from './fixtures';
import { checkGeometry } from './check';
import { isCommutative } from './outline';
import { Planner } from './planner';
import type { Pin } from './types';

const near = (a: number[], b: number[]): boolean => Math.abs(a[0]! - b[0]!) < 0.01 && Math.abs(a[1]! - b[1]!) < 0.01;
const planner = () => new Planner(byName, new ELK());

describe('layout of a module', () => {
  for (const cell of ALL.filter((c) => c.kind === 'module')) {
    it(`places ${cell.name} without overlaps and ends every wire on its pins`, async () => {
      const { inside } = await planner().layout(cell.name);
      expect(inside).not.toBeNull();
      expect(checkGeometry(cell, inside!)).toEqual([]);
      expect(inside!.nodes).toHaveLength(cell.instances!.length);
    });

    it(`leads the wires of ${cell.name} to exactly where each part has its pins`, async () => {
      const p = planner();
      const { inside } = await p.layout(cell.name);
      for (const node of inside!.nodes) {
        const child = await byName(cell.instances![node.instance]!.cell);
        const { outline } = await p.layout(child.name);
        const scale = node.w / outline.w;
        expect(node.h / outline.h).toBeCloseTo(scale, 6);
        const places = (pins: Pin[], k: number): string[] => pins.map((pin) => `${isCommutative(child) ? pin.side : pin.port} ${(pin.x * k).toFixed(1)}`).sort();
        expect(places(node.pins, 1)).toEqual(places(outline.pins, scale));
        for (const pin of node.pins) {
          const nearest = outline.pins.filter((o) => isCommutative(child) || o.port === pin.port).map((o) => Math.hypot(o.x * scale - pin.x, o.y * scale - pin.y));
          expect(Math.min(...nearest)).toBeLessThan(0.02);
        }
      }
    });
  }

  it('gives a box the shape of its inside, with the pins at the same places', async () => {
    const { inside, outline } = await planner().layout(DATAPATH.name);
    const scale = outline.w / inside!.w;
    expect(outline.h / inside!.h).toBeCloseTo(scale, 6);
    for (const pin of outline.pins) {
      const port = inside!.ports.find((p) => p.port === pin.port)!;
      expect(port.x * scale).toBeCloseTo(pin.x, 6);
      expect(port.y * scale).toBeCloseTo(pin.y, 6);
      expect(port.side).toBe(pin.side);
    }
  });

  it('puts inputs west, outputs east, control north and the clock south', async () => {
    const { outline } = await planner().layout(DATAPATH.name);
    const side = Object.fromEntries(outline.pins.map((p) => [p.port, p.side]));
    expect(side).toEqual({ IN: 'W', PICK: 'N', LOAD: 'N', DRIVE: 'N', CLK: 'S', BUS: 'E', SIGN: 'E', SWAPPED: 'E' });
  });

  it('keeps pins of one side at least ten units apart', async () => {
    for (const name of [DATAPATH.name, RIPPLE9.name, FULL_ADDER.name]) {
      const { outline } = await planner().layout(name);
      for (const side of ['W', 'E', 'N', 'S']) {
        const along = outline.pins.filter((p) => p.side === side).map((p) => (side === 'W' || side === 'E' ? p.y : p.x));
        along.sort((a, b) => a - b);
        along.slice(1).forEach((value, i) => expect(value - along[i]!).toBeGreaterThanOrEqual(10));
      }
    }
  });

  it('draws a repeated cell as a grid of equal parts', async () => {
    const { inside } = await planner().layout(MUX3_18.name);
    expect(new Set(inside!.nodes.map((n) => n.x)).size).toBeGreaterThan(1);
    expect(new Set(inside!.nodes.map((n) => `${n.w}x${n.h}`)).size).toBe(1);
  });

  it('folds a chain into rows, each carry going straight to the next adder', async () => {
    const { inside } = await planner().layout(RIPPLE9.name);
    const { nodes, wires } = inside!;
    expect(new Set(nodes.map((n) => n.y)).size).toBe(3);
    expect(nodes.map((n) => Math.round(n.x))).toEqual([0, 1, 2, 3, 4, 5, 6, 7, 8].map((i) => Math.round(nodes[i % 3]!.x)));
    const at = (i: number, port: string): [number, number] => {
      const pin = nodes[i]!.pins.find((p) => p.port === port)!;
      return [nodes[i]!.x + pin.x, nodes[i]!.y + pin.y];
    };
    for (let i = 1; i < nodes.length; i++) {
      const [from, to] = [at(i - 1, 'COUT'), at(i, 'CIN')];
      const carry = wires.filter((w) => near(w.points.slice(0, 2), from) && near(w.points.slice(-2), to));
      expect(carry).toHaveLength(1);
    }
    expect(inside!.w / inside!.h).toBeGreaterThan(1);
    expect(inside!.w / inside!.h).toBeLessThan(2.6);
  });

  it('draws the pipeline from left to right, whatever runs back', async () => {
    const { inside } = await planner().layout(CORE.name);
    const x = Object.fromEntries(inside!.nodes.map((n) => [CORE.instances![n.instance]!.name, n.x]));
    const stages = ['fetch', 'fetchDecode', 'decode', 'decodeExecute', 'execute', 'executeMemory', 'memory', 'memoryWriteback', 'writeback'];
    expect([...stages].sort((a, b) => x[a]! - x[b]!)).toEqual(stages);
    // A processor with other adders or caches has another name and the same stages.
    for (const name of ['CoreFast', 'CoreSmall', 'CoreFastSmall']) {
      const fast = { ...CORE, name };
      const other = await new Planner((wanted) => (wanted === name ? Promise.resolve(fast) : byName(wanted)), new ELK()).layout(name);
      expect(other.inside!.nodes.map((n) => n.x)).toEqual(inside!.nodes.map((n) => n.x));
    }
  });

  it('enlarges the small stages, so that their names can be read when the whole processor is on screen', async () => {
    const { inside } = await planner().layout(CORE.name);
    for (const node of inside!.nodes) {
      expect(node.w).toBeGreaterThanOrEqual(300);
      for (const pin of node.pins) {
        expect(Math.min(pin.x, node.w - pin.x, pin.y, node.h - pin.y)).toBeCloseTo(0, 1);
      }
    }
  });

  it('lays out the same cell only once', async () => {
    let asked = 0;
    const counting = (name: string): Promise<CellDto> => {
      asked++;
      return byName(name);
    };
    const p = new Planner(counting, new ELK());
    await Promise.all([p.layout(RIPPLE9.name), p.layout(RIPPLE9.name), p.layout(DATAPATH.name)]);
    const first = asked;
    await p.layout(RIPPLE9.name);
    expect(asked).toBe(first);
  });
});
