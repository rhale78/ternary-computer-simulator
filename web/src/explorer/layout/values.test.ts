import ELK from 'elkjs/lib/elk.bundled.js';
import { describe, expect, it } from 'vitest';
import { ALL, byName, DATAPATH } from './fixtures';
import { LABEL_HEIGHT, crosses } from './check';
import { Planner } from './planner';
import type { Geometry } from './types';
import { placeValues, stepOf, TAG_HEIGHT, type Tag } from './values';

const empty: Geometry = { cell: 'M', w: 400, h: 200, ports: [], nodes: [], wires: [], bars: [], dots: [], labels: [] };
const bus = (first: number, points: number[], width = 9) => ({ net: first, trits: [[first, width]] as [number, number][], width, points });
const chars = (): number => 11;

/** The area a tag covers, in units. */
const area = (tag: Tag, k: number) => {
  const [along, across] = [tag.room, TAG_HEIGHT / k];
  const [w, h] = tag.turn ? [across, along] : [along, across];
  return { x: tag.x - w / 2, y: tag.y - h / 2, w, h };
};

describe('the number on a bus', () => {
  it('lies in the middle of the longest straight piece', () => {
    const g = { ...empty, wires: [bus(0, [0, 50, 100, 50, 100, 150, 400, 150])] };
    const [tag] = placeValues(g, 1, chars);
    expect(tag).toMatchObject({ wire: 0, y: 150, turn: false });
    expect(Math.abs(tag!.x - 250)).toBeLessThan(2);
  });

  it('moves aside for a wire that crosses', () => {
    const g = { ...empty, wires: [bus(0, [0, 100, 400, 100]), { net: 50, trits: [[50, 1]] as [number, number][], width: 1, points: [200, 0, 200, 200] }] };
    const [tag] = placeValues(g, 1, chars);
    expect(Math.abs(tag!.x - 200)).toBeGreaterThan(tag!.room / 2);
  });

  it('is left out where there is no room', () => {
    expect(placeValues({ ...empty, wires: [bus(0, [0, 50, 20, 50])] }, 1, chars)).toEqual([]);
    expect(placeValues({ ...empty, wires: [bus(0, [0, 50, 400, 50]), bus(20, [0, 55, 400, 55])] }, 1, chars)).toEqual([]);
  });

  it('is not repeated for two branches of one bus that lie side by side on the screen', () => {
    const g = { ...empty, wires: [bus(0, [0, 50, 300, 50]), bus(0, [0, 50, 100, 50, 100, 150, 300, 150])] };
    expect(placeValues(g, 1, chars)).toHaveLength(1);
  });

  it('belongs to buses wider than three trits', () => {
    expect(placeValues({ ...empty, wires: [bus(0, [0, 50, 300, 50], 3), bus(10, [0, 150, 300, 150], 1)] }, 1, chars)).toEqual([]);
  });

  it('stands beside a bus that has separated into its trits', () => {
    const [tag] = placeValues({ ...empty, wires: [bus(0, [0, 100, 400, 100])] }, 6, chars);
    expect(tag!.y).toBeLessThan(100 - 4);
  });

  it('uses one placement for a range of zoom, sized for its far end', () => {
    for (const k of [0.3, 0.77, 1, 1.9, 5]) {
      expect(stepOf(k)).toBeLessThanOrEqual(k);
      expect(k / stepOf(k)).toBeLessThan(1.3);
    }
  });

  for (const cell of ALL.filter((c) => c.kind === 'module')) {
    it(`in ${cell.name} covers no part, no other wire, no name and no other number`, async () => {
      const inside = (await new Planner(byName, new ELK()).layout(cell.name)).inside!;
      for (const k of [0.5, 1, 1.6, 3]) {
        const tags = placeValues(inside, k, chars);
        tags.forEach((tag, i) => {
          const box = area(tag, k);
          for (const wire of inside.wires) {
            const same = wire.trits.join() === inside.wires[tag.wire]!.trits.join();
            if (!same) {
              expect(crosses(wire.points, box), `${cell.name} at ${k}: tag of wire ${tag.wire}`).toBe(false);
            }
          }
          const solid = [
            ...inside.nodes,
            ...inside.bars,
            ...(k * 7.2 >= 8 ? inside.labels.map((l) => ({ x: l.x, y: l.y - LABEL_HEIGHT, w: l.room, h: LABEL_HEIGHT })) : []),
            ...tags.slice(i + 1).map((t) => area(t, k)),
          ];
          for (const b of solid) {
            expect(b.x < box.x + box.w - 0.01 && box.x < b.x + b.w - 0.01 && b.y < box.y + box.h - 0.01 && box.y < b.y + b.h - 0.01).toBe(false);
          }
        });
      }
    });
  }

  it('is found on the buses of the accumulator', async () => {
    const inside = (await new Planner(byName, new ELK()).layout(DATAPATH.name)).inside!;
    expect(placeValues(inside, 1.5, chars).length).toBeGreaterThan(2);
  });
});
