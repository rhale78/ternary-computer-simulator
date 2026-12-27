import type { CellDto, NetSlice } from '../../net/protocol';
import type { Core } from './arrange';
import { tritRoots } from './netlist';
import type { GeoNode, GeoWire, Outline, Pin } from './types';

const LANE = 14;
const EDGE = 22;

/** Pins of the repeated part, by the way they are wired. */
interface Wiring {
  /** Inputs that take one trit each from a bus of the module. */
  taps: { pin: Pin; port: string; first: number }[];
  /** Outputs that give one trit each to a bus of the module. */
  gives: { pin: Pin; port: string; first: number }[];
  /** Output of one part and input of the next. */
  from: Pin;
  to: Pin;
  /** Ports of the module at both ends of the chain. */
  start: string;
  end: string;
}

/**
 * A row of equal parts in which each one hands something to the next, such as the carry of an adder. It reads like a
 * text: rows from left to right, buses above and below each row, and the carry goes on at the start of the next row.
 * Null when the module is wired in another way.
 */
export function arrangeChain(cell: CellDto, part: Outline): Core | null {
  const wiring = wiringOf(cell, part);
  if (!wiring) {
    return null;
  }
  const { taps, gives, from, to, start, end } = wiring;
  const count = cell.instances!.length;
  const netOf = (port: string) => cell.nets![cell.portNets![port]!]!;

  const pitchX = part.w + (taps.length + gives.length + 3) * LANE;
  const above = taps.length * LANE + 10;
  const below = 10 + gives.length * LANE;
  const pitchY = above + part.h + below + 2 * LANE;
  const columns = bestColumns(count, pitchX, pitchY);
  const rows = Math.ceil(count / columns);
  const left = EDGE + taps.length * LANE;
  const nodeX = (i: number): number => left + (i % columns) * pitchX + (taps.length + 1) * LANE;
  const laneY = (row: number, k: number): number => EDGE + row * pitchY + k * LANE;
  const nodeY = (i: number): number => EDGE + Math.floor(i / columns) * pitchY + above;
  const giveY = (row: number, k: number): number => nodeY(row * columns) + part.h + 10 + k * LANE;
  const right = left + columns * pitchX + LANE;
  const w = right + gives.length * LANE + EDGE;
  const h = giveY(rows - 1, gives.length - 1) + EDGE;

  const nodes: GeoNode[] = cell.instances!.map((_, i) => ({ instance: i, x: nodeX(i), y: nodeY(i), w: part.w, h: part.h, pins: part.pins.map((p) => ({ ...p })) }));
  const wires: GeoWire[] = [];
  const dots: number[] = [];
  const ports: Pin[] = [];
  const add = (net: number, first: number, width: number, points: number[]): number => {
    wires.push({ net, trits: [[first, width]], width, points });
    return wires.length - 1;
  };
  const inRow = (row: number): [number, number] => [row * columns, Math.min(columns, count - row * columns)];

  taps.forEach(({ pin, port, first }, k) => {
    const net = netOf(port);
    const trunk = EDGE + (taps.length - 1 - k) * LANE;
    ports.push({ port, side: 'W', x: 0, y: laneY(0, k), width: net.width });
    const last = laneY(rows - 1, k);
    const down = add(net.id, net.offset, net.width, rows > 1 ? [0, laneY(0, k), trunk, laneY(0, k), trunk, last] : [0, last, trunk, last]);
    for (let row = 0; row < rows; row++) {
      const [begin, members] = inRow(row);
      const y = laneY(row, k);
      const tapX = (i: number): number => nodeX(i) - (taps.length + 1 - k) * LANE;
      const lane = add(net.id, net.offset + first + begin, members, [trunk, y, tapX(begin + members - 1), y]);
      if (row < rows - 1) {
        dots.push(down, trunk, y);
      }
      for (let i = begin; i < begin + members; i++) {
        add(net.id, net.offset + first + i, 1, [tapX(i), y, tapX(i), nodeY(i) + pin.y, nodeX(i), nodeY(i) + pin.y]);
        if (i < begin + members - 1) {
          dots.push(lane, tapX(i), y);
        }
      }
    }
  });

  gives.forEach(({ pin, port, first }, k) => {
    const net = netOf(port);
    const trunk = right + k * LANE;
    const last = giveY(rows - 1, k);
    const up = add(net.id, net.offset, net.width, rows > 1 ? [trunk, giveY(0, k), trunk, last, w, last] : [trunk, last, w, last]);
    for (let row = 0; row < rows; row++) {
      const [begin, members] = inRow(row);
      const y = giveY(row, k);
      const tapX = (i: number): number => nodeX(i) + part.w + (k + 1) * LANE;
      const lane = add(net.id, net.offset + first + begin, members, [tapX(begin), y, trunk, y]);
      if (row > 0) {
        dots.push(up, trunk, y);
      }
      for (let i = begin; i < begin + members; i++) {
        add(net.id, net.offset + first + i, 1, [nodeX(i) + part.w, nodeY(i) + pin.y, tapX(i), nodeY(i) + pin.y, tapX(i), y]);
        if (i > begin) {
          dots.push(lane, tapX(i), y);
        }
      }
    }
    ports.push({ port, side: 'E', x: w, y: last, width: net.width });
  });

  // The chain itself.
  const enter = nodeY(0) + to.y;
  ports.push({ port: start, side: 'W', x: 0, y: enter, width: 1 });
  add(netOf(start).id, netOf(start).offset, 1, [0, enter, nodeX(0), enter]);
  for (let i = 1; i < count; i++) {
    const [net, offset] = cell.instances![i]!.connections[to.port]![0]!;
    const x1 = nodeX(i - 1) + part.w;
    const y1 = nodeY(i - 1) + from.y;
    const [x2, y2] = [nodeX(i), nodeY(i) + to.y];
    const near = x2 - LANE;
    const trit = cell.nets![net]!.offset + offset;
    if (i % columns !== 0) {
      add(net, trit, 1, y1 === y2 ? [x1, y1, x2, y2] : [x1, y1, near, y1, near, y2, x2, y2]);
    } else {
      const out = x1 + (gives.length + 1) * LANE;
      const between = laneY(Math.floor(i / columns), 0) - 1.5 * LANE;
      add(net, trit, 1, [x1, y1, out, y1, out, between, near, between, near, y2, x2, y2]);
    }
  }
  const leave = nodeY(count - 1) + from.y;
  add(netOf(end).id, netOf(end).offset, 1, [nodeX(count - 1) + part.w, leave, w, leave]);
  ports.push({ port: end, side: 'E', x: w, y: leave, width: 1 });
  return { w, h, ports, nodes, wires, bars: [], dots };
}

function wiringOf(cell: CellDto, part: Outline): Wiring | null {
  const instances = cell.instances!;
  if (instances.length < 4 || instances.some((i) => i.cell !== instances[0]!.cell) || part.pins.some((p) => p.width !== 1 || p.side === 'N' || p.side === 'S')) {
    return null;
  }
  const roots = tritRoots(cell);
  const rootOf = ([net, first]: NetSlice): number => roots[cell.nets![net]!.offset + first]!;
  const tritsOf = (port: string): number[] => instances.map((i) => (i.connections[port]?.[0] ? rootOf(i.connections[port][0]) : -1));
  const outside = new Map<number, { port: string; index: number; width: number; direction: string }>();
  for (const port of cell.ports) {
    const net = cell.nets![cell.portNets![port.name]!]!;
    for (let i = 0; i < port.width; i++) {
      outside.set(roots[net.offset + i]!, { port: port.name, index: i, width: port.width, direction: port.direction });
    }
  }
  /** The bus that a pin follows trit by trit. */
  const busOf = (trits: number[]): { port: string; first: number } | null => {
    const start = outside.get(trits[0]!);
    return start && trits.every((t, i) => outside.get(t)?.port === start.port && outside.get(t)?.index === start.index + i) ? { port: start.port, first: start.index } : null;
  };
  const taps: Wiring['taps'] = [];
  const gives: Wiring['gives'] = [];
  const loose: { pin: Pin; trits: number[] }[] = [];
  for (const pin of part.pins) {
    const trits = tritsOf(pin.port);
    const bus = busOf(trits);
    if (bus) {
      (pin.side === 'W' ? taps : gives).push({ pin, ...bus });
    } else {
      loose.push({ pin, trits });
    }
  }
  const to = loose.find((l) => l.pin.side === 'W');
  const from = loose.find((l) => l.pin.side === 'E');
  if (loose.length !== 2 || !to || !from || taps.length === 0 || gives.length === 0) {
    return null;
  }
  const start = outside.get(to.trits[0]!);
  const end = outside.get(from.trits.at(-1)!);
  const linked = to.trits.every((t, i) => i === 0 || t === from.trits[i - 1]);
  if (!linked || start?.width !== 1 || start.direction !== 'in' || end?.width !== 1 || taps.length + gives.length + 2 !== cell.ports.length) {
    return null;
  }
  return { taps, gives, from: from.pin, to: to.pin, start: start.port, end: end.port };
}

/** Full rows in a landscape shape; groups of three and nine are preferred. */
function bestColumns(count: number, pitchX: number, pitchY: number): number {
  let best = count;
  let bestScore = Infinity;
  for (let columns = 2; columns <= count; columns++) {
    const rows = Math.ceil(count / columns);
    const score = Math.abs(Math.log((columns * pitchX) / (rows * pitchY) / 1.6)) + (columns * rows - count) * 0.25 + (columns % 3 === 0 ? 0 : 0.35);
    if (score < bestScore) {
      bestScore = score;
      best = columns;
    }
  }
  return best;
}
