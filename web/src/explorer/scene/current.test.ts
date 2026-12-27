import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { boardLayout } from '../layout/board';
import fixture from '../layout/board.fixture.json';
import { flowOf, spansFrom, type Span } from './current';
import { Kit } from './library';
import { Part } from './part';

const cells = new Map(Object.entries({ ...fixture.parts, TERN1: fixture.board } as unknown as Record<string, CellDto>));
const cell = cells.get('TERN1')!;

describe('the way of the charge from one pin to all others', () => {
  // A trunk from 0 to 100, fed at 40 from below, with one branch up at 80.
  const trunk = { points: [0, 0, 100, 0] };
  const feed = { points: [40, 50, 40, 0] };
  const branch = { points: [80, 0, 80, -30] };

  it('goes both ways where the source feeds the middle of a wire', () => {
    const spans = spansFrom([trunk, feed, branch], [], [[40, 50]]);
    expect(spans[0]).toEqual([{ from: 0.4, to: 0 }, { from: 0.4, to: 1 }]);
    expect(spans[1]).toEqual([{ from: 0, to: 1 }]);
    expect(spans[2]).toEqual([{ from: 0, to: 1 }]);
  });

  it('turns around when another pin is the source', () => {
    const spans = spansFrom([trunk, feed, branch], [], [[80, -30]]);
    expect(spans[2]).toEqual([{ from: 1, to: 0 }]);
    expect(spans[1]).toEqual([{ from: 1, to: 0 }]);
    expect(spans[0]).toEqual([{ from: 0.8, to: 0 }, { from: 0.8, to: 1 }]);
  });

  it('shows a stretch that two wires share only once, and passes through bars', () => {
    const a = { points: [0, 0, 50, 0, 50, 20] };
    const b = { points: [0, 0, 50, 0, 50, -20] };
    const behind = { points: [52, -25, 90, -25] };
    const spans = spansFrom([a, b, behind], [{ x: 50, y: -30, w: 2, h: 10 }], [[0, 0]]);
    expect(spans).toEqual([[{ from: 0, to: 2 }], [{ from: 1, to: 2 }], [{ from: 0, to: 1 }]]);
  });
});

describe('the data bus of the board', () => {
  const kit = new Kit(cell, { w: 1, h: 1, pins: [] });
  kit.inside = boardLayout(cell, cells)!.inside!;
  kit.children = cell.instances!.map((i, n) => new Kit(cells.get(i.cell)!, kit.inside!.nodes[n]!));
  kit.roots = Int32Array.from({ length: cell.nets!.reduce((sum, n) => sum + n.width, 0) }, (_, i) => i);
  const root = new Part(null, 0, kit, null);
  const bus = cell.nets!.find((n) => n.name === 'data_bus')!;
  const wires = kit.inside.wires.flatMap((w, i) => (w.net === bus.id ? [i] : []));
  const set = (values: Record<string, number>): void => {
    const levels = new Uint8Array(kit.roots.length).fill(1);
    for (const [name, level] of Object.entries(values)) {
      levels[cell.nets!.find((n) => n.name === name)!.offset] = level;
    }
    root.setLevels(levels, 0);
  };
  /** Which way the charge goes at a pin: 1 out of the part, -1 into it. */
  const atPin = (name: string): number => {
    const node = kit.inside!.nodes[cell.instances!.findIndex((i) => i.name === name)]!;
    const pin = node.pins.find((p) => p.port === 'D')!;
    const flow = flowOf(root);
    for (const i of wires) {
      const p = kit.inside!.wires[i]!.points;
      for (const [at, k] of [[0, 0], [p.length / 2 - 1, p.length - 2]] as const) {
        if (Math.hypot(p[k]! - node.x - pin.x, p[k + 1]! - node.y - pin.y) < 0.1) {
          const span = (flow[i] as Span[]).find((s) => s.from === at || s.to === at)!;
          return span.from === at ? 1 : -1;
        }
      }
    }
    throw new Error(`${name} has no wire`);
  };

  it('is driven by the CPU while it writes', () => {
    set({ read_write: 0, space: 2 });
    expect(['u1', 'u3', 'u8', 'u9', 'u14'].map(atPin)).toEqual([1, -1, -1, -1, -1]);
  });

  it('is driven by the memory controller while the CPU reads memory', () => {
    set({ read_write: 2, space: 2 });
    expect(['u1', 'u3', 'u8', 'u9', 'u14'].map(atPin)).toEqual([-1, 1, -1, -1, -1]);
  });

  it('is driven by the selected chip while the CPU reads a port', () => {
    set({ read_write: 2, space: 0, 'u2.SEL_INTERRUPTS': 0, 'u2.SEL_VIDEO': 0, 'u2.SEL_SOUND': 2 });
    expect(['u1', 'u3', 'u8', 'u9', 'u14'].map(atPin)).toEqual([-1, -1, -1, -1, 1]);
  });

  it('has every other net start at the chip that drives it', () => {
    const flow = flowOf(root);
    const node = kit.inside!.nodes[cell.instances!.findIndex((i) => i.name === 'u1')]!;
    const pin = node.pins.find((p) => p.port === 'A')!;
    const net = cell.nets!.find((n) => n.name === 'address_bus')!;
    let leaving = 0;
    kit.inside!.wires.forEach((w, i) => {
      if (w.net === net.id) {
        const near = (k: number): boolean => Math.hypot(w.points[k]! - node.x - pin.x, w.points[k + 1]! - node.y - pin.y) < 0.1;
        for (const s of flow[i]!) {
          expect(near(w.points.length - 2) && s.to === w.points.length / 2 - 1).toBe(false);
          leaving += near(0) && s.from === 0 ? 1 : 0;
        }
      }
    });
    expect(leaving).toBe(1);
  });
});
