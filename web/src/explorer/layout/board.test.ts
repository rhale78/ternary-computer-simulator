import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import fixture from './board.fixture.json';
import { boardLayout } from './board';
import { checkGeometry } from './check';
import { DATAPATH, byName } from './fixtures';
import { padOf } from './outline';

const board = fixture.board as unknown as CellDto;
const parts = new Map(Object.entries(fixture.parts as unknown as Record<string, CellDto>));
const layout = boardLayout(board, parts)!;
const inside = layout.inside!;

describe('the board', () => {
  it('has a place for every part, without overlaps, and connects every pin', () => {
    expect(inside.nodes).toHaveLength(board.instances!.length);
    inside.nodes.forEach((n, i) => expect(n.instance).toBe(i));
    expect(checkGeometry(board, inside)).toEqual([]);
  });

  it('finds a way for every trace without running over another', () => {
    const over: string[] = [];
    const list = inside.wires.flatMap((w) => {
      const pieces = [];
      for (let i = 2; i < w.points.length; i += 2) {
        const [x1, y1, x2, y2] = [w.points[i - 2]!, w.points[i - 1]!, w.points[i]!, w.points[i + 1]!];
        const flat = y1 === y2;
        pieces.push({ net: w.net, flat, across: flat ? y1 : x1, from: Math.min(flat ? x1 : y1, flat ? x2 : y2), to: Math.max(flat ? x1 : y1, flat ? x2 : y2), half: (w.width * inside.board!.pitch) / 2 });
      }
      return pieces;
    });
    list.forEach((a, i) =>
      list.slice(i + 1).forEach((b) => {
        if (a.net !== b.net && a.flat === b.flat && a.from < b.to && b.from < a.to && Math.abs(a.across - b.across) < a.half + b.half) {
          over.push(`${board.nets![a.net]!.name} over ${board.nets![b.net]!.name} at ${a.flat ? 'y' : 'x'} ${a.across}, ${a.from}..${a.to}`);
        }
      }),
    );
    expect(over).toEqual([]);
  });

  it('feeds the parts from the supply layers through vias', () => {
    const plus = board.nets!.find((n) => n.name === 'plus_5_volts')!.id;
    const pins = board.instances!.flatMap((i) => Object.values(i.connections).filter((s) => s[0]![0] === plus)).length;
    let vias = 0;
    for (let i = 0; i < inside.board!.vias.length; i += 3) {
      vias += inside.board!.vias[i] === plus ? 1 : 0;
    }
    expect(vias).toBe(pins);
  });

  it('has the legs of each chip in the order of the pads on its die, so that no bond wires cross', () => {
    const wrong = board.instances!.flatMap((instance, i) => {
      const cell = parts.get(instance.cell)!;
      if (cell.kind !== 'module') {
        return [];
      }
      const legs = [...inside.nodes[i]!.pins].sort((a, b) => a.x - b.x || a.y - b.y);
      return legs.filter((pin) => {
        const pad = padOf(pin.port, cell);
        return pad?.side !== pin.side || pad.at !== legs.filter((p) => p.side === pin.side).indexOf(pin);
      }).map((pin) => `${instance.name}.${pin.port}`);
    });
    expect(wrong).toEqual([]);
  });

  it('puts the CPU next to the memory controller and the memory beyond it', () => {
    const x = (name: string): number => inside.nodes[board.instances!.findIndex((i) => i.name === name)]!.x;
    expect(x('u1')).toBeLessThan(x('u3'));
    expect(x('u3')).toBeLessThan(x('u4'));
  });

  it('leaves other modules to the general layout', () => {
    expect(boardLayout(DATAPATH, new Map())).toBeNull();
    void byName;
  });
});
