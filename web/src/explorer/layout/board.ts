import type { CellDto, NetSlice, PortDto } from '../../net/protocol';
import { crosses } from './check';
import { BOARD, CAPTIONS, CHIPS, PARTS, TRUNKS, type ChipPlan } from './floorplan';
import { GRID, route, turnAround, type RouteNet, type Terminal } from './route';
import type { BoardArt, CellLayout, GeoNode, GeoWire, Geometry, Outline, Pin, Side } from './types';

/** Distance between neighbouring pins and traces of a bus. */
export const PITCH = 1.2;
/** Length of a chip's legs. The body begins behind them. */
export const LEG = 6;
const CLEAR = 2.6;

/** A supply net with more users than this lies on a layer of its own inside the board. */
const LAYER_FROM = 8;

/** The TERN-1, recognised by its chips. */
export const isBoard = (cell: CellDto): boolean => (cell.instances ?? []).filter((i) => i.name in CHIPS).length >= 10;

/**
 * Lays the machine out like a real board: chips where a designer would put them, traces on two layers, the supplies on
 * inner layers. Returns null for a module that is not this board; that one gets the general layout.
 */
export function boardLayout(cell: CellDto, parts: ReadonlyMap<string, CellDto>): CellLayout | null {
  const instances = cell.instances ?? [];
  if (!isBoard(cell) || instances.some((i) => !parts.has(i.cell))) {
    return null;
  }
  const strays = new Strays();
  const bodies: BoardArt['bodies'] = [];
  const nodes = instances.map((instance, index): GeoNode => {
    const part = parts.get(instance.cell)!;
    const chip = CHIPS[instance.name];
    if (chip) {
      bodies.push({ shape: 'chip', turn: 0 });
      return { instance: index, x: chip.x, y: chip.y, ...chipOutline(part, chip) };
    }
    const [x, y, turn] = PARTS[instance.name] ?? bypass(instance.name) ?? strays.next();
    bodies.push({ shape: part.kind === 'const' ? 'pad' : (part.part ?? 'box'), turn });
    return { instance: index, x, y, ...turned(smallOutline(part), turn) };
  });

  const layers = supplyLayers(cell);
  const vias: number[] = [];
  const nets = new Map<number, (Terminal & { drives: boolean })[]>();
  const renamed = aliasTable(cell);
  nodes.forEach((node, index) => {
    const instance = instances[index]!;
    for (const pin of node.pins) {
      const slice = instance.connections[pin.port]?.[0];
      if (!slice) {
        continue;
      }
      const [dx, dy] = OUT[pin.side];
      if (layers.has(slice[0])) {
        vias.push(slice[0], node.x + pin.x + dx * GRID, node.y + pin.y + dy * GRID);
        continue;
      }
      const [net, first, count] = renamed(slice);
      const port = parts.get(instance.cell)!.ports.find((p) => p.name === pin.port)!;
      const list = nets.get(net) ?? [];
      list.push({ x: node.x + pin.x, y: node.y + pin.y, side: pin.side, first, count, drives: port.direction === 'out' });
      nets.set(net, list);
    }
  });

  const pinAt = (name: string): [number, number] | null => {
    const [part, port] = name.split('.');
    const node = nodes[instances.findIndex((i) => i.name === part)];
    const pin = node?.pins.find((p) => p.port === port);
    return node && pin ? [node.x + pin.x, node.y + pin.y] : null;
  };
  const names = new Map(cell.nets!.map((n) => [n.id, n]));
  const trunks: { net: number; first: number; count: number; points: number[] }[] = [];
  const list: RouteNet[] = [];
  for (const [id, terminals] of nets) {
    list.push({ id, terminals });
    for (const trunk of TRUNKS[names.get(id)!.name] ?? []) {
      const widest = terminals.reduce((a, b) => (b.count > a.count ? b : a));
      const start = typeof trunk.from === 'string' ? pinAt(trunk.from) : trunk.from;
      if (!start) {
        continue;
      }
      const points = [...start];
      for (const [axis, to] of trunk.to) {
        const [x, y] = [points.at(-2)!, points.at(-1)!];
        points.push(axis === 'x' ? to : x, axis === 'y' ? to : y);
      }
      const { first, count } = terminals.find((t) => t.x === points[0] && t.y === points[1]) ?? widest;
      trunks.push({ net: id, first, count, points });
    }
  }
  const size = (n: RouteNet): number => Math.max(...n.terminals.map((t) => t.count));
  const span = (n: RouteNet): number =>
    Math.max(...n.terminals.map((t) => t.x)) - Math.min(...n.terminals.map((t) => t.x)) + Math.max(...n.terminals.map((t) => t.y)) - Math.min(...n.terminals.map((t) => t.y));
  list.sort((a, b) => size(b) - size(a) || span(a) - span(b));

  const h = Math.max(BOARD.h, ...nodes.map((n) => n.y + n.h + 16));
  const boxes = nodes.map((n) => ({ x: n.x + 1, y: n.y + 1, w: n.w - 2, h: n.h - 2 }));
  for (let i = 0; i < vias.length; i += 3) {
    boxes.push({ x: vias[i + 1]! - 1.6, y: vias[i + 2]! - 1.6, w: 3.2, h: 3.2 });
  }
  Object.values(CAPTIONS).forEach((c) => boxes.push({ x: c.x, y: c.y - 10, w: c.room, h: 12 }));
  const { wires: traces, dots } = route(BOARD.w, h, PITCH, list, boxes, trunks);

  const offset = (id: number): number => names.get(id)!.offset;
  const wires = traces.map((t): GeoWire => {
    const end = nets.get(t.net)!.find((n) => n.x === t.points.at(-2) && n.y === t.points.at(-1));
    return { net: t.net, trits: [[offset(t.net) + t.first, t.count]], width: t.count, points: end?.drives ? turnAround(t.points) : t.points };
  });
  for (let i = 0; i < vias.length; i += 3) {
    const node = nodes.find((n) => n.pins.some((p) => near(n.x + p.x + OUT[p.side][0] * GRID, vias[i + 1]!) && near(n.y + p.y + OUT[p.side][1] * GRID, vias[i + 2]!)))!;
    const pin = node.pins.find((p) => near(node.x + p.x + OUT[p.side][0] * GRID, vias[i + 1]!) && near(node.y + p.y + OUT[p.side][1] * GRID, vias[i + 2]!))!;
    wires.push({ net: vias[i]!, trits: [[offset(vias[i]!), 1]], width: 1, points: [vias[i + 1]!, vias[i + 2]!, node.x + pin.x, node.y + pin.y] });
  }
  const inside: Geometry = { cell: cell.name, w: BOARD.w, h, ports: [], nodes, wires, bars: [], dots, labels: [] };
  inside.board = { pitch: PITCH, vias, bodies, refs: references(cell, inside), captions: captions(cell, inside) };
  return { outline: { w: BOARD.w, h, pins: [] }, inside };
}

const OUT: Record<Side, [number, number]> = { W: [-1, 0], E: [1, 0], N: [0, -1], S: [0, 1] };
const near = (a: number, b: number): boolean => Math.abs(a - b) < 0.01;

/** Supply nets with many users. Their connections are holes to an inner layer instead of traces. */
function supplyLayers(cell: CellDto): ReadonlySet<number> {
  const users = new Map<number, number>();
  for (const instance of cell.instances!) {
    for (const slices of Object.values(instance.connections)) {
      for (const [net] of slices) {
        users.set(net, (users.get(net) ?? 0) + 1);
      }
    }
  }
  return new Set(cell.nets!.filter((n) => n.role === 'power' && (users.get(n.id) ?? 0) > LAYER_FROM).map((n) => n.id));
}

/** Some lines of a bus have a second name; both names mean the same trace. */
export function aliasTable(cell: CellDto): (slice: NetSlice) => NetSlice {
  const same = new Map<string, [number, number]>();
  for (const { target, source } of cell.aliases ?? []) {
    const flat = (slices: NetSlice[]): [number, number][] => slices.flatMap(([net, first, count]) => Array.from({ length: count }, (_, i): [number, number] => [net, first + i]));
    const to = flat(target);
    flat(source).forEach(([net, trit], i) => same.set(`${net}:${trit}`, to[i]!));
  }
  return ([net, first, count]) => {
    const to = same.get(`${net}:${first}`);
    return to ? [to[0], to[1], count] : [net, first, count];
  };
}

/** Spreads the pins of each side around its middle, every pin on the routing grid. */
function chipOutline(cell: CellDto, plan: ChipPlan): Outline {
  const pins: Pin[] = [];
  const known = new Set(Object.values(plan.pins).flat());
  const left = cell.ports.filter((p) => !known.has(p.name)).map((p) => p.name);
  for (const side of ['W', 'E', 'N', 'S'] as const) {
    const ports = [...(plan.pins[side] ?? []), ...(side === 'S' ? left : [])]
      .map((name) => cell.ports.find((p) => p.name === name))
      .filter((p): p is PortDto => p !== undefined);
    const at: number[] = [];
    ports.forEach((port, i) => {
      const before = ports[i - 1];
      at.push(before ? at[i - 1]! + Math.ceil((((before.width + port.width) * PITCH) / 2 + CLEAR) / GRID) * GRID : 0);
    });
    const long = side === 'W' || side === 'E' ? plan.h : plan.w;
    const start = Math.round((long - (at.at(-1) ?? 0)) / 2 / GRID) * GRID;
    ports.forEach((port, i) => {
      const along = start + at[i]!;
      const x = side === 'W' ? 0 : side === 'E' ? plan.w : along;
      const y = side === 'N' ? 0 : side === 'S' ? plan.h : along;
      pins.push({ port: port.name, side, x, y, width: port.width });
    });
  }
  return { w: plan.w, h: plan.h, pins };
}

/** Contacts of the sockets that lead to the world outside, in the order of the legs of their chips. The pin header lies on its side. */
const CONTACTS: Record<string, string> = { SerialSocket: 'RX SENSE TX RATE', NetworkSocket: 'RX RX_ON STATION TX TX_ON', PinHeader: 'IN OUT B DRIVES_B DRIVES_A A' };

const BY_NAME: Record<string, [number, number, Record<string, [Side, number]>]> = {
  J_POWER: [48, 52, { PLUS9: ['E', 12], ZERO: ['E', 24], MINUS9: ['E', 36], SHIELD: ['S', 24] }],
};

/** Outline of a small part in its upright position. */
function smallOutline(cell: CellDto): Outline {
  const make = (w: number, h: number, places: Record<string, [Side, number]>): Outline => ({
    w,
    h,
    pins: cell.ports.map((port, i): Pin => {
      const [side, along] = places[port.name] ?? ['S', GRID * (i + 1)];
      return { port: port.name, side, x: side === 'W' ? 0 : side === 'E' ? w : along, y: side === 'N' ? 0 : side === 'S' ? h : along, width: port.width };
    }),
  });
  const named = BY_NAME[cell.name];
  if (named) {
    return make(...named);
  }
  const ends = (w: number, h: number): Outline => {
    const [a, b] = cell.ports;
    return make(w, h, { [a!.name]: ['W', h / 2], ...(b ? { [b.name]: ['E', h / 2] } : {}) });
  };
  const row = (h: number, side: Side, step = 8): Outline => {
    const places: Record<string, [Side, number]> = {};
    let at = GRID;
    const order = CONTACTS[cell.name]?.split(' ') ?? [];
    const ports = [...cell.ports].sort((a, b) => order.indexOf(a.name) - order.indexOf(b.name));
    ports.forEach((port, i) => {
      const before = ports[i - 1];
      at += before ? Math.max(step, Math.ceil((((before.width + port.width) * PITCH) / 2 + CLEAR) / GRID) * GRID) : Math.ceil((port.width * PITCH) / 2 / GRID) * GRID;
      places[port.name] = [side, at];
    });
    return make(at + 2 * GRID, h, places);
  };
  switch (cell.kind === 'const' ? 'pad' : cell.part) {
    case 'pad':
      return make(12, 12, { [cell.ports[0]!.name]: ['S', 4] });
    case 'resistor':
      return cell.ports.some((p) => p.width > 1) ? make(40, 12, { LINES: ['S', 12], ZERO: ['S', 32] }) : ends(36, 8);
    case 'capacitor':
      return ends(16, 8);
    case 'electrolytic':
      return cell.partValue?.startsWith('470') ? ends(48, 48) : ends(40, 40);
    case 'crystal':
      return ends(56, 24);
    case 'led':
      return ends(24, 16);
    case 'switch': {
      const out = cell.ports.find((p) => p.name === 'OUT')?.width ?? 1;
      if (cell.partValue?.startsWith('push')) {
        return make(32, 32, { PLUS: ['N', 16], OUT: ['E', 16] });
      }
      const w = Math.max(36, 16 + out * 12);
      return make(w, 32, { PLUS: ['N', 8], ZERO: ['N', 16], MINUS: ['N', 24], OUT: ['S', Math.round(w / 2 / GRID) * GRID] });
    }
    case 'regulator':
      return make(44, 52, { IN: ['S', 12], ZERO: ['S', 24], OUT: ['S', 32] });
    case 'connector':
      if (cell.partValue?.includes('DIN')) {
        return make(52, 52, { ZERO: ['S', 24], RED: ['W', 12], GREEN: ['W', 20], BLUE: ['W', 28], SYNC: ['W', 36] });
      }
      return cell.partValue?.includes('20-pin') ? make(104, 24, { ZERO: ['N', 16], DATA: ['N', 40], CONTROL: ['N', 72] }) : row(cell.partValue?.includes('socket') ? 32 : 16, cell.name === 'J_DEBUG' ? 'S' : 'N');
    default:
      return cell.name in CONTACTS ? row(24, 'N', GRID) : ends(36, 16);
  }
}

/** Turns an outline by quarter turns to the right. */
function turned(outline: Outline, turns: number): Outline {
  let { w, h, pins } = outline;
  for (let i = 0; i < turns; i++) {
    const high = h;
    pins = pins.map((p) => ({ ...p, side: ({ W: 'N', N: 'E', E: 'S', S: 'W' } as const)[p.side], x: high - p.y, y: p.x }));
    [w, h] = [h, w];
  }
  return { w, h, pins };
}

/** C41 and C42 are the capacitors of U4. */
function bypass(name: string): [number, number, number] | null {
  const match = /^c(\d+)([12])$/.exec(name);
  const chip = match ? CHIPS[`u${match[1]}`] : undefined;
  if (!match || !chip) {
    return null;
  }
  const [x, y, turn] = chip.caps;
  const step = match[2] === '2' ? 32 : 0;
  return turn % 2 === 0 ? [x + step, y, turn] : [x, y + step, turn];
}

/** Parts that the floor plan does not know line up below the board. */
class Strays {
  private count = 0;

  next(): [number, number, number] {
    const at = this.count++;
    return [16 + (at % 12) * 108, BOARD.h + 8 + Math.floor(at / 12) * 72, 0];
  }
}

interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

const isFree = (g: Geometry, taken: Box[], box: Box): boolean =>
  box.x > 2 &&
  box.y > 2 &&
  box.x + box.w < g.w - 2 &&
  box.y + box.h < g.h - 2 &&
  !g.nodes.some((n) => n.x < box.x + box.w && box.x < n.x + n.w && n.y < box.y + box.h && box.y < n.y + n.h) &&
  !taken.some((t) => t.x < box.x + box.w && box.x < t.x + t.w && t.y < box.y + box.h && box.y < t.y + t.h) &&
  !g.wires.some((w) => {
    const half = (w.width * PITCH) / 2;
    return crosses(w.points, { x: box.x - half, y: box.y - half, w: box.w + 2 * half, h: box.h + 2 * half });
  });

/** The printed name of each small part, where neither traces nor other parts hide it. */
function references(cell: CellDto, g: Geometry): BoardArt['refs'] {
  const taken: Box[] = Object.values(CAPTIONS).map((c) => ({ x: c.x, y: c.y - 10, w: c.room, h: 12 }));
  const refs: BoardArt['refs'] = [];
  g.nodes.forEach((node) => {
    const name = cell.instances![node.instance]!.name;
    if (name in CHIPS || /^c\d+[12]$/.test(name) || !/^[a-z]+\d+$/.test(name)) {
      return;
    }
    const text = name.toUpperCase();
    const w = text.length * 5 + 2;
    const h = 8;
    const [cx, cy] = [node.x + node.w / 2, node.y + node.h / 2];
    const spots: [number, number][] = [
      [cx, node.y - 6],
      [cx, node.y + node.h + 6],
      [node.x + node.w + w / 2 + 3, cy],
      [node.x - w / 2 - 3, cy],
      [cx, node.y - 14],
      [cx, node.y + node.h + 14],
      [node.x + node.w + w / 2 + 10, cy],
      [node.x - w / 2 - 10, cy],
    ];
    const spot = spots.find(([x, y]) => isFree(g, taken, { x: x - w / 2, y: y - h / 2, w, h }));
    if (spot) {
      refs.push({ text, x: spot[0], y: spot[1] });
      taken.push({ x: spot[0] - w / 2, y: spot[1] - h / 2, w, h });
    }
  });
  return refs;
}

/** Attaches each printed bus name to a trace of that bus, for its value and its filter. */
function captions(cell: CellDto, g: Geometry): BoardArt['captions'] {
  return Object.entries(CAPTIONS).flatMap(([name, caption]) => {
    const net = cell.nets!.find((n) => n.name === name);
    const wire = net ? g.wires.findIndex((w) => w.net === net.id && w.width === net.width) : -1;
    return wire < 0 ? [] : [{ wire, ...caption }];
  });
}
