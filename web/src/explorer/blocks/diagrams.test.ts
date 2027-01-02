import { describe, expect, it } from 'vitest';
import { checkConnections, checkGeometry, crossings, looksJoined, runsTogether } from '../layout/check';
import { leafOutline } from '../layout/outline';
import { DIAGRAMS, VIEWS } from './index';
import { build } from './build';
import { GUARD_OUTLINE, PARTS, REGISTER_OUTLINE } from './testing';

/** Drawings that need more crossings than this want another arrangement. */
const CROSSINGS = 12;

describe.each([...DIAGRAMS.values(), ...VIEWS.values()].map((diagram) => [diagram.cell, diagram] as const))('the drawing of %s', (name, diagram) => {
  const cell = PARTS[name]!;
  const { cell: drawn, draw } = build(diagram, cell);
  const g = draw(name === 'RegisterFile' ? REGISTER_OUTLINE : name === 'PageGuard' ? GUARD_OUTLINE : leafOutline(cell));

  it('connects every pin of the part, and every pin of a block that it speaks of', () => {
    const used = new Set(diagram.wires.flatMap(([, from, ...rest]) => [from, rest.at(-1)]));
    expect(cell.ports.map((port) => port.name).filter((port) => !used.has(port))).toEqual([]);
    const pins = Object.entries(diagram.blocks).flatMap(([block, plan]) => Object.keys(plan.pins).map((pin) => `${block}.${pin}`));
    expect(pins.filter((pin) => !used.has(pin))).toEqual([]);
    expect(Object.keys(diagram.nets).filter((net) => !diagram.wires.some(([wire]) => wire === net))).toEqual([]);
  });

  it('is a clean drawing', () => {
    expect(checkGeometry(drawn, g)).toEqual([]);
    expect(runsTogether(drawn, g)).toEqual([]);
    expect(looksJoined(drawn, g)).toEqual([]);
    expect(checkConnections(drawn, g)).toEqual([]);
    expect(crossings(g)).toBeLessThanOrEqual(name === 'RegisterFile' ? 18 : CROSSINGS);
  });

  it('explains every block and wire in one short sentence or two', () => {
    for (const { about } of [...Object.values(diagram.blocks), ...Object.values(diagram.nets)]) {
      expect(about).toMatch(/[.!?]$/);
      expect(about.length).toBeLessThan(200);
      expect(about).not.toMatch(/[\u2013\u2014]/);
    }
  });
});

// These lie inside the processor, where the note takes the lowest 40 pixels of the drawing and not a strip below it.
it.each(['CacheSram', 'CacheSramSmall', 'RegisterFile', 'PageGuard'])('keeps the note of %s clear of its blocks in a window 1000 pixels wide', (name) => {
  const diagram = DIAGRAMS.get(name) ?? VIEWS.get(name)!;
  const [scale, letter] = [0.66, 5];
  const left = diagram.noteAt ?? 0;
  const right = left + (95 * letter) / scale;
  const top = diagram.h - 40 / scale;
  const under = Object.entries(diagram.blocks).filter(([, { at: [x, y, w, h] }]) => x < right && x + w > left && y + h > top);
  expect(under.map(([block]) => block)).toEqual([]);
});
