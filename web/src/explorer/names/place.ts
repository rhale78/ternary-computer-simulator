import type { CellDto } from '../../net/protocol';
import { sheetMarks, wirePixels } from '../layout/labels';
import { tritRoots } from '../layout/netlist';
import type { GeoWire, Geometry } from '../layout/types';
import { nameOfTrits, pinText, type WireName } from './words';

/** A name in the drawing. Lengths are in units of the drawing; the text keeps its size in pixels. */
export interface NameTag {
  wire: number;
  text: string;
  /** Middle of the box. */
  x: number;
  y: number;
  /** Size of the box as it stands on the screen: a turned name is higher than wide. */
  w: number;
  h: number;
  /** Written upwards, along a vertical piece. */
  turn: boolean;
  /** Size of the letters in pixels. */
  size: number;
  /** Space behind the name for the value of a narrow bus, in units; 0 for none. */
  value: number;
  /** Thin line to the wire, x1, y1, x2, y2, when the name stands apart from it. */
  leader: [number, number, number, number] | null;
}

/** Middle of the name and middle of its value: the value stands behind a level name and above one that is written upwards. */
export function partsOfTag({ x, y, w, h, turn, value }: NameTag): { name: [number, number]; value: [number, number] } {
  return turn ? { name: [x, y + value / 2], value: [x, y - h / 2 + value / 2] } : { name: [x - value / 2, y], value: [x + w / 2 - value / 2, y] };
}

/** The longest line from a name to its wire that is drawn without being asked for, in pixels. */
const POINTER = 45;

/** Whether a name stands so far from its wire that it only appears when the wire is pointed at or chosen. */
export function waitsForWire({ leader }: NameTag, k: number, lit: boolean): boolean {
  return leader !== null && !lit && Math.hypot(leader[2] - leader[0], leader[3] - leader[1]) * k > POINTER;
}

/** An area in pixels that has to stay free. */
export interface Area {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

export interface NamesRequest {
  cell: CellDto;
  g: Geometry;
  k: number;
  /** Further things in the drawing, in its units, such as the numbers on the buses. */
  fixed?: readonly Area[];
  /** Every wire has to get a name, if need be with a line to it. Otherwise only where there is room. */
  all: boolean;
  /** Letters of the longest value of a bus with two or three trits. */
  valueLetters?: number;
}

/** Pin names of the module itself appear at this zoom (see Renderer.header). */
export const PORT_NAMES_FROM = 1;

const SIZE = 10.5;
const SMALL = 9;
const SMALLEST = 8;
const GAP = 2;
/** A second name of the same wire is this far away, in pixels. */
const APART = 420;
const REPEATS = 14;
/** A name that lies on the back of another wire seems to belong to it. This many pixels of way are better than that. */
const DOUBT = 90;
/** How far a name beside an upright wire stays away from level ones. */
const CLEAR = 10;
/** Distances of a name from what bounds the gap it stands in. */
const CLOSE = [1, GAP + 3];
const FAR = [1, GAP + 3, CLEAR];
/** The farthest that a name may stand from its wire. */
const LAST = 1000;

const NARROW = /[iljtfrI1.,:'|()[\] -]/;
const WIDE = /[A-ZmwMW0-9+–]/;

/** Width of a text in pixels, a little generous. */
export function widthOf(text: string, size: number): number {
  let sum = 0;
  for (const letter of text) {
    sum += NARROW.test(letter) ? 0.34 : WIDE.test(letter) ? 0.61 : 0.51;
  }
  return sum * size;
}

export const heightOf = (size: number): number => size * 1.06;

export const keyOfWire = (wire: Pick<GeoWire, 'trits' | 'bundle'>): string => (wire.bundle ? `${wire.bundle} ` : '') + wire.trits.join();

const named = new WeakMap<Geometry, WireName[]>();

/** The name of each wire of a drawing. */
export function namesOf(cell: CellDto, g: Geometry): WireName[] {
  let names = named.get(g);
  if (!names) {
    const roots = tritRoots(cell);
    const known = new Map<string, WireName>();
    names = g.wires.map((wire) => {
      const key = keyOfWire(wire);
      if (wire.bundle) {
        const net = cell.nets![wire.net]!;
        return { text: wire.bundle, whole: wire.bundle, short: wire.bundle, own: '', net, low: 0, count: net.width };
      }
      let name = known.get(key);
      if (!name) {
        name = nameOfTrits(cell, roots, wire.trits.flatMap(([first, count]) => Array.from({ length: count }, (_, i) => first + i)));
        known.set(key, name);
      }
      return name;
    });
    named.set(g, names);
  }
  return names;
}

/** Wires that the names of the module's own pins already name, once those can be read. */
export function namedByPorts(cell: CellDto, g: Geometry): ReadonlySet<string> {
  const keys = new Set<string>();
  for (const port of g.ports) {
    const net = cell.nets![cell.portNets![port.port]!]!;
    keys.add([[net.offset, net.width]].join());
  }
  return keys;
}

/** Things in the drawing, sorted into squares, so that the few near a place are found at once. */
class Crowd {
  private readonly cells = new Map<number, Area[]>();
  private readonly list: Area[] = [];
  private readonly edge: number;

  constructor(readonly width: number, readonly height: number) {
    this.edge = Math.max(26, Math.sqrt((width * height) / 16000));
  }

  add(area: Area): void {
    this.list.push(area);
    this.each(area, (at) => {
      const list = this.cells.get(at);
      if (list) {
        list.push(area);
      } else {
        this.cells.set(at, [area]);
      }
    });
  }

  all(act: (area: Area) => void): void {
    this.list.forEach(act);
  }

  /** Whether things take up much of a narrow strip. */
  covers(area: Area, alongX: boolean): boolean {
    const length = alongX ? area.x2 - area.x1 : area.y2 - area.y1;
    return this.gaps(area, alongX).reduce((sum, [from, to]) => sum + to - from, 0) < length * 0.6;
  }

  /** The free stretches of a strip, along x or along y. */
  gaps(area: Area, alongX: boolean): [number, number][] {
    const [from, to] = alongX ? [Math.max(1, area.x1), Math.min(this.width - 1, area.x2)] : [Math.max(1, area.y1), Math.min(this.height - 1, area.y2)];
    if ((alongX ? area.y1 < 1 || area.y2 > this.height - 1 : area.x1 < 1 || area.x2 > this.width - 1) || from >= to) {
      return [];
    }
    const blocked: [number, number][] = [];
    const [c1, c2, r1, r2] = this.range(area);
    for (let r = r1; r <= r2; r++) {
      for (let c = c1; c <= c2; c++) {
        for (const o of this.cells.get(r * 4096 + c) ?? []) {
          if (o.x1 < area.x2 && area.x1 < o.x2 && o.y1 < area.y2 && area.y1 < o.y2) {
            blocked.push(alongX ? [o.x1, o.x2] : [o.y1, o.y2]);
          }
        }
      }
    }
    blocked.sort((a, b) => a[0] - b[0]);
    const free: [number, number][] = [];
    let at = from;
    for (const [start, end] of blocked) {
      if (start > at) {
        free.push([at, start]);
      }
      at = Math.max(at, end);
    }
    if (at < to) {
      free.push([at, to]);
    }
    return free;
  }

  private range(a: Area): [number, number, number, number] {
    const clamp = (v: number): number => Math.min(4095, Math.max(0, Math.floor(v / this.edge)));
    return [clamp(a.x1), clamp(a.x2), clamp(a.y1), clamp(a.y2)];
  }

  private each(area: Area, act: (at: number) => void): void {
    const [c1, c2, r1, r2] = this.range(area);
    for (let r = r1; r <= r2; r++) {
      for (let c = c1; c <= c2; c++) {
        act(r * 4096 + c);
      }
    }
  }
}

interface Spot {
  area: Area;
  turn: boolean;
  cost: number;
}

/**
 * Finds places for the names of all wires at one zoom: along a horizontal piece, beside a vertical one or turned along
 * it, preferably where the wire leaves its part. Where nothing is free, the name stands nearby with a thin line to the
 * wire. Names never touch parts, wires, numbers or each other.
 */
export function placeNames(request: NamesRequest): NameTag[] {
  const work = placing(request);
  for (;;) {
    const step = work.next();
    if (step.done) {
      return step.value;
    }
  }
}

/** The same in small steps, for a drawing that must not stop meanwhile. */
export function* placing({ cell, g, k, fixed = [], all, valueLetters = 0 }: NamesRequest): Generator<undefined, NameTag[]> {
  const names = namesOf(cell, g);
  const crowd = new Crowd(g.w * k, g.h * k);
  for (const area of obstacles(cell, g, k)) {
    crowd.add(area);
  }
  for (const a of fixed) {
    crowd.add({ x1: a.x1 * k, y1: a.y1 * k, x2: a.x2 * k, y2: a.y2 * k });
  }
  const metal = new Crowd(g.w * k, g.h * k);
  wireAreas(g, k).forEach((area) => metal.add(area));
  const groups = new Map<string, number[]>();
  g.wires.forEach((wire, i) => {
    const key = keyOfWire(wire);
    const list = groups.get(key);
    if (list) {
      list.push(i);
    } else {
      groups.set(key, [i]);
    }
  });
  const done = new Map<string, NameTag[]>();
  const tags: NameTag[] = [];
  const put = (key: string, wire: number, text: string, size: number, spot: Spot, value: number, leader: NameTag['leader']): void => {
    const { x1, y1, x2, y2 } = spot.area;
    const tag: NameTag = { wire, text, x: (x1 + x2) / 2 / k, y: (y1 + y2) / 2 / k, w: (x2 - x1) / k, h: (y2 - y1) / k, turn: spot.turn, size, value: value / k, leader };
    tags.push(tag);
    done.set(key, [...(done.get(key) ?? []), tag]);
    crowd.add(spot.area);
  };

  yield;
  const byPorts = k >= PORT_NAMES_FROM ? namedByPorts(cell, g) : new Set<string>();
  const longest = new Map([...groups].map(([key, wires]) => [key, Math.max(...wires.map((i) => longestPiece(g.wires[i]!.points)))]));
  // Wires with little choice go first; the others still find a place then.
  // On the schematic a supply is named by its symbol.
  const supplies = new Set((g.sheet?.supplies ?? []).map((s) => s.net));
  const order = [...groups].filter(([key, wires]) => !byPorts.has(key) && !supplies.has(g.wires[wires[0]!]!.net)).sort((a, b) => longest.get(a[0])! - longest.get(b[0])!);
  const missing: [string, number[]][] = [];
  const near = (key: string, wires: number[], target: [number, number], reach: number, plainOnly: boolean): boolean => {
    const wire = g.wires[wires[0]!]!;
    const name = names[wires[0]!]!;
    const value = wire.width > 1 && wire.width < 4 && valueLetters > 0 ? (valueLetters + 1) * SIZE * 0.62 : 0;
    const wishes: [string, number, number, number][] = [
      [name.text, SIZE, value, 0],
      ...(value > 0 ? [[name.text, SIZE, 0, 30] as [string, number, number, number]] : []),
      [name.short, SIZE, 0, 50],
      ...(plainOnly ? [] : [[name.short, SMALL, 0, 70] as [string, number, number, number]]),
    ];
    let best: { spot: Spot; index: number; text: string; size: number; value: number } | null = null;
    const seen = new Set<string>();
    for (const [text, size, room, extra] of wishes) {
      const wish = `${text} ${size} ${room}`;
      if (seen.has(wish) || (best && best.spot.cost <= extra)) {
        continue;
      }
      seen.add(wish);
      for (const index of wires) {
        const spot = along(g.wires[index]!, k, thicknessOf(g, g.wires[index]!, k), crowd, metal, widthOf(text, size) + room, heightOf(size), target);
        if (spot && spot.cost + extra < (best?.spot.cost ?? reach)) {
          best = { spot: { ...spot, cost: spot.cost + extra }, index, text, size, value: room };
        }
      }
    }
    if (best) {
      put(key, best.index, best.text, best.size, best.spot, best.value, null);
    }
    return best !== null;
  };
  for (const [key, wires] of order) {
    const p = g.wires[wires[0]!]!.points;
    if (!near(key, wires, [p[0]! * k, p[1]! * k], Infinity, false)) {
      missing.push([key, wires]);
    }
    yield;
  }
  if (all && missing.length > 0) {
    const boxes = g.nodes.map((n): Area => ({ x1: n.x * k, y1: n.y * k, x2: (n.x + n.w) * k, y2: (n.y + n.h) * k }));
    const holes = new Holes(g.w * k, g.h * k, crowd, boxes);
    yield;
    for (const [key, wires] of missing) {
      const name = names[wires[0]!]!;
      const lines = wires.map((i) => g.wires[i]!.points);
      for (const [text, size, reach] of [[name.text, SMALL, [30, 90]], [name.short, SMALL, [30, 90]], [name.short, SMALLEST, [30, 90, 300, LAST]]] as const) {
        const found = holes.nearest(lines, k, widthOf(text, size), heightOf(size), reach, tags);
        if (found) {
          put(key, wires[found.wire]!, text, size, { area: found.area, turn: false, cost: 0 }, 0, found.leader.map((v) => v / k) as [number, number, number, number]);
          holes.add(found.area);
          break;
        }
        yield;
      }
      yield;
    }
  }
  // Then again near the other ends, and along wires that are longer than the screen.
  for (const [key, wires] of groups) {
    let count = 0;
    for (const target of stations(wires.map((i) => g.wires[i]!.points), k)) {
      if (count === REPEATS) {
        break;
      }
      const close = done.get(key)?.some((tag) => Math.hypot(tag.x * k - target[0], tag.y * k - target[1]) < APART);
      const atPort = byPorts.has(key) && g.ports.some((port) => Math.hypot(port.x * k - target[0], port.y * k - target[1]) < APART);
      if (!close && !atPort) {
        count += near(key, wires, target, APART * 0.6, true) ? 1 : 0;
        // One long wire has many such places, too many for one frame.
        yield;
      }
    }
    yield;
  }
  return tags;
}

/** Places where a name helps: the ends of the wires, and points between them when these are far apart. */
function stations(lines: readonly (readonly number[])[], k: number): [number, number][] {
  const ends = lines.flatMap((p): [number, number][] => [[p[0]! * k, p[1]! * k], [p.at(-2)! * k, p.at(-1)! * k]]);
  const between: [number, number][] = [];
  for (const p of lines) {
    for (let i = 2; i < p.length; i += 2) {
      const [x1, y1, x2, y2] = [p[i - 2]! * k, p[i - 1]! * k, p[i]! * k, p[i + 1]! * k];
      const parts = Math.min(6, Math.floor((Math.abs(x2 - x1) + Math.abs(y2 - y1)) / (APART * 1.8)));
      for (let n = 1; n <= parts; n++) {
        between.push([x1 + ((x2 - x1) * n) / (parts + 1), y1 + ((y2 - y1) * n) / (parts + 1)]);
      }
    }
  }
  return [...ends, ...between];
}

/** Where the wire lies, seen from its name. */
type Side = 'above' | 'below' | 'left' | 'right';

/**
 * Whether another wire runs along one of the other three sides of a name. Print above a level line is read as the name of
 * that line, so beside an upright wire a name keeps a greater distance from level ones.
 */
function doubtful({ x1, y1, x2, y2 }: Area, wire: Side, turn: boolean, metal: Crowd): boolean {
  const near = GAP + 1;
  const level = !turn && (wire === 'left' || wire === 'right') ? CLEAR - 1 : near;
  return (
    (wire !== 'above' && metal.covers({ x1, x2, y1: y1 - level, y2: y1 }, true)) ||
    (wire !== 'below' && metal.covers({ x1, x2, y1: y2, y2: y2 + level }, true)) ||
    (wire !== 'left' && metal.covers({ x1: x1 - near, x2: x1, y1, y2 }, false)) ||
    (wire !== 'right' && metal.covers({ x1: x2, x2: x2 + near, y1, y2 }, false))
  );
}

/** The best free place directly at a wire: above or below a level piece, beside an upright one, or turned along it. */
function along(wire: GeoWire, k: number, thickness: number, crowd: Crowd, metal: Crowd, w: number, h: number, [tx, ty]: [number, number]): Spot | null {
  const p = wire.points;
  const off = thickness / 2 + GAP;
  let best: Spot | null = null;
  const consider = (alongX: boolean, across1: number, across2: number, from: number, to: number, need: number, target: number, extra: number, turn: boolean, side: Side): void => {
    const strip = alongX ? { x1: from, x2: to, y1: across1, y2: across2 } : { x1: across1, x2: across2, y1: from, y2: to };
    for (const [a, b] of crowd.gaps(strip, alongX)) {
      if (b - a < need + 2) {
        continue;
      }
      // Close to the wish, and once more a little away from what bounds the gap.
      for (const edge of alongX || turn ? CLOSE : FAR) {
        if (b - a < need + 2 * edge) {
          continue;
        }
        const start = Math.min(b - edge - need, Math.max(a + edge, target - need / 2));
        const area = alongX ? { x1: start, x2: start + need, y1: across1, y2: across2 } : { x1: across1, x2: across2, y1: start, y2: start + need };
        const cost = extra + Math.hypot((area.x1 + area.x2) / 2 - tx, (area.y1 + area.y2) / 2 - ty);
        const least = best?.cost ?? Infinity;
        if (cost >= least) {
          continue;
        }
        const whole = cost + (doubtful(area, side, turn, metal) ? DOUBT : 0);
        if (whole < least) {
          best = { area, turn, cost: whole };
        }
      }
    }
  };
  for (let i = 2; i < p.length; i += 2) {
    const [x1, x2] = [Math.min(p[i - 2]!, p[i]!) * k, Math.max(p[i - 2]!, p[i]!) * k];
    const [y1, y2] = [Math.min(p[i - 1]!, p[i + 1]!) * k, Math.max(p[i - 1]!, p[i + 1]!) * k];
    if (y2 - y1 < 0.01) {
      // A name may be longer than its piece, but it has to begin or end on it.
      const over = Math.max(0, w - (x2 - x1)) + 2;
      const extra = over > 2 ? 40 : 0;
      consider(true, y1 - off - h, y1 - off, x1 - over, x2 + over, w, tx, extra, false, 'below');
      consider(true, y1 + off, y1 + off + h, x1 - over, x2 + over, w, tx, extra + 25, false, 'above');
    } else {
      const over = Math.max(0, h - (y2 - y1));
      consider(false, x1 + off + 1, x1 + off + 1 + w, y1 - over, y2 + over, h, ty, 30, false, 'left');
      consider(false, x1 - off - 1 - w, x1 - off - 1, y1 - over, y2 + over, h, ty, 35, false, 'right');
      if (y2 - y1 >= w) {
        consider(false, x1 - off - h, x1 - off, y1, y2, w, ty, 60, true, 'right');
        consider(false, x1 + off, x1 + off + h, y1, y2, w, ty, 65, true, 'left');
      }
    }
  }
  return best;
}

interface Hole {
  wire: number;
  area: Area;
  leader: [number, number, number, number];
}

/** Where nothing lies yet, as a raster, to find the nearest hole for a name anywhere in the drawing. */
class Holes {
  private readonly cell: number;
  private readonly columns: number;
  private readonly rows: number;
  private readonly taken: Uint8Array;
  /** Taken squares above and to the left of each corner. */
  private readonly sums: Int32Array;

  constructor(width: number, height: number, crowd: Crowd, private readonly parts: readonly Area[]) {
    this.cell = Math.max(1.5, Math.sqrt((width * height) / 350_000));
    this.columns = Math.floor(width / this.cell);
    this.rows = Math.floor(height / this.cell);
    this.taken = new Uint8Array(this.columns * this.rows);
    this.sums = new Int32Array((this.columns + 1) * (this.rows + 1));
    crowd.all((area) => this.mark(area));
    this.sum();
  }

  add(area: Area): void {
    this.mark(area);
    this.sum();
  }

  /** The free box of this size whose edge is nearest to one of the lines, with the line from the box to the wire. Looks farther and farther away. */
  nearest(lines: readonly (readonly number[])[], k: number, w: number, h: number, reach: readonly number[], tags: readonly NameTag[]): Hole | null {
    const { cell, columns, rows, sums } = this;
    const [cw, ch] = [Math.ceil(w / cell), Math.ceil(h / cell)];
    const line = columns + 1;
    for (const far of reach) {
      const found: { distance: number; x1: number; y1: number; px: number; py: number; wire: number }[] = [];
      lines.forEach((p, wire) => {
        for (let i = 2; i < p.length; i += 2) {
          const [a, d] = [Math.min(p[i - 2]!, p[i]!) * k, Math.max(p[i - 2]!, p[i]!) * k];
          const [b, e] = [Math.min(p[i - 1]!, p[i + 1]!) * k, Math.max(p[i - 1]!, p[i + 1]!) * k];
          const [c1, c2] = [Math.max(1, Math.floor((a - far - w) / cell)), Math.min(columns - cw - 1, Math.ceil((d + far) / cell))];
          const [r1, r2] = [Math.max(1, Math.floor((b - far - h) / cell)), Math.min(rows - ch - 1, Math.ceil((e + far) / cell))];
          for (let r = r1; r <= r2; r++) {
            const [y1, y2] = [r * cell, r * cell + h];
            const dy = b > y2 ? b - y2 : y1 > e ? y1 - e : 0;
            let least = far * far;
            let place = -1;
            const [top, bottom] = [r * line, (r + ch) * line];
            for (let c = c1; c <= c2; c++) {
              if (sums[bottom + c + cw]! - sums[top + c + cw]! - sums[bottom + c]! + sums[top + c]! !== 0) {
                continue;
              }
              const [x1, x2] = [c * cell, c * cell + w];
              const dx = a > x2 ? a - x2 : x1 > d ? x1 - d : 0;
              const distance = dx * dx + dy * dy;
              if (distance < least) {
                least = distance;
                place = x1;
              }
            }
            if (place >= 0) {
              // The two nearest points; in the middle where the box and the piece lie side by side.
              const px = a > place + w ? a : place > d ? d : (Math.max(a, place) + Math.min(d, place + w)) / 2;
              const py = b > y2 ? b : y1 > e ? e : (Math.max(b, y1) + Math.min(e, y2)) / 2;
              found.push({ distance: least, x1: place, y1, px, py, wire });
            }
          }
        }
      });
      found.sort((one, other) => one.distance - other.distance);
      const holes = found.slice(0, 400).map(({ x1, y1, px, py, wire }): Hole => {
        const [x2, y2] = [x1 + w, y1 + h];
        return { wire, area: { x1, y1, x2, y2 }, leader: [Math.min(x2, Math.max(x1, px)), Math.min(y2, Math.max(y1, py)), px, py] };
      });
      // A line across a part or behind another name is better than a wire without one.
      const free = holes.filter(({ leader }) => !crosses(...leader, tags, k));
      const hole = free.find(({ leader }) => !this.parts.some((part) => cuts(...leader, part))) ?? (far === reach.at(-1) && far >= LAST ? (free[0] ?? holes[0]) : undefined);
      if (hole) {
        return hole;
      }
    }
    return null;
  }

  private mark(area: Area): void {
    const { cell, columns, rows } = this;
    const [c1, c2] = [Math.max(0, Math.floor(area.x1 / cell)), Math.min(columns - 1, Math.floor(area.x2 / cell))];
    const [r1, r2] = [Math.max(0, Math.floor(area.y1 / cell)), Math.min(rows - 1, Math.floor(area.y2 / cell))];
    for (let r = r1; r <= r2; r++) {
      if (c2 >= c1) {
        this.taken.fill(1, r * columns + c1, r * columns + c2 + 1);
      }
    }
  }

  private sum(): void {
    const { columns, rows, sums, taken } = this;
    const line = columns + 1;
    for (let r = 0; r < rows; r++) {
      let along = 0;
      for (let c = 0; c < columns; c++) {
        along += taken[r * columns + c]!;
        sums[(r + 1) * line + c + 1] = sums[r * line + c + 1]! + along;
      }
    }
  }
}

/** Drawn width of a wire. On the board the traces of a bus keep their distance. */
export const thicknessOf = (g: Geometry, wire: GeoWire, k: number): number => (g.board ? Math.max(2.2, g.board.pitch * k * wire.width) : wirePixels(wire.width, k));

/** Whether a line runs through an area and not only along its edge. */
function cuts(x1: number, y1: number, x2: number, y2: number, area: Area): boolean {
  let [from, to] = [0, 1];
  for (const [start, step, low, high] of [[x1, x2 - x1, area.x1 + 1, area.x2 - 1], [y1, y2 - y1, area.y1 + 1, area.y2 - 1]] as const) {
    if (Math.abs(step) < 1e-9) {
      if (start <= low || start >= high) {
        return false;
      }
      continue;
    }
    const [a, b] = [(low - start) / step, (high - start) / step];
    from = Math.max(from, Math.min(a, b));
    to = Math.min(to, Math.max(a, b));
  }
  return from < to;
}

/** Whether a line would run through a name. */
function crosses(x1: number, y1: number, x2: number, y2: number, tags: readonly NameTag[], k: number): boolean {
  const steps = Math.ceil(Math.hypot(x2 - x1, y2 - y1) / 4);
  const [left, right, top, bottom] = [Math.min(x1, x2), Math.max(x1, x2), Math.min(y1, y2), Math.max(y1, y2)];
  return tags.some((tag) => {
    const [a, b, c, d] = [(tag.x - tag.w / 2) * k, (tag.x + tag.w / 2) * k, (tag.y - tag.h / 2) * k, (tag.y + tag.h / 2) * k];
    if (a > right || b < left || c > bottom || d < top) {
      return false;
    }
    for (let i = 0; i <= steps; i++) {
      const [x, y] = [x1 + ((x2 - x1) * i) / steps, y1 + ((y2 - y1) * i) / steps];
      if (x > a && x < b && y > c && y < d) {
        return true;
      }
    }
    return false;
  });
}

/** Everything that names must not touch, in pixels. */
export function obstacles(cell: CellDto, g: Geometry, k: number): Area[] {
  const areas: Area[] = [];
  const box = (x: number, y: number, w: number, h: number): void => void areas.push({ x1: x * k, y1: y * k, x2: (x + w) * k, y2: (y + h) * k });
  for (const n of g.nodes) {
    box(n.x, n.y, n.w, n.h);
    // The name of a gate stands below it (see Renderer.child).
    if (n.w <= 62 && 7 * k > 8) {
      const size = Math.min(12, 7 * k);
      const half = (Math.min(cell.instances![n.instance]!.name.length, (n.w + 14) / 4) * size * 0.53) / 2 + 2;
      const middle = (n.x + n.w / 2) * k;
      areas.push({ x1: middle - half, y1: (n.y + n.h) * k + 2, x2: middle + half, y2: (n.y + n.h) * k + 5 + size * 1.2 });
    }
  }
  for (const b of g.bars) {
    box(b.x, b.y, b.w, b.h);
  }
  if (k >= PORT_NAMES_FROM) {
    const size = Math.min(12, 8 * k);
    for (const port of g.ports) {
      const [x, y] = [port.x * k, port.y * k];
      const w = widthOf(pinText(port.port), size) + 8;
      const half = wirePixels(port.width, k) / 2;
      if (port.side === 'W' || port.side === 'E') {
        const base = y - 3 - half;
        areas.push({ x1: port.side === 'W' ? x : x - w, x2: port.side === 'W' ? x + w : x, y1: base - size, y2: base + 2 });
      } else {
        const base = port.side === 'N' ? y + size + 2 : y - 5;
        areas.push({ x1: x + half, x2: x + half + w, y1: base - size, y2: base + 2 });
      }
    }
  }
  if (g.die) {
    // The package around the die, with the fine wires to the legs.
    const { x, y, w, h } = g.die;
    box(0, 0, g.w, y);
    box(0, y + h, g.w, g.h - y - h);
    box(0, y, x, h);
    box(x + w, y, g.w - x - w, h);
  }
  // The title in the corner.
  const corner = g.die ? g.die.wall * k : 0;
  areas.push({ x1: 0, y1: 0, x2: corner + Math.min(g.w * k * 0.4, 200), y2: corner + 24 });
  for (const m of sheetMarks(g, k)) {
    box(m.x, m.y, m.w, m.h);
  }
  if (g.board) {
    for (const ref of g.board.refs) {
      const w = widthOf(ref.text, 11);
      areas.push({ x1: ref.x * k - w / 2, x2: ref.x * k + w / 2, y1: ref.y * k - 7, y2: ref.y * k + 7 });
    }
    for (const c of g.board.captions) {
      box(c.x, c.y - 9, c.room, 11);
    }
    for (let i = 0; i < g.board.vias.length; i += 3) {
      box(g.board.vias[i + 1]! - 1.6, g.board.vias[i + 2]! - 1.6, 3.2, 3.2);
    }
  }
  areas.push(...wireAreas(g, k));
  return areas;
}

function wireAreas(g: Geometry, k: number): Area[] {
  const areas: Area[] = [];
  for (const wire of g.wires) {
    const half = thicknessOf(g, wire, k) / 2 + 0.5;
    const p = wire.points;
    for (let i = 2; i < p.length; i += 2) {
      areas.push({
        x1: Math.min(p[i - 2]!, p[i]!) * k - half,
        y1: Math.min(p[i - 1]!, p[i + 1]!) * k - half,
        x2: Math.max(p[i - 2]!, p[i]!) * k + half,
        y2: Math.max(p[i - 1]!, p[i + 1]!) * k + half,
      });
    }
  }
  return areas;
}

function longestPiece(p: readonly number[]): number {
  let best = 0;
  for (let i = 2; i < p.length; i += 2) {
    best = Math.max(best, Math.abs(p[i]! - p[i - 2]!), Math.abs(p[i + 1]! - p[i - 1]!));
  }
  return best;
}
