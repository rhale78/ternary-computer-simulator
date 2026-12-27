import type { CellDto } from '../../net/protocol';
import type { Core } from './arrange';
import type { GeoNode, GeoWire, Outline, Pin } from './types';

const LANE = 14;
const EDGE = 22;

interface Feed {
  pin: Pin;
  trits: number;
  net: number;
  offset: number;
  /** One line for all copies instead of one trit each. */
  shared: boolean;
}

/**
 * A cell repeated once per trit is drawn as a tidy grid instead of being handed to ELK: buses run along the top and
 * bottom, a branch runs down beside every column, and each copy taps its own trit.
 */
export function arrangeRepeated(cell: CellDto, part: Outline): Core {
  const count = cell.instances!.length;
  const feeds = (side: Pin['side']): Feed[] =>
    part.pins
      .filter((pin) => pin.side === side)
      .map((pin) => {
        const net = cell.nets![cell.portNets![pin.port]!]!;
        return { pin, trits: net.width, net: net.id, offset: net.offset, shared: net.width === 1 && count > 1 };
      });
  const west = feeds('W');
  const north = feeds('N');
  const south = feeds('S');
  const east = feeds('E');
  const fromTop = [...north, ...west];

  const pitchX = part.w + (fromTop.length + south.length + east.length + 2) * LANE;
  const gapTop = north.length > 0 ? LANE + 4 : 0;
  const gapBottom = south.length * LANE;
  const pitchY = part.h + gapTop + gapBottom + 20;
  const rows = bestRows(count, pitchX, pitchY);
  const columns = Math.ceil(count / rows);

  const top = EDGE + fromTop.length * LANE + 10;
  const bottom = top + rows * pitchY;
  const w = columns * pitchX + 2 * EDGE;
  const h = bottom + (east.length + south.length) * LANE + EDGE;

  const nodes: GeoNode[] = [];
  const wires: GeoWire[] = [];
  const dots: number[] = [];
  const ports: Pin[] = [];
  const nodeX = (column: number): number => EDGE + column * pitchX + (fromTop.length + south.length + 1) * LANE;
  const nodeY = (row: number): number => top + row * pitchY + gapTop;
  for (let i = 0; i < count; i++) {
    nodes.push({ instance: i, x: nodeX(Math.floor(i / rows)), y: nodeY(i % rows), w: part.w, h: part.h, pins: part.pins.map((p) => ({ ...p })) });
  }

  /** One bus: its lane, a branch per column, a tap per copy. */
  const run = (feed: Feed, laneY: number, branchX: (column: number) => number, tapPoints: (node: GeoNode, x: number) => number[], start: [number, number]): void => {
    const outward = feed.pin.side === 'E';
    const add = (trits: [number, number], points: number[]): number => {
      wires.push({ net: feed.net, trits: [trits], width: trits[1], points: outward ? reversed(points) : points });
      return wires.length - 1;
    };
    const nearX = branchX(0);
    const farX = branchX(columns - 1);
    const bus: [number, number] = [feed.offset, feed.trits];
    const lane = start[1] === laneY
      ? add(bus, [start[0], laneY, outward ? nearX : farX, laneY])
      : add(bus, [start[0], start[1], start[0], laneY, farX, laneY]);
    if (start[1] !== laneY && nearX < start[0]) {
      add(bus, [start[0], laneY, nearX, laneY]);
      dots.push(lane, start[0], laneY);
    }
    for (let c = 0; c < columns; c++) {
      const first = c * rows;
      const members = nodes.slice(first, first + rows);
      const x = branchX(c);
      const taps = members.map((node) => tapPoints(node, x));
      const ends = taps.map((t) => t[1]!);
      const far = laneY <= Math.min(...ends) ? Math.max(...ends) : Math.min(...ends);
      const branch = add(feed.shared ? [feed.offset, 1] : [feed.offset + first, members.length], [x, laneY, x, far]);
      if (x !== farX && (outward ? x !== nearX : x !== nearX || start[0] < nearX)) {
        dots.push(lane, x, laneY);
      }
      taps.forEach((points, i) => {
        add([feed.offset + (feed.shared ? 0 : first + i), 1], points);
        if (points[1] !== far) {
          dots.push(branch, x, points[1]!);
        }
      });
    }
  };

  fromTop.forEach((feed, i) => {
    const laneY = EDGE + i * LANE;
    const isNorth = feed.pin.side === 'N';
    const portX = isNorth ? w * 0.5 + i * 2 * LANE : 0;
    ports.push({ port: feed.pin.port, side: feed.pin.side, x: portX, y: isNorth ? 0 : laneY, width: feed.trits });
    run(
      feed,
      laneY,
      (c) => nodeX(c) - (fromTop.length - i) * LANE,
      (node, x) => (isNorth ? [x, node.y - 9, node.x + feed.pin.x, node.y - 9, node.x + feed.pin.x, node.y] : [x, node.y + feed.pin.y, node.x, node.y + feed.pin.y]),
      [portX, isNorth ? 0 : laneY],
    );
  });
  south.forEach((feed, i) => {
    const laneY = bottom + (east.length + i) * LANE;
    const portX = w * 0.4 + i * 3 * LANE;
    ports.push({ port: feed.pin.port, side: 'S', x: portX, y: h, width: feed.trits });
    run(
      feed,
      laneY,
      (c) => nodeX(c) - (fromTop.length + i + 1) * LANE,
      (node, x) => {
        const y = node.y + node.h + (i + 0.7) * LANE;
        return [x, y, node.x + feed.pin.x, y, node.x + feed.pin.x, node.y + node.h];
      },
      [portX, h],
    );
  });
  east.forEach((feed, i) => {
    const laneY = bottom + i * LANE;
    ports.push({ port: feed.pin.port, side: 'E', x: w, y: laneY, width: feed.trits });
    run(
      feed,
      laneY,
      (c) => nodeX(c) + part.w + (i + 1) * LANE,
      (node, x) => [x, node.y + feed.pin.y, node.x + node.w, node.y + feed.pin.y],
      [w, laneY],
    );
  });
  return { w, h, ports, nodes, wires, bars: [], dots };
}

/** Rows that bring the grid closest to a comfortable landscape shape; groups of three and nine are preferred. */
function bestRows(count: number, pitchX: number, pitchY: number): number {
  let best = count;
  let bestScore = Infinity;
  for (let rows = 1; rows <= count; rows++) {
    const columns = Math.ceil(count / rows);
    const aspect = (columns * pitchX + 60) / (rows * pitchY + 80);
    const uneven = columns * rows - count;
    const score = Math.abs(Math.log(aspect / 1.5)) + uneven * 0.25 + (rows % 3 === 0 ? 0 : 0.35);
    if (score < bestScore) {
      bestScore = score;
      best = rows;
    }
  }
  return best;
}

function reversed(points: number[]): number[] {
  const result: number[] = [];
  for (let i = points.length - 2; i >= 0; i -= 2) {
    result.push(points[i]!, points[i + 1]!);
  }
  return result;
}
