import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import type { Renderer, Sight } from '../draw/renderer';
import { leafOutline } from '../layout/outline';
import type { Geometry } from '../layout/types';
import { DEFAULT_FILTERS } from './filters';
import { Kit } from './library';
import { Part } from './part';
import { cardFor, clicked, pick } from './pick';

const cellOf = (name: string, inner: string[]): CellDto => ({
  name, title: name, summary: '', doc: '', kind: 'module', ports: [], nets: [], portNets: {}, aliases: [], totals: { gates: 0, flops: 0, transistors: 0 },
  instances: inner.map((cell) => ({ name: cell.toLowerCase(), cell, title: cell, kind: 'module', connections: {} })),
}) as unknown as CellDto;
const drawing = (cell: string, boxes: [number, number, number, number][]): Geometry => ({
  cell, w: 1000, h: 800, ports: [], bars: [], dots: [], labels: [], wires: [], nodes: boxes.map(([x, y, w, h], instance) => ({ instance, x, y, w, h, pins: [] })),
});
const kitOf = (cell: CellDto, inside: Geometry | null): Kit => Object.assign(new Kit(cell, leafOutline(cell)), { inside });

/** A board with a chip of 200 x 160 and a small one beside it. In the first there are an adder of 100 x 80 and a large memory. */
const board = kitOf(cellOf('Board', ['Chip', 'Other']), drawing('Board', [[100, 100, 200, 160], [600, 100, 60, 50]]));
const chip = kitOf(cellOf('Chip', ['Adder', 'Memory']), drawing('Chip', [[100, 100, 100, 80], [400, 100, 500, 600]]));
board.children.push(chip, kitOf(cellOf('Other', []), null));
chip.children.push(kitOf(cellOf('Adder', []), null), kitOf(cellOf('Memory', []), null));
const top = new Part(null, 0, board, null);
const u1 = top.child(0);

const sight = (part: Part, x: number, y: number, k: number, alpha: number, depth: number): Sight => ({ part, x, y, k, alpha, depth, w: 1000 * k, h: 800 * k });
const drawn = (...sights: Sight[]): Renderer => ({ sights, count: sights.length, look: { filters: DEFAULT_FILTERS } }) as unknown as Renderer;

/** The whole board on the screen, with its chips closed. */
const far = drawn(sight(top, 0, 0, 1, 1, 0));
/** The camera inside the chip, which fills 1000 x 800 pixels. */
const near = drawn(sight(top, -500, -500, 5, 1, 0), sight(u1, 0, 0, 1, 1, 1));

describe('the card about a part', () => {
  it('shows for a chip that is seen as a chip', () => {
    expect(cardFor(pick(far, 200, 180))).toMatchObject({ kind: 'part', part: u1 });
    expect(cardFor(pick(far, 630, 120))).toMatchObject({ kind: 'part', part: top.child(1) });
  });

  it('does not follow the pointer over the empty places in an open chip', () => {
    expect(pick(near, 50, 50)).toMatchObject({ kind: 'part', part: u1 });
    expect(cardFor(pick(near, 50, 50))).toBeNull();
  });

  it('shows for a small part in the chip, but not for one so large that the card would cover its picture', () => {
    expect(cardFor(pick(near, 150, 140))).toMatchObject({ kind: 'part', part: u1.child(0) });
    expect(pick(near, 600, 400)).toMatchObject({ kind: 'part', part: u1.child(1) });
    expect(cardFor(pick(near, 600, 400))).toBeNull();
  });

  it('is there for a wire at every zoom, and for nothing beside the parts', () => {
    const wire = { kind: 'net', at: u1, wire: 0, trace: {} } as never;
    expect(cardFor(wire)).toBe(wire);
    expect(cardFor(pick(far, 20, 20))).toBeNull();
  });
});

describe('a click', () => {
  it('selects a chip, and a part in the open chip', () => {
    expect(clicked(pick(far, 200, 180), top)).toMatchObject({ part: u1 });
    expect(clicked(pick(near, 150, 140), u1)).toMatchObject({ part: u1.child(0) });
    expect(clicked(pick(near, 600, 400), u1)).toMatchObject({ part: u1.child(1) });
  });

  it('on an empty place in the chip one is in, or in what is around it, lets go of the selection', () => {
    expect(clicked(pick(near, 50, 50), u1)).toBeNull();
    expect(clicked(pick(near, 50, 50), u1.child(0))).toBeNull();
    expect(clicked(pick(far, 20, 20), top)).toBeNull();
  });

  it('still selects an open part that is only one of several on the screen', () => {
    expect(clicked(pick(near, 50, 50), top)).toMatchObject({ part: u1 });
  });
});
