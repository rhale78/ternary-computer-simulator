import ELK from 'elkjs/lib/elk.bundled.js';
import { expect, it } from 'vitest';
import { byName, DATAPATH } from './fixtures';
import { checkGeometry } from './check';
import { Planner } from './planner';
import { bondPath, legNames, seat } from './seat';
import type { Outline, Pin } from './types';

const pin = (port: string, side: Pin['side'], x: number, y: number, width = 1): Pin => ({ port, side, x, y, width });

it('puts the die into the package and ties every leg to its pad', async () => {
  const { inside } = await new Planner(byName, new ELK()).layout(DATAPATH.name);
  const chip: Outline = {
    w: 120,
    h: 90,
    pins: [pin('IN', 'W', 0, 40, 9), pin('PICK', 'N', 40, 0), pin('LOAD', 'N', 50, 0), pin('DRIVE', 'N', 60, 0), pin('CLK', 'S', 40, 90), pin('BUS', 'E', 120, 40, 9), pin('SIGN', 'E', 120, 60), pin('SWAPPED', 'S', 60, 90, 9)],
  };
  const seated = seat(DATAPATH, inside!, chip, 1.2, 6, () => [0, 1]);
  expect(seated.w / seated.h).toBeCloseTo(chip.w / chip.h, 6);
  const scale = seated.w / chip.w;
  const die = seated.die!;
  expect(die.wall).toBeCloseTo(6 * scale, 6);
  expect(die.x).toBeGreaterThan(die.wall);
  expect(die.x + die.w).toBeLessThan(seated.w - die.wall);
  expect(die.bonds).toHaveLength(chip.pins.length);
  const bus = die.bonds.find((b) => b.net === DATAPATH.portNets!['BUS'])!;
  expect(bus.count).toBe(9);
  expect(bus.leg.dy).toBeCloseTo(1.2 * scale, 6);
  expect(bus.leg.x).toBeCloseTo(seated.w, 6);
  expect(bus.pad.x).toBeCloseTo(die.x + die.w, 6);
  // Everything on the die only moved.
  expect(seated.nodes[0]!.x - inside!.nodes[0]!.x).toBeCloseTo(die.x, 6);
  expect(checkGeometry(DATAPATH, { ...seated, ports: seated.ports }).filter((p) => !p.includes('air'))).toEqual([]);
});

it('puts the name of each leg beside its wires, behind the wall', async () => {
  const { inside } = await new Planner(byName, new ELK()).layout(DATAPATH.name);
  const chip: Outline = { w: 120, h: 90, pins: [pin('IN', 'W', 0, 40, 9), pin('PICK', 'N', 40, 0), pin('LOAD', 'N', 50, 0), pin('BUS', 'E', 120, 40, 9), pin('CLK', 'S', 40, 90)] };
  const seated = seat(DATAPATH, inside!, chip, 1.2, 6, ({ side }) => (side === 'N' || side === 'S' ? [1, 0] : [0, 1]));
  const die = seated.die!;
  const names = legNames(seated);
  expect(names.map((name) => name.port)).toEqual(['IN', 'PICK', 'LOAD', 'BUS', 'CLK']);
  for (const { port, side, x, y, room, straight } of names) {
    expect(room).toBeGreaterThan(0);
    // The wires do not turn before the text has had its place.
    expect(straight).toBeGreaterThan(die.wall * 0.5);
    // The text starts at x, y and is as high as the room; it touches no wire of its own leg there.
    for (const bond of die.bonds.filter((b) => b.port === port)) {
      for (let t = 0; t < bond.count; t++) {
        const [lx, ly] = bondPath(seated, bond, t) as [number, number];
        expect(side === 'W' || side === 'E' ? ly : lx).toBeGreaterThan(side === 'W' || side === 'E' ? y : x);
      }
    }
    const depth = { W: x, E: seated.w - x, N: y, S: seated.h - y }[side];
    expect(depth).toBeCloseTo(die.wall, 6);
  }
});

it('leads a wire around the die when its leg and its pad lie on different sides', () => {
  const sides = ['N', 'E', 'S', 'W'] as const;
  const at = (side: Pin['side'], w: number, h: number, share: number): [number, number] => (side === 'N' ? [w * share, 0] : side === 'S' ? [w * share, h] : side === 'W' ? [0, h * share] : [w, h * share]);
  const names = sides.flatMap((leg) => sides.map((pad) => ({ leg, pad, port: `${leg}${pad}` })));
  const cell = {
    ...DATAPATH,
    nets: names.map(({ port }, id) => ({ ...DATAPATH.nets![0]!, id, name: port, width: 9, offset: 9 * id })),
    portNets: Object.fromEntries(names.map(({ port }, id) => [port, id])),
  };
  const inside = { cell: 'X', w: 400, h: 250, ports: names.map(({ port, pad }, i) => pin(port, pad, ...at(pad, 400, 250, 0.1 + 0.05 * i), 9)), nodes: [], wires: [], bars: [], dots: [], labels: [] };
  const chip: Outline = { w: 120, h: 90, pins: names.map(({ port, leg }, i) => pin(port, leg, ...at(leg, 120, 90, 0.9 - 0.05 * i), 9)) };
  const seated = seat(cell, inside, chip, 0.5, 6, ({ side }) => (side === 'N' || side === 'S' ? [1, 0] : [0, 1]));
  const die = seated.die!;
  const crossing = die.bonds.flatMap((bond, n) =>
    Array.from({ length: bond.count }, (_, t) => bondPath(seated, bond, t)).flatMap((p) => {
      const inDie = p.slice(2).some((_, i) => {
        if (i % 2 === 1) {
          return false;
        }
        return Array.from({ length: 101 }, (__, s) => s / 100).some((s) => {
          const [x, y] = [p[i]! + (p[i + 2]! - p[i]!) * s, p[i + 1]! + (p[i + 3]! - p[i + 1]!) * s];
          return x > die.x + 0.01 && x < die.x + die.w - 0.01 && y > die.y + 0.01 && y < die.y + die.h - 0.01;
        });
      });
      return inDie ? [names[n]!.port] : [];
    }),
  );
  expect([...new Set(crossing)]).toEqual([]);
  // Where leg and pad face each other the wire goes the short way, as in a real package.
  expect(bondPath(seated, die.bonds[0]!, 4)).toHaveLength(6);
});
