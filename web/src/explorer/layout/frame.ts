import type { CellDto } from '../../net/protocol';
import type { Core } from './arrange';
import { PIN_PITCH } from './outline';
import type { GeoWire, Geometry, Outline, Pin, Side } from './types';

const LANE = 7;
/** Straight run behind each pin, where its name goes. */
const NAME_ROOM = 34;
/** Share of the top edge that is kept free of pins for the title. */
const TITLE_SHARE = 0.42;
const FLATTEST = 2.5;
const TALLEST = 0.62;
/** The registers between the stages stand as bars between them. */
const BAR = 0.36;

/**
 * Chooses the size of the box from its pins, title and contents, then surrounds the drawing with a margin in which
 * every wire is led from its pin on the border to where the inside wants it. Box and inside get the same shape, so
 * zooming in turns one into the other without a jump.
 */
export function frame(cell: CellDto, core: Core): { outline: Outline; inside: Geometry } {
  const bySide = (side: Side): Pin[] => core.ports.filter((p) => p.side === side).sort((a, b) => (side === 'W' || side === 'E' ? a.y - b.y : a.x - b.x));
  const sides: Record<Side, Pin[]> = { W: bySide('W'), E: bySide('E'), N: bySide('N'), S: bySide('S') };
  const lanes = (side: Side): number => Math.min(sides[side].length, 12) * LANE;
  const left = 12 + (sides.W.length > 0 ? NAME_ROOM : 0) + lanes('W');
  const right = 12 + (sides.E.length > 0 ? NAME_ROOM : 0) + lanes('E');
  let above = Math.max(26, core.h * 0.07) + (sides.N.length > 0 ? 16 : 0) + lanes('N');
  let below = 12 + (sides.S.length > 0 ? 18 : 0) + lanes('S');
  let w = core.w + left + right;
  let h = core.h + above + below;
  let shiftX = left;
  const tallest = cell.ports.some((p) => p.name.startsWith('NEXT_')) && cell.name.endsWith('Register') ? BAR : TALLEST;
  if (w / h > FLATTEST) {
    const extra = w / FLATTEST - h;
    above += extra / 2;
    below += extra / 2;
    h += extra;
  } else if (w / h < tallest) {
    const extra = h * tallest - w;
    shiftX += extra / 2;
    w += extra;
  }

  const outer = boxSize(cell, sides, w / h);
  const scale = w / outer.w;
  const pitch = PIN_PITCH * scale;

  const wires: GeoWire[] = core.wires.map((wire) => ({ ...wire, points: wire.points.map((v, i) => (i % 2 === 0 ? v + shiftX : v + above)) }));
  const ports: Pin[] = [];
  const place = (side: Side, from: number, to: number, titleEnd: number): void => {
    const pins = sides[side];
    const vertical = side === 'W' || side === 'E';
    const want = pins.map((p) => (vertical ? p.y + above : p.x + shiftX));
    const at = spread(want, pitch, titleEnd, (vertical ? h : w) - pitch * 0.7);
    const tracks = trackOrder(at, want, pitch);
    const count = Math.max(...tracks, 0);
    pins.forEach((pin, i) => {
      const port: Pin = {
        port: pin.port,
        side,
        width: pin.width,
        x: vertical ? (side === 'W' ? 0 : w) : at[i]!,
        y: vertical ? at[i]! : side === 'N' ? 0 : h,
      };
      ports.push(port);
      // Tracks run from the border side (from) toward the drawing (to).
      const track = from + ((to - from) * tracks[i]!) / (count + 1);
      const inner: [number, number] = [pin.x + shiftX, pin.y + above];
      const straight = Math.abs(at[i]! - want[i]!) < 0.01;
      const lead = straight
        ? [port.x, port.y]
        : vertical
          ? [port.x, port.y, track, port.y, track, inner[1]]
          : [port.x, port.y, port.x, track, inner[0], track];
      for (const wire of wires) {
        extend(wire.points, inner, lead);
      }
    });
  };
  place('W', NAME_ROOM, shiftX - 2, Math.min(above * 0.8, h * 0.2));
  place('E', w - NAME_ROOM, shiftX + core.w + 2, Math.min(above * 0.8, h * 0.2));
  place('N', above - lanes('N') - 6, above - 2, w * TITLE_SHARE);
  place('S', h - 18, above + core.h + 2, w * 0.12);

  const inside: Geometry = {
    cell: cell.name,
    w,
    h,
    ports,
    nodes: core.nodes.map((n) => ({ ...n, x: n.x + shiftX, y: n.y + above })),
    wires: wires.map((wire) => ({ ...wire, points: simplify(wire.points) })),
    bars: core.bars.map((b) => ({ ...b, x: b.x + shiftX, y: b.y + above })),
    dots: core.dots.map((v, i) => (i % 3 === 1 ? v + shiftX : i % 3 === 2 ? v + above : v)),
    labels: [],
  };
  const outline: Outline = { w: outer.w, h: outer.h, pins: ports.map((p) => ({ ...p, x: p.x / scale, y: p.y / scale })) };
  return { outline, inside };
}

function boxSize(cell: CellDto, sides: Record<Side, Pin[]>, aspect: number): { w: number; h: number } {
  const tall = (Math.max(sides.W.length, sides.E.length) + 1.2) * PIN_PITCH + 14;
  const wide = Math.max(
    ((sides.N.length + 0.8) * PIN_PITCH) / (1 - TITLE_SHARE),
    ((sides.S.length + 1) * PIN_PITCH) / 0.85,
    Math.min(cell.title.length, 22) * 5.4 + 20,
  );
  const parts = cell.instances?.length ?? 0;
  const area = 4200 + 2600 * Math.log2(1 + parts);
  const h = Math.max(tall, wide / aspect, Math.sqrt(area / aspect));
  return { w: h * aspect, h };
}

/** Moves positions as little as possible so that neighbours are at least pitch apart. Keeps the order. */
export function spread(want: number[], pitch: number, low: number, high: number): number[] {
  const n = want.length;
  if (n === 0) {
    return [];
  }
  const room = high - low;
  const step = n > 1 ? Math.min(pitch, room / (n - 1)) : 0;
  // Isotonic regression on the positions with the minimum distance taken out.
  const blocks: { sum: number; count: number }[] = [];
  want.forEach((value, i) => {
    blocks.push({ sum: value - i * step, count: 1 });
    while (blocks.length > 1) {
      const last = blocks.at(-1)!;
      const before = blocks.at(-2)!;
      if (before.sum / before.count <= last.sum / last.count) {
        break;
      }
      before.sum += last.sum;
      before.count += last.count;
      blocks.pop();
    }
  });
  const result: number[] = [];
  for (const block of blocks) {
    for (let i = 0; i < block.count; i++) {
      const base = Math.min(Math.max(block.sum / block.count, low), high - (n - 1) * step);
      result.push(base + result.length * step);
    }
  }
  return result;
}

/**
 * Tracks for the jogs in a margin, numbered from the border inwards from 1. Among neighbours that move the same way,
 * the one in front has to turn first; then no two leads cross.
 */
export function trackOrder(from: number[], to: number[], pitch: number): number[] {
  const tracks = from.map(() => 1);
  for (let i = from.length - 2; i >= 0; i--) {
    // Moving down: the lower neighbour turns first when its start lies within this one's jog.
    if (to[i]! > from[i]! && to[i + 1]! > from[i + 1]! && from[i + 1]! < to[i]! + pitch * 0.2) {
      tracks[i] = tracks[i + 1]! + 1;
    }
  }
  for (let i = 1; i < from.length; i++) {
    if (to[i]! < from[i]! && to[i - 1]! < from[i - 1]! && from[i - 1]! > to[i]! - pitch * 0.2) {
      tracks[i] = tracks[i - 1]! + 1;
    }
  }
  return tracks;
}

/** Puts the lead in front of (or behind) a wire that ends at the inner pin position. */
function extend(points: number[], inner: [number, number], lead: number[]): void {
  if (near(points[0]!, inner[0]) && near(points[1]!, inner[1])) {
    points.unshift(...lead);
  }
  if (near(points.at(-2)!, inner[0]) && near(points.at(-1)!, inner[1])) {
    for (let i = lead.length - 2; i >= 0; i -= 2) {
      points.push(lead[i]!, lead[i + 1]!);
    }
  }
}

const near = (a: number, b: number): boolean => Math.abs(a - b) < 0.01;

/** Drops repeated points and points in the middle of a straight piece. */
export function simplify(p: number[]): number[] {
  const result: number[] = [];
  for (let i = 0; i < p.length; i += 2) {
    const [x, y] = [p[i]!, p[i + 1]!];
    const n = result.length;
    if (n >= 2 && near(result[n - 2]!, x) && near(result[n - 1]!, y)) {
      continue;
    }
    if (n >= 4) {
      const sameX = near(result[n - 4]!, result[n - 2]!) && near(result[n - 2]!, x);
      const sameY = near(result[n - 3]!, result[n - 1]!) && near(result[n - 1]!, y);
      if (sameX || sameY) {
        result[n - 2] = x;
        result[n - 1] = y;
        continue;
      }
    }
    result.push(x, y);
  }
  return result;
}
