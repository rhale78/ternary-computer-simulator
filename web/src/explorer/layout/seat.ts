import type { CellDto } from '../../net/protocol';
import { spreadThickness } from './labels';
import type { Die, Geometry, Outline, Pin, Side, Spread } from './types';

/** Share of the package that the die may take in each direction. */
const SHARE = 0.8;

/**
 * Puts the drawing of a chip's inside, the die, into the middle of its package and ties the legs to the edge of the
 * die. The result has the shape of the package, so the traces of the board go on exactly where the legs are.
 * @param wall Length of the legs, in units of the package; the body begins behind them.
 * @param across For a leg with several trits: the direction in which the trits follow each other.
 */
export function seat(cell: CellDto, inside: Geometry, chip: Outline, pitch: number, wall: number, across: (pin: Pin) => [number, number]): Geometry {
  const scale = Math.max(inside.w / ((chip.w - 2 * wall) * SHARE), inside.h / ((chip.h - 2 * wall) * SHARE));
  const w = chip.w * scale;
  const h = chip.h * scale;
  const ox = (w - inside.w) / 2;
  const oy = (h - inside.h) / 2;
  const move = (points: number[]): number[] => points.map((v, i) => v + (i % 2 === 0 ? ox : oy));
  const bonds = chip.pins.flatMap((pin): Die['bonds'] => {
    const pad = inside.ports.find((p) => p.port === pin.port);
    const net = cell.portNets?.[pin.port];
    if (!pad || net === undefined) {
      return [];
    }
    const [dx, dy] = across(pin);
    const leg: Spread = { x: pin.x * scale, y: pin.y * scale, dx: dx * pitch * scale, dy: dy * pitch * scale };
    const step = spreadThickness(pin.width) / pin.width;
    const order = padOrder(inside, pad);
    const edge: Spread = { x: pad.x + ox, y: pad.y + oy, dx: order[0] * step, dy: order[1] * step };
    return [{ port: pin.port, side: pin.side, net, first: cell.nets!.find((n) => n.id === net)!.offset, count: pin.width, leg, pad: edge, around: cornersBetween(pin.side, pad.side, leg, edge, w, h), lane: 0 }];
  });
  const round = bonds.filter((b) => b.around.length > 0);
  round.forEach((bond, i) => (bond.lane = 0.1 + (0.75 * (i + 0.5)) / round.length));
  return {
    ...inside,
    w,
    h,
    ports: inside.ports.map((p) => ({ ...p, x: p.x + ox, y: p.y + oy })),
    nodes: inside.nodes.map((n) => ({ ...n, x: n.x + ox, y: n.y + oy })),
    wires: inside.wires.map((wire) => ({ ...wire, points: move(wire.points) })),
    bars: inside.bars.map((b) => ({ ...b, x: b.x + ox, y: b.y + oy })),
    dots: inside.dots.map((v, i) => (i % 3 === 0 ? v : v + (i % 3 === 1 ? ox : oy))),
    labels: inside.labels.map((l) => ({ ...l, x: l.x + ox, y: l.y + oy })),
    die: { x: ox, y: oy, w: inside.w, h: inside.h, wall: wall * scale, bonds },
  };
}

export interface LegName {
  port: string;
  side: Side;
  /** Where the text begins: at the wall, on the line half a gap before the first trit of the leg. */
  x: number;
  y: number;
  /** Free height for the text. */
  room: number;
  /** How far the wires beside the text run straight. */
  straight: number;
}

/** Places for the names of the legs within an open package. The text runs along the wires, which are straight there. */
export function legNames(seated: Pick<Geometry, 'w' | 'h' | 'die'>): LegName[] {
  const { wall, bonds } = seated.die!;
  return bonds.map(({ port, side, leg, count }) => {
    const level = side === 'W' || side === 'E';
    const at = level ? leg.y : leg.x;
    const first = (one: { leg: Spread; count: number }): number => (level ? one.leg.y : one.leg.x) - (Math.abs(level ? one.leg.dy : one.leg.dx) * (one.count - 1)) / 2;
    const last = (one: { leg: Spread; count: number }): number => 2 * (level ? one.leg.y : one.leg.x) - first(one);
    const start = first({ leg, count });
    const before = Math.max(0, ...bonds.filter((b) => b.side === side && (level ? b.leg.y : b.leg.x) < at).map(last));
    const room = start - before;
    const middle = start - Math.min(room / 2, wall * 0.18);
    return { port, side, x: level ? (side === 'W' ? wall : seated.w - wall) : middle, y: level ? middle : side === 'N' ? wall : seated.h - wall, room, straight: straightRun(wall, level ? seated.die!.x : seated.die!.y) };
  });
}

/** Direction in which the trits of a bus lie side by side where it meets a pin. */
export function padOrder(g: Geometry, pin: { x: number; y: number; side: Pin['side'] }): [number, number] {
  for (const { points: p, width } of g.wires) {
    if (width === 1) {
      continue;
    }
    const n = p.length;
    const turn = strandOrder(p);
    if (Math.abs(p[0]! - pin.x) < 0.01 && Math.abs(p[1]! - pin.y) < 0.01) {
      return [-Math.sign(p[3]! - p[1]!) * turn || 0, Math.sign(p[2]! - p[0]!) * turn || 0];
    }
    if (Math.abs(p[n - 2]! - pin.x) < 0.01 && Math.abs(p[n - 1]! - pin.y) < 0.01) {
      return [-Math.sign(p[n - 1]! - p[n - 3]!) * turn || 0, Math.sign(p[n - 2]! - p[n - 4]!) * turn || 0];
    }
  }
  return pin.side === 'W' || pin.side === 'E' ? [0, 1] : [-1, 0];
}

/** Trit 0 lies on top of a wire that starts to the right, and stays there when the wire is drawn from its other end. */
export const strandOrder = (p: ArrayLike<number>): number => (p[2]! - p[0]! > 0.01 || p[3]! - p[1]! > 0.01 ? 1 : -1);

/** Corners of the die in the order of the clock, each between the side with its number and the next one. */
const ROUND: Side[] = ['N', 'E', 'S', 'W'];
const CORNERS: [number, number][] = [[1, 0], [1, 1], [0, 1], [0, 0]];

/** The corners that a wire passes on its shorter way around the die, as shares of width and height. */
function cornersBetween(from: Side, to: Side, leg: Spread, pad: Spread, w: number, h: number): [number, number][] {
  const [a, b] = [ROUND.indexOf(from), ROUND.indexOf(to)];
  const steps = (b - a + 4) % 4;
  const clockwise = Array.from({ length: steps }, (_, i) => CORNERS[(a + i) % 4]!);
  const back = Array.from({ length: (4 - steps) % 4 }, (_, i) => CORNERS[(a + 3 - i) % 4]!);
  const length = (list: [number, number][]): number => {
    const points = [[leg.x, leg.y], ...list.map(([x, y]) => [x * w, y * h]), [pad.x, pad.y]];
    return points.slice(1).reduce((sum, p, i) => sum + Math.hypot(p[0]! - points[i]![0]!, p[1]! - points[i]![1]!), 0);
  };
  return steps === 0 || length(clockwise) <= length(back) ? clockwise : back;
}

/** How far a wire goes straight behind the wall, where the name of the leg stands. In a flat socket the die lies close to the wall, and the wire has to turn before it. */
const straightRun = (wall: number, room: number): number => Math.min(wall * 1.1, 0.6 * (room - wall));

/** The way of one trit from its leg to the edge of the die: x, y, x, y ... It never runs over the die. */
export function bondPath(seated: Pick<Geometry, 'w' | 'h' | 'die'>, bond: Die['bonds'][number], trit: number): number[] {
  const { w, h } = seated;
  const die = seated.die!;
  const { leg, pad, count, around, lane } = bond;
  const i = trit - (count - 1) / 2;
  const [x, y] = [leg.x + leg.dx * i, leg.y + leg.dy * i];
  const [dx, dy] = leg.x < 1 ? [1, 0] : leg.x > w - 1 ? [-1, 0] : leg.y < 1 ? [0, 1] : [0, -1];
  const turn = (room: number): number => die.wall + straightRun(die.wall, room);
  const inner = turn(dx !== 0 ? die.x : die.y);
  // The strands of a bus stay together at a corner; every bus has a lane of its own.
  const share = lane + (0.1 * i) / count;
  const [mx, my] = [die.x, die.y].map((room) => turn(room) + (room - turn(room)) * share) as [number, number];
  const corners = around.flatMap(([right, low]) => [right === 1 ? w - mx : mx, low === 1 ? h - my : my]);
  return [x, y, x + dx * inner, y + dy * inner, ...corners, pad.x + pad.dx * i, pad.y + pad.dy * i];
}
