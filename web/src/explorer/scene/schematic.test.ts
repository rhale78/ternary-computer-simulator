import { describe, expect, it } from 'vitest';
import type { TransistorDto } from '../../net/protocol';
import { gate } from '../layout/fixtures';
import { leafOutline } from '../layout/outline';
import dff from './dff.fixture.json';
import { GROUP_LETTER, GROUP_SIZE, nameGroups, Schematic } from './schematic';
import sti from './sti.fixture.json';

const drawing = sti as unknown as TransistorDto;
const outline = leafOutline(gate('STI', 'inverter', ['A']));
const schematic = new Schematic(drawing, outline);

/** State as the server sends it: levels, then one flag per transistor. */
function state(index: number): Uint8Array {
  const { levels, on } = drawing.states[index]!;
  return Uint8Array.from([...levels, ...drawing.devices.map((d) => (on.includes(d.id) ? 1 : 0))]);
}

describe('transistor drawing in the box of its gate', () => {
  it('has the shape of the box and leads every pin to the border', () => {
    expect(schematic.w / schematic.h).toBeCloseTo(outline.w / outline.h, 6);
    const scale = schematic.w / outline.w;
    for (const pin of outline.pins) {
      const lead = schematic.leads.find((l) => l.name === pin.port)!;
      const [x, y] = lead.points;
      expect(x).toBeCloseTo(pin.x * scale, 6);
      expect(y).toBeCloseTo(pin.y * scale, 6);
      const inner = drawing.pins.find((p) => p.name === pin.port)!;
      expect(lead.points.at(-2)).toBeCloseTo(inner.x + schematic.ox, 6);
      expect(lead.points.at(-1)).toBeCloseTo(inner.y + schematic.oy, 6);
    }
  });

  it('sends electrons from the -5 V rail to the output when the output falls', () => {
    // A goes from 0 to +, so Y falls from 0 to - through N4.
    const flows = schematic.flows(state(1), state(2));
    const supply = flows.filter((f) => f.node === 4 && f.supply);
    expect(supply).toHaveLength(1);
    const p = supply[0]!.points;
    const n4 = drawing.devices.find((d) => d.name === 'N4')!;
    expect(p[1]! - schematic.oy).toBeGreaterThan(n4.y);
    expect([p.at(-2)! - schematic.ox, p.at(-1)! - schematic.oy]).toEqual([n4.x, n4.y - 2]);
    const out = flows.find((f) => f.node === 4 && !f.supply)!;
    expect(out.points.at(-2)).toBeCloseTo(schematic.w, 6);
  });

  it('sends electrons from the output to the +5 V rail when the output rises', () => {
    const flows = schematic.flows(state(1), state(0));
    const supply = flows.find((f) => f.node === 4 && f.supply)!;
    const p3 = drawing.devices.find((d) => d.name === 'P3')!;
    expect([supply.points[0]! - schematic.ox, supply.points[1]! - schematic.oy]).toEqual([p3.x, p3.y + 2]);
    expect(supply.points.at(-1)! - schematic.oy).toBeLessThan(p3.y);
  });

  it('crosses two transistors in series on the way to 0 V', () => {
    const flows = schematic.flows(state(0), state(1));
    const supply = flows.find((f) => f.node === 4 && f.supply)!;
    const ys = supply.points.filter((_, i) => i % 2 === 1).map((y) => y - schematic.oy);
    expect(Math.min(...ys)).toBeLessThanOrEqual(6);
    expect(Math.max(...ys)).toBeGreaterThanOrEqual(14);
  });

  it('moves nothing while nothing changes', () => {
    expect(schematic.flows(state(1), state(1))).toEqual([]);
  });

  it('lets the decoders move before the output they control', () => {
    const flows = schematic.flows(state(0), state(1));
    const wave = (node: number): number => flows.find((f) => f.node === node)!.wave;
    expect(wave(3)).toBe(0);
    expect(wave(5)).toBeGreaterThan(wave(3));
    expect(wave(4)).toBeGreaterThan(wave(5));
  });
});

describe('a wire that enters a gate from above', () => {
  it('leaves the top of the box to the title', () => {
    const pins = [['D', 'W', 0, 17], ['Q', 'E', 84, 17], ['RST', 'N', 58, 0], ['CLK', 'S', 24, 48]] as const;
    const schematic = new Schematic(dff as unknown as TransistorDto, { w: 84, h: 48, pins: pins.map(([port, side, x, y]) => ({ port, side, x, y, width: 1 })) });
    const lead = schematic.leads.find((l) => l.name === 'RST')!.points;
    for (let i = 2; i < lead.length; i += 2) {
      if (lead[i - 1] === lead[i + 1]) {
        expect(lead[i + 1]).toBeGreaterThan(6);
      }
    }
  });
});

describe('names of the groups of transistors', () => {
  const flop = dff as unknown as TransistorDto;
  const groups = nameGroups(flop);

  it('names each group once, however many blocks it has', () => {
    const names = groups.map((g) => g.text);
    expect(new Set(names).size).toBe(names.length);
    for (const name of ['master latch', 'slave latch', 'master feedback', 'slave feedback', 'clock']) {
      expect(names).toContain(name);
    }
  });

  it('puts them beside their group, where they touch no wire and no transistor', () => {
    for (const { text, x, y } of groups) {
      const half = (text.length * GROUP_LETTER) / 2;
      const [left, right, top, bottom] = [x - half, x + half, y - GROUP_SIZE * 0.75, y + 0.2];
      for (const { points: p } of flop.wires) {
        for (let i = 2; i < p.length; i += 2) {
          const apart = Math.max(p[i - 2]!, p[i]!) < left || Math.min(p[i - 2]!, p[i]!) > right || Math.max(p[i - 1]!, p[i + 1]!) < top || Math.min(p[i - 1]!, p[i + 1]!) > bottom;
          expect(apart, `${text} and the wire ${p.join()}`).toBe(true);
        }
      }
      for (const d of flop.devices) {
        expect(d.x + 2 < left || d.x - 2 > right || d.y + 2 < top || d.y - 2 > bottom, `${text} and ${d.name}`).toBe(true);
      }
      const own = flop.blocks.filter((b) => b.text === text);
const [x1, x2] = [Math.min(...own.map((b) => b.x1)), Math.max(...own.map((b) => b.x2))];
      const [y1, y2] = [Math.min(...own.map((b) => b.y1)), Math.max(...own.map((b) => b.y2))];
      expect(Math.max(x1 - x, x - x2, 0) + Math.max(y1 - y, y - y2, 0)).toBeLessThan(8);
    }
  });
});
