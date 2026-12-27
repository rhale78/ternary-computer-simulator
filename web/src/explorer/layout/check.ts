import type { CellDto } from '../../net/protocol';
import { tritRoots } from './netlist';
import type { Geometry, GeoWire } from './types';

const NEAR = 0.01;

interface Box {
  name: string;
  x: number;
  y: number;
  w: number;
  h: number;
}

/** How often wires of different nets cross each other. */
export function crossings({ wires }: Pick<Geometry, 'wires'>): number {
  const pieces = wires.flatMap(({ net, bundle, points: p }) =>
    Array.from({ length: p.length / 2 - 1 }, (_, i) => ({ of: bundle ?? net, x1: p[2 * i]!, y1: p[2 * i + 1]!, x2: p[2 * i + 2]!, y2: p[2 * i + 3]! })),
  );
  const inside = (v: number, a: number, b: number): boolean => v > Math.min(a, b) + NEAR && v < Math.max(a, b) - NEAR;
  const upright = pieces.filter((s) => Math.abs(s.x1 - s.x2) < NEAR);
  return pieces
    .filter((s) => Math.abs(s.y1 - s.y2) < NEAR)
    .reduce((sum, a) => sum + upright.filter((b) => a.of !== b.of && inside(b.x1, a.x1, a.x2) && inside(a.y1, b.y1, b.y2)).length, 0);
}

/** Lists everything wrong with a drawing. Used by the tests, and handy when a real module looks odd. */
export function checkGeometry(cell: CellDto, geometry: Geometry): string[] {
  const problems: string[] = [];
  const boxes: Box[] = [
    ...geometry.nodes.map((n) => ({ name: cell.instances![n.instance]!.name, x: n.x, y: n.y, w: n.w, h: n.h })),
    ...geometry.bars.map((b, i) => ({ name: `bar ${i}`, x: b.x, y: b.y, w: b.w, h: b.h })),
  ];
  boxes.forEach((a, i) => {
    if (a.x < -NEAR || a.y < -NEAR || a.x + a.w > geometry.w + NEAR || a.y + a.h > geometry.h + NEAR) {
      problems.push(`${a.name} lies outside the module`);
    }
    for (const b of boxes.slice(i + 1)) {
      if (a.x < b.x + b.w - NEAR && b.x < a.x + a.w - NEAR && a.y < b.y + b.h - NEAR && b.y < a.y + a.h - NEAR) {
        problems.push(`${a.name} overlaps ${b.name}`);
      }
    }
  });

  const ends: [number, number][] = [
    ...geometry.ports.map((p): [number, number] => [p.x, p.y]),
    ...geometry.nodes.flatMap((n) => n.pins.map((p): [number, number] => [n.x + p.x, n.y + p.y])),
    ...(geometry.sheet?.supplies ?? []).map((s): [number, number] => [s.x, s.y]),
    // Holes to an inner layer of the board.
    ...(geometry.board?.vias ?? []).flatMap((_, i, all): [number, number][] => (i % 3 === 0 ? [[all[i + 1]!, all[i + 2]!]] : [])),
  ];
  const onPin = (x: number, y: number): boolean =>
    ends.some(([px, py]) => Math.abs(px - x) < NEAR && Math.abs(py - y) < NEAR) ||
    geometry.bars.some((b) => x > b.x - NEAR && x < b.x + b.w + NEAR && y > b.y - NEAR && y < b.y + b.h + NEAR);
  const onWire = (self: number, x: number, y: number): boolean =>
    geometry.wires.some((wire, index) => index !== self && (wire.net === geometry.wires[self]!.net || shareTrits(wire, geometry.wires[self]!)) && touches(wire.points, x, y));

  geometry.wires.forEach((wire, index) => {
    const p = wire.points;
    const name = `wire ${index} (${cell.nets![wire.net]!.name})`;
    if (!onPin(p[0]!, p[1]!) && !onWire(index, p[0]!, p[1]!)) {
      problems.push(`${name} starts in the air at ${p[0]}, ${p[1]}`);
    }
    if (!onPin(p.at(-2)!, p.at(-1)!) && !onWire(index, p.at(-2)!, p.at(-1)!)) {
      problems.push(`${name} ends in the air at ${p.at(-2)}, ${p.at(-1)}`);
    }
    if (wire.trits.reduce((sum, run) => sum + run[1], 0) !== wire.width) {
      problems.push(`${name} says it is ${wire.width} wide but lists other trits`);
    }
    for (let i = 2; i < p.length; i += 2) {
      const [x1, y1, x2, y2] = [p[i - 2]!, p[i - 1]!, p[i]!, p[i + 1]!];
      if (Math.abs(x1 - x2) > NEAR && Math.abs(y1 - y2) > NEAR) {
        problems.push(`${name} has a slanted piece`);
      }
      for (const box of boxes) {
        const inside =
          Math.max(x1, x2) > box.x + 0.5 && Math.min(x1, x2) < box.x + box.w - 0.5 && Math.max(y1, y2) > box.y + 0.5 && Math.min(y1, y2) < box.y + box.h - 0.5;
        if (inside) {
          problems.push(`${name} runs through ${box.name}`);
        }
      }
    }
  });

  const users = new Map<number, number>();
  const use = (net: number): Map<number, number> => users.set(net, (users.get(net) ?? 0) + 1);
  cell.instances?.forEach((i) => Object.values(i.connections).forEach((slices) => slices.forEach(([net]) => use(net))));
  cell.aliases?.forEach((a) => [...a.target, ...a.source].forEach(([net]) => use(net)));
  Object.values(cell.portNets ?? {}).forEach(use);
  geometry.nodes.forEach((node) => {
    const instance = cell.instances![node.instance]!;
    for (const pin of node.pins) {
      const wanted = instance.connections[pin.port]?.some(([net]) => users.get(net)! > 1);
      if (wanted && !geometry.wires.some((w) => touchesEnd(w.points, node.x + pin.x, node.y + pin.y))) {
        problems.push(`pin ${instance.name}.${pin.port} has no wire`);
      }
    }
  });
  for (const label of geometry.labels) {
    const box = { x: label.x, y: label.y - LABEL_HEIGHT, w: label.room, h: LABEL_HEIGHT };
    for (const wire of geometry.wires) {
      if (crosses(wire.points, box)) {
        problems.push(`the label at ${label.x}, ${label.y} is crossed by a wire`);
        break;
      }
    }
  }
  return problems;
}

/** Lists the places where wires that are not connected run on the same line, so that they look like one wire. */
export function runsTogether(cell: CellDto, geometry: Geometry): string[] {
  const root = tritRoots(cell);
  const pieces = geometry.wires.flatMap((wire) => {
    const p = wire.points;
    const name = cell.nets![wire.net]!.name;
    const trits = new Set(tritsOf(wire).map((t) => root[t]!));
    return Array.from({ length: p.length / 2 - 1 }, (_, i) => {
      const [x1, y1, x2, y2] = [p[2 * i]!, p[2 * i + 1]!, p[2 * i + 2]!, p[2 * i + 3]!];
      const flat = Math.abs(y1 - y2) < NEAR;
      return { name, trits, flat, line: flat ? y1 : x1, from: flat ? Math.min(x1, x2) : Math.min(y1, y2), to: flat ? Math.max(x1, x2) : Math.max(y1, y2) };
    });
  });
  const found = new Map<string, number>();
  pieces.forEach((a, i) => {
    for (const b of pieces.slice(i + 1)) {
      const length = Math.min(a.to, b.to) - Math.max(a.from, b.from);
      if (a.flat === b.flat && Math.abs(a.line - b.line) < 1.5 && length > 3 && ![...a.trits].some((t) => b.trits.has(t))) {
        const pair = [a.name, b.name].sort().join(' and ');
        found.set(pair, Math.max(found.get(pair) ?? 0, length));
      }
    }
  });
  return [...found].map(([pair, length]) => `${pair} run together for ${Math.round(length)}`);
}

/** Lists the corners and ends of wires that lie on a wire of another net, where a reader would see a connection. */
export function looksJoined(cell: CellDto, geometry: Geometry): string[] {
  const root = tritRoots(cell);
  const wires = geometry.wires.map((wire) => ({ ...wire, name: wire.bundle ?? cell.nets![wire.net]!.name, roots: new Set(tritsOf(wire).map((t) => root[t]!)) }));
  const share = (a: { roots: Set<number> }, b: { roots: Set<number> }): boolean => [...a.roots].some((t) => b.roots.has(t));
  const found = new Set<string>();
  for (const wire of wires) {
    const others = wires.filter((other) => other !== wire && !share(other, wire));
    for (let i = 0; i < wire.points.length; i += 2) {
      const [x, y] = [wire.points[i]!, wire.points[i + 1]!];
      for (const other of others.filter((o) => crosses(o.points, { x: x - 1.5, y: y - 1.5, w: 3, h: 3 }))) {
        // Two parts of a bus may leave it at the same point: there they are connected.
        const branch = other.net === wire.net && wires.some((bus) => bus.net === wire.net && share(bus, wire) && share(bus, other) && touches(bus.points, x, y));
        if (!branch) {
          found.add(`${wire.name} touches ${other.name} at ${Math.round(x)}, ${Math.round(y)}`);
        }
      }
    }
  }
  return [...found];
}

const tritsOf = ({ trits }: Pick<GeoWire, 'trits'>): number[] => trits.flatMap(([first, count]) => Array.from({ length: count }, (_, i) => first + i));

/** Two wires that carry some of the same trits, such as a bundle and a wire that leaves it. */
export const shareTrits = (a: Pick<GeoWire, 'trits'>, b: Pick<GeoWire, 'trits'>): boolean =>
  a.trits.some(([first, count]) => b.trits.some(([other, more]) => first < other + more && other < first + count));

/**
 * Follows the drawn wires from pin to pin, trit by trit, and lists every connection of the netlist that the drawing
 * does not make, and every one that it makes up.
 */
export function checkConnections(cell: CellDto, geometry: Geometry): string[] {
  const root = tritRoots(cell);
  const nets = cell.nets ?? [];
  const problems: string[] = [];
  const parent: number[] = [];
  const find = (i: number): number => {
    while (parent[i] !== i) {
      i = parent[i] = parent[parent[i]!]!;
    }
    return i;
  };
  const spots = new Map<string, number>();
  const spot = (key: string): number => {
    let id = spots.get(key);
    if (id === undefined) {
      id = parent.push(parent.length) - 1;
      spots.set(key, id);
    }
    return id;
  };
  const join = (a: string, b: string): void => {
    parent[find(spot(a))] = find(spot(b));
  };
  const ends = (p: number[]): [number, number][] => [[p[0]!, p[1]!], [p.at(-2)!, p.at(-1)!]];
  const wires = geometry.wires.map((wire) => ({ p: wire.points, trits: tritsOf(wire).map((t) => root[t]!) }));
  wires.forEach((a, i) => {
    for (const [x, y] of ends(a.p)) {
      wires.forEach((b, k) => {
        if (i !== k && touches(b.p, x, y)) {
          const other = new Set(b.trits);
          a.trits.filter((t) => other.has(t)).forEach((t) => join(`w${i} ${t}`, `w${k} ${t}`));
        }
      });
      geometry.bars.forEach((bar, k) => {
        if (x > bar.x - NEAR && x < bar.x + bar.w + NEAR && y > bar.y - NEAR && y < bar.y + bar.h + NEAR) {
          a.trits.forEach((t) => join(`w${i} ${t}`, `b${k} ${t}`));
        }
      });
    }
  });
  // Supplies with the same name are one wire, as are the holes to a layer inside the board.
  const vias = geometry.board?.vias ?? (geometry.sheet?.supplies ?? []).flatMap((s) => [s.net, s.x, s.y]);
  for (let i = 0; i < vias.length; i += 3) {
    wires.forEach((w, k) => touches(w.p, vias[i + 1]!, vias[i + 2]!) && w.trits.forEach((t) => join(`w${k} ${t}`, `layer ${t}`)));
  }
  const pins = new Map<number, { name: string; at: number }[]>();
  const attach = (name: string, x: number, y: number, trits: number[]): void => {
    trits.forEach((t, bit) => {
      const wire = wires.findIndex((w) => w.trits.includes(t) && ends(w.p).some(([ex, ey]) => Math.abs(ex - x) < NEAR && Math.abs(ey - y) < NEAR));
      const at = find(spot(wire < 0 ? `alone ${name} ${bit}` : `w${wire} ${t}`));
      pins.set(t, [...(pins.get(t) ?? []), { name, at }]);
    });
  };
  for (const port of geometry.ports) {
    const net = nets[cell.portNets![port.port]!]!;
    attach(port.port, port.x, port.y, Array.from({ length: net.width }, (_, i) => root[net.offset + i]!));
  }
  for (const node of geometry.nodes) {
    const instance = cell.instances![node.instance]!;
    for (const pin of node.pins) {
      const trits = (instance.connections[pin.port] ?? []).flatMap(([net, first, count]) => Array.from({ length: count }, (_, i) => root[nets[net]!.offset + first + i]!));
      attach(`${instance.name}.${pin.port}`, node.x + pin.x, node.y + pin.y, trits);
    }
  }
  for (const [trit, list] of pins) {
    const apart = list.filter((pin) => find(pin.at) !== find(list[0]!.at));
    if (apart.length > 0) {
      problems.push(`${list[0]!.name} is not connected to ${apart.map((p) => p.name).join(', ')} (trit ${trit})`);
    }
  }
  return problems;
}

export const LABEL_HEIGHT = 8;

export function crosses(p: number[], box: { x: number; y: number; w: number; h: number }): boolean {
  for (let i = 2; i < p.length; i += 2) {
    if (
      Math.max(p[i - 2]!, p[i]!) > box.x &&
      Math.min(p[i - 2]!, p[i]!) < box.x + box.w &&
      Math.max(p[i - 1]!, p[i + 1]!) > box.y &&
      Math.min(p[i - 1]!, p[i + 1]!) < box.y + box.h
    ) {
      return true;
    }
  }
  return false;
}

function touches(p: number[], x: number, y: number): boolean {
  for (let i = 2; i < p.length; i += 2) {
    if (
      x > Math.min(p[i - 2]!, p[i]!) - NEAR &&
      x < Math.max(p[i - 2]!, p[i]!) + NEAR &&
      y > Math.min(p[i - 1]!, p[i + 1]!) - NEAR &&
      y < Math.max(p[i - 1]!, p[i + 1]!) + NEAR
    ) {
      return true;
    }
  }
  return false;
}

function touchesEnd(p: number[], x: number, y: number): boolean {
  return (
    (Math.abs(p[0]! - x) < NEAR && Math.abs(p[1]! - y) < NEAR) || (Math.abs(p.at(-2)! - x) < NEAR && Math.abs(p.at(-1)! - y) < NEAR)
  );
}
