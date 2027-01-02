import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { placeNames } from '../names/place';
import { checkConnections, checkGeometry, crosses } from './check';
import fixture from './board.fixture.json';
import { sheetMarks } from './labels';
import { sheetLayout } from './sheet';
import { placeValues, TAG_HEIGHT } from './values';
import { CORE } from './fixtures';

const board = fixture.board as unknown as CellDto;
const parts = new Map(Object.entries(fixture.parts as unknown as Record<string, CellDto>).map(([, p]) => [p.name, p]));
const sheet = sheetLayout(board, parts)!.inside!;

describe('the schematic of the board', () => {
  it('shows every part of the board once, with all its pins', () => {
    expect(sheet.nodes.map((n) => board.instances![n.instance]!.name).sort()).toEqual(board.instances!.map((i) => i.name).sort());
    for (const node of sheet.nodes) {
      const { cell } = board.instances![node.instance]!;
      expect(node.pins.map((p) => p.port).sort()).toEqual(parts.get(cell)!.ports.map((p) => p.name).sort());
    }
  });

  // A line of 8.5 units under a part and one above it, see draw/sheet.ts.
  it('leaves room between two small parts for the value of the upper and the name of the lower one', () => {
    const small = sheet.nodes.filter((n) => n.h < 60 && n.w < 60);
    const tight = small.flatMap((a) => small.filter((b) => b.y > a.y && a.x < b.x + b.w && b.x < a.x + a.w && b.y - (a.y + a.h) < 22 && b.y - (a.y + a.h) >= 0)
      .map((b) => `${board.instances![a.instance]!.name} ${board.instances![b.instance]!.name} ${b.y - a.y - a.h}`));
    expect(small.length).toBeGreaterThan(40);
    expect(tight).toEqual([]);
  });

  it('shows every net that joins pins', () => {
    const drawn = new Set(sheet.wires.flatMap((w) => w.trits.flatMap(([first, count]) => Array.from({ length: count }, (_, i) => first + i))));
    const uses = new Map<number, number>();
    board.instances!.forEach((i) => Object.values(i.connections).forEach((slices) => slices.forEach(([net]) => uses.set(net, (uses.get(net) ?? 0) + 1))));
    const renamed = new Set(board.aliases!.flatMap((a) => a.source.map(([net]) => net)));
    for (const [id, count] of uses) {
      const net = board.nets![id]!;
      if (count > 1 && !renamed.has(id)) {
        for (let t = 0; t < net.width; t++) {
          expect(drawn.has(net.offset + t), `${net.name} ${t}`).toBe(true);
        }
      }
    }
  });

  it('leads every wire from pin to pin, past all parts, and connects what the netlist connects', () => {
    expect(checkGeometry(board, sheet)).toEqual([]);
    expect(checkConnections(board, sheet)).toEqual([]);
  });

  it('puts every part into exactly one named area', () => {
    const { areas } = sheet.sheet!;
    expect(areas.map((a) => a.title)).toEqual(['Clock and reset', 'Processor', 'Bus watcher', 'Memory', 'Video', 'Power', 'Input and output', 'Binary coprocessor', 'Pins and counters']);
    for (const n of sheet.nodes) {
      const around = areas.filter((a) => n.x >= a.x && n.y >= a.y && n.x + n.w <= a.x + a.w && n.y + n.h <= a.y + a.h);
      expect(around, board.instances![n.instance]!.name).toHaveLength(1);
    }
  });

  it('gives each supply pin a symbol instead of a wire across the sheet', () => {
    const names = new Set(sheet.sheet!.supplies.map((s) => s.text));
    expect(names).toEqual(new Set(['+5 V', '0 V', '-5 V', '+9 V', '-9 V']));
  });

  it('writes the title of an area where no wire, part or symbol is', () => {
    const solid = [...sheet.nodes, ...sheetMarks(sheet).filter((m) => m.kind !== 'title')];
    for (const title of sheetMarks(sheet).filter((m) => m.kind === 'title')) {
      expect(sheet.wires.some((w) => crosses(w.points, title)), `${title.x}, ${title.y}`).toBe(false);
      expect(solid.some((b) => b.x < title.x + title.w && title.x < b.x + b.w && b.y < title.y + title.h && title.y < b.y + b.h)).toBe(false);
    }
    expect(sheetMarks(sheet).filter((m) => m.kind === 'title')).toHaveLength(9);
  });

  it('gives connectors and switches a box that has room for their name', () => {
    for (const n of sheet.nodes) {
      const { cell, name } = board.instances![n.instance]!;
      if (['connector', 'switch'].includes(parts.get(cell)!.part ?? '')) {
        expect(n.w, name).toBeGreaterThanOrEqual(100);
        expect(n.h, name).toBeGreaterThanOrEqual(60);
      }
    }
  });

  it('joins every supply pin to the symbol of its own supply', () => {
    const names: Record<string, string> = { plus_5_volts: '+5 V', zero_volts: '0 V', minus_5_volts: '-5 V', plus_9_volts: '+9 V', minus_9_volts: '-9 V' };
    for (const n of sheet.nodes) {
      for (const pin of n.pins) {
        const nets = (board.instances![n.instance]!.connections[pin.port] ?? []).map(([net]) => names[board.nets![net]!.name]);
        const near = sheet.sheet!.supplies.filter((s) => Math.hypot(s.x - n.x - pin.x, s.y - n.y - pin.y) < 14.1);
        expect(near.map((s) => s.text), `${board.instances![n.instance]!.name}.${pin.port}`).toEqual(nets[0] === undefined ? [] : [nets[0]]);
      }
    }
  });

  it('keeps names and numbers away from supply symbols, titles and the names of small parts', () => {
    for (const k of [0.4, 0.8, 1.26]) {
      const boxes = placeValues(sheet, k, () => 11).map((t) => ({ w: t.turn ? TAG_HEIGHT / k : t.room, h: t.turn ? t.room : TAG_HEIGHT / k, x: t.x, y: t.y }));
      const names = placeNames({ cell: board, g: sheet, k, all: true }).map(({ x, y, w, h }) => ({ x, y, w, h }));
      for (const m of sheetMarks(sheet)) {
        const on = [...boxes, ...names].filter((b) => b.x - b.w / 2 < m.x + m.w - 0.01 && m.x < b.x + b.w / 2 - 0.01 && b.y - b.h / 2 < m.y + m.h - 0.01 && m.y < b.y + b.h / 2 - 0.01);
        expect(on, `${m.kind} at ${m.x}, ${m.y}, zoom ${k}`).toEqual([]);
      }
    }
  });

  it('leads no wire through the name or the value of a small part', () => {
    const names = sheetMarks(sheet).filter((m) => m.kind === 'name');
    expect(names.length).toBeGreaterThan(60);
    expect(names.filter((m) => sheet.wires.some((w) => crosses(w.points, m))).map((m) => `${m.x}, ${m.y}`)).toEqual([]);
  });

  it('keeps more room for the titles when the sheet is small on the screen, because they keep their size', () => {
    const at = (k: number) => sheetMarks(sheet, k).find((m) => m.kind === 'title')!;
    expect(at(0.2).w * 0.2).toBeCloseTo(at(0.4).w * 0.4, 6);
    expect(at(1).w).toBe(at(0.4).w);
  });

  it('knows which part each supply symbol belongs to, so that both can be hidden together', () => {
    for (const s of sheet.sheet!.supplies) {
      const n = sheet.nodes[s.node]!;
      expect(n.pins.some((p) => Math.hypot(n.x + p.x - s.x, n.y + p.y - s.y) < 14.1), `${s.text} at ${s.x}, ${s.y}`).toBe(true);
    }
  });

  it('is not made for other modules', () => {
    expect(sheetLayout(CORE, new Map())).toBeNull();
  });
});
