import { describe, expect, it } from 'vitest';
import { route, type RouteNet, type Terminal } from './route';

const PITCH = 1.2;
const at = (x: number, y: number, side: Terminal['side'], first = 0, count = 1): Terminal => ({ x, y, side, first, count });
const net = (id: number, ...terminals: Terminal[]): RouteNet => ({ id, terminals });

type Piece = { net: number; across: number; from: number; to: number; half: number; flat: boolean };

function pieces(wires: ReturnType<typeof route>['wires']): Piece[] {
  return wires.flatMap((w) => {
    const list: Piece[] = [];
    for (let i = 2; i < w.points.length; i += 2) {
      const [x1, y1, x2, y2] = [w.points[i - 2]!, w.points[i - 1]!, w.points[i]!, w.points[i + 1]!];
      expect(x1 === x2 || y1 === y2).toBe(true);
      const flat = y1 === y2;
      list.push({ net: w.net, across: flat ? y1 : x1, from: Math.min(flat ? x1 : y1, flat ? x2 : y2), to: Math.max(flat ? x1 : y1, flat ? x2 : y2), half: (w.count * PITCH) / 2, flat });
    }
    return list;
  });
}

/** Traces of one layer must keep apart; crossing is fine, because the other direction lies on the other layer. */
function touching(wires: ReturnType<typeof route>['wires']): string[] {
  const all = pieces(wires);
  return all.flatMap((a, i) =>
    all.slice(i + 1).flatMap((b) => (a.net !== b.net && a.flat === b.flat && a.from < b.to && b.from < a.to && Math.abs(a.across - b.across) < a.half + b.half ? [`${a.net} and ${b.net} at ${a.across}`] : [])),
  );
}

describe('traces of the board', () => {
  it('leaves a pin straight and arrives straight at the other', () => {
    const { wires } = route(400, 300, PITCH, [net(1, at(40, 40, 'E'), at(200, 160, 'N'))], []);
    expect(wires).toHaveLength(1);
    const p = wires[0]!.points;
    expect(p.slice(0, 2)).toEqual([40, 40]);
    expect(p[3]).toBe(40);
    expect(p[2]).toBeGreaterThan(40);
    expect(p.slice(-2)).toEqual([200, 160]);
    expect(p.at(-4)).toBe(200);
    expect(p.at(-3)).toBeLessThan(160);
  });

  it('goes around parts', () => {
    const box = { x: 100, y: 20, w: 60, h: 120 };
    const { wires } = route(400, 300, PITCH, [net(1, at(40, 60, 'E'), at(240, 60, 'W'))], [box]);
    for (const s of pieces(wires)) {
      const through = s.flat
        ? s.across > box.y && s.across < box.y + box.h && s.from < box.x + box.w && s.to > box.x
        : s.across > box.x && s.across < box.x + box.w && s.from < box.y + box.h && s.to > box.y;
      expect(through).toBe(false);
    }
  });

  it('keeps wide buses apart and lets them cross', () => {
    const nets = [
      net(1, at(40, 60, 'E', 0, 27), at(340, 200, 'W', 0, 27)),
      net(2, at(40, 120, 'E', 0, 18), at(340, 60, 'W', 0, 18)),
      net(3, at(40, 160, 'E'), at(340, 120, 'W')),
    ];
    const { wires, failed } = route(400, 300, PITCH, nets, []);
    expect(failed).toEqual([]);
    expect(wires).toHaveLength(3);
    expect(touching(wires)).toEqual([]);
  });

  it('taps a bus at a right angle for a part that needs some of its trits', () => {
    const nets = [net(1, at(40, 60, 'E', 0, 27), at(360, 60, 'W', 0, 27), at(200, 200, 'N', 0, 9))];
    const { wires, dots } = route(400, 300, PITCH, nets, []);
    const branch = wires.find((w) => w.count === 9)!;
    expect(branch.first).toBe(0);
    const ends = [branch.points.slice(0, 2), branch.points.slice(-2)];
    expect(ends).toContainEqual([200, 200]);
    expect(ends.some(([, y]) => y === 60)).toBe(true);
    expect(dots).toHaveLength(3);
  });
});
