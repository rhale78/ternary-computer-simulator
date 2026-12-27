import type { TransistorDto } from '../../net/protocol';
import { trackOrder } from '../layout/frame';
import type { Outline } from '../layout/types';
import { DEVICE_LETTER, DEVICE_SIZE, nameDevices, type DeviceName } from '../names/devices';
import { nameNodes, type NodeName } from '../names/nodes';

type Device = TransistorDto['devices'][number];
type Point = [number, number];

/** Room around the drawing where the pins on the border are led to where the drawing wants them. */
const SIDE = 9;
const TOP = 5;

/** Wire from the border of the gate's box to a pin of the drawing. */
export interface Lead {
  node: number;
  name: string;
  points: number[];
}

/** Charge that moves when a node changes, as a line in the direction of the electrons. */
export interface Flow {
  node: number;
  points: number[];
  /** 0 for the inputs, 1 for what they switch, and so on. */
  wave: number;
  /** Runs through transistors to or from a supply; otherwise it spreads along the node's own wires. */
  supply: boolean;
}

/** Size of the names of groups, and the width of one of their letters, in units of the drawing. */
export const GROUP_SIZE = 1.9;
export const GROUP_LETTER = 1;
/** The same for the names of nodes. */
const LABEL_SIZE = 1.2;
const LABEL_LETTER = 0.66;

export interface GroupName {
  text: string;
  /** Middle of the text. */
  x: number;
  /** Baseline. */
  y: number;
}

interface Area {
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

/** Finds a free place for the name of each group of transistors, below it if possible. A name that fits nowhere is left out. */
export function nameGroups(drawing: TransistorDto, added: readonly NodeName[] = [], devices: readonly DeviceName[] = []): GroupName[] {
  const taken: Area[] = drawing.devices.map((d) => ({ x1: d.x - 3, y1: d.y - 2.2, x2: d.x + 3, y2: d.y + 2.2 }));
  for (const { points: p } of drawing.wires) {
    for (let i = 2; i < p.length; i += 2) {
      taken.push({ x1: Math.min(p[i - 2]!, p[i]!), y1: Math.min(p[i - 1]!, p[i + 1]!), x2: Math.max(p[i - 2]!, p[i]!), y2: Math.max(p[i - 1]!, p[i + 1]!) });
    }
  }
  for (const { text, x, y, side } of drawing.labels) {
    const w = text.length * LABEL_LETTER + 0.5;
    const left = side === 'left' ? x - w : side === 'right' ? x : x - w / 2;
    const top = side === 'above' ? y - LABEL_SIZE - 0.6 : side === 'below' ? y : y - LABEL_SIZE / 2;
    taken.push({ x1: left, y1: top, x2: left + w, y2: top + LABEL_SIZE + 0.6 });
  }
  for (const { text, x, y } of added) {
    const half = text.length * 0.3 + 0.15;
    taken.push({ x1: x - half, y1: y - 0.6, x2: x + half, y2: y + 0.6 });
  }
  for (const { text, x, y } of devices) {
    taken.push({ x1: x, y1: y - DEVICE_SIZE / 2, x2: x + text.length * DEVICE_LETTER, y2: y + DEVICE_SIZE / 2 });
  }
  const groups = new Map<string, Area>();
  for (const { text, x1, y1, x2, y2 } of drawing.blocks) {
    const g = groups.get(text);
    groups.set(text, g ? { x1: Math.min(g.x1, x1), y1: Math.min(g.y1, y1), x2: Math.max(g.x2, x2), y2: Math.max(g.y2, y2) } : { x1, y1, x2, y2 });
  }
  const names: GroupName[] = [];
  for (const [text, g] of groups) {
    const half = (text.length * GROUP_LETTER) / 2;
    const middle = (g.x1 + g.x2) / 2;
    const place = (): GroupName | null => {
      // Rows below, then above; in each row from the middle outward.
      for (const y of [2.4, 3.4, 4.4, 5.4].map((d) => g.y2 + d).concat([1, 2, 3, 4, 5].map((d) => g.y1 - d))) {
        for (let aside = 0; aside <= Math.max(6, (g.x2 - g.x1) / 2); aside += 1) {
          for (const x of [middle - aside, middle + aside]) {
            const area = { x1: x - half - 0.6, y1: y - GROUP_SIZE * 0.8 - 0.2, x2: x + half + 0.6, y2: y + 0.5 };
            if (!taken.some((t) => t.x1 < area.x2 && area.x1 < t.x2 && t.y1 < area.y2 && area.y1 < t.y2)) {
              taken.push(area);
              return { text, x, y };
            }
          }
        }
      }
      return null;
    };
    const name = place();
    if (name) {
      names.push(name);
    }
  }
  return names;
}

/** The transistor drawing of a gate, fitted into the box of the gate, with its wires led to the pins on the border. */
export class Schematic {
  /** Size of the box in grid units of the drawing. */
  readonly w: number;
  readonly h: number;
  /** Where the drawing's origin lies in the box. */
  readonly ox: number;
  readonly oy: number;
  readonly leads: Lead[];
  readonly groups: GroupName[];
  /** Names for the wires that the drawing leaves without one. */
  readonly names: NodeName[];
  /** P1, N1 and so on, as in the exported schematic. */
  readonly devices: DeviceName[];

  private readonly graphs = new Map<number, WireGraph>();
  private readonly rails: ReadonlySet<number>;
  private readonly inputs: ReadonlySet<number>;
  /** For each node, the transistors whose channel ends there. */
  private readonly channels: Device[][];
  private readonly controlling = new Map<number, number[]>();

  constructor(
    readonly drawing: TransistorDto,
    readonly outline: Outline,
  ) {
    const aspect = outline.w / outline.h;
    this.w = Math.max(drawing.width + 2 * SIDE, (drawing.height + 2 * TOP) * aspect);
    this.h = this.w / aspect;
    this.ox = Math.round((this.w - drawing.width) / 2);
    this.oy = Math.round((this.h - drawing.height) / 2);
    this.leads = this.leadPins(outline);
    this.names = nameNodes(drawing);
    this.devices = nameDevices(drawing, this.names);
    this.groups = nameGroups(drawing, this.names, this.devices);
    this.rails = new Set(drawing.nodes.filter((n) => n.kind === 'rail').map((n) => n.id));
    this.inputs = new Set(drawing.nodes.filter((n) => n.kind === 'input').map((n) => n.id));
    this.channels = drawing.nodes.map((n) => drawing.devices.filter((d) => d.drain === n.id || d.source === n.id));
  }

  /** What moves between two states, each given as node levels followed by one flag per transistor. */
  flows(before: Uint8Array, after: Uint8Array): Flow[] {
    const { nodes, devices } = this.drawing;
    const flows: Flow[] = [];
    const changed = nodes.filter((n) => n.kind !== 'rail' && before[n.id] !== after[n.id] && after[n.id]! <= 2 && before[n.id]! <= 2);
    const moved = new Set(changed.map((n) => n.id));
    const waves = new Map<number, number>();
    const waveOf = (node: number, trail: number[]): number => {
      const known = waves.get(node);
      if (known !== undefined || trail.includes(node) || this.inputs.has(node)) {
        return known ?? 0;
      }
      const gates = this.controls(node).filter((g) => moved.has(g) && g !== node);
      const wave = 1 + Math.max(0, ...gates.map((g) => waveOf(g, [...trail, node])));
      waves.set(node, wave);
      return wave;
    };
    for (const node of changed) {
      const rises = after[node.id]! > before[node.id]!;
      const wave = waveOf(node.id, []);
      const add = (points: number[], supply: boolean): void => {
        if (points.length >= 4) {
          flows.push({ node: node.id, points: rises ? flip(points) : points, wave, supply });
        }
      };
      let start: Point | null = null;
      if (node.kind === 'input') {
        const pin = this.drawing.pins.find((p) => p.node === node.id);
        start = pin ? [pin.x, pin.y] : null;
      } else {
        const way = this.wayToSupply(node.id, after, devices.length);
        if (way) {
          add(this.shifted(way.points), true);
          start = way.end;
        }
      }
      if (start) {
        for (const load of this.loads(node.id)) {
          const route = this.graph(node.id).route(start, load);
          if (route) {
            add(this.withLead(node.id, this.shifted(route)), false);
          }
        }
      }
    }
    return flows;
  }

  /** Nodes that switch any transistor between this node and the supplies, also across joints in a series chain. */
  private controls(node: number): number[] {
    let gates = this.controlling.get(node);
    if (!gates) {
      const found = new Set<number>();
      const seen = new Set([node]);
      const queue = [node];
      while (queue.length > 0) {
        for (const device of this.channels[queue.shift()!]!) {
          found.add(device.gate);
          const next = [device.drain, device.source].find((n) => !seen.has(n));
          const joint = next !== undefined && !this.rails.has(next) && !this.inputs.has(next) && !this.drawing.devices.some((d) => d.gate === next);
          if (joint) {
            seen.add(next);
            queue.push(next);
          }
        }
      }
      gates = [...found];
      this.controlling.set(node, gates);
    }
    return gates;
  }

  /** The two ends of a channel: where it touches the given node. */
  end(device: Device, node: number): Point {
    const ends: [Point, Point] = device.rotated
      ? [[device.x - 2, device.y], [device.x + 2, device.y]]
      : [[device.x, device.y - 2], [device.x, device.y + 2]];
    const other = device.drain === node ? device.source : device.drain;
    const mine = this.graph(node);
    const theirs = this.graph(other);
    if (mine.has(ends[0]) || theirs.has(ends[1])) {
      return ends[0];
    }
    if (mine.has(ends[1]) || theirs.has(ends[0])) {
      return ends[1];
    }
    const sourceFirst = device.type === 'p' || device.rotated;
    return (node === device.source) === sourceFirst ? ends[0] : ends[1];
  }

  gate(device: Device): Point {
    const across = device.mirrored ? 3 : -3;
    return device.rotated ? [device.x, device.y + across] : [device.x + across, device.y];
  }

  private graph(node: number): WireGraph {
    let graph = this.graphs.get(node);
    if (!graph) {
      const labels = this.drawing.labels.filter((l) => l.node === node).map((l): Point => [l.x, l.y]);
      graph = new WireGraph(this.drawing.wires.filter((w) => w.node === node).map((w) => w.points), labels);
      this.graphs.set(node, graph);
    }
    return graph;
  }

  /** Shortest chain of conducting transistors from a supply (or from an input that acts as one) to a node. */
  private wayToSupply(node: number, state: Uint8Array, count: number): { points: number[]; end: Point } | null {
    const levels = state.length - count;
    const cameBy = new Map<number, { device: Device; to: number }>();
    const queue = [node];
    const seen = new Set(queue);
    while (queue.length > 0) {
      const at = queue.shift()!;
      if (at !== node && (this.rails.has(at) || this.inputs.has(at))) {
        return this.trace(at, node, cameBy);
      }
      for (const device of this.channels[at]!) {
        const next = device.drain === at ? device.source : device.drain;
        if (state[levels + device.id] === 1 && !seen.has(next) && state[next] === state[node]) {
          seen.add(next);
          cameBy.set(next, { device, to: at });
          queue.push(next);
        }
      }
    }
    return null;
  }

  private trace(from: number, node: number, cameBy: Map<number, { device: Device; to: number }>): { points: number[]; end: Point } {
    const points: number[] = [];
    let at = from;
    let here: Point | null = this.rails.has(from) ? null : this.pinOf(from);
    while (at !== node) {
      const { device, to } = cameBy.get(at)!;
      const enter = this.end(device, at);
      const leave = this.end(device, to);
      if (here === null) {
        points.push(...(this.graph(at).fromEnd(enter) ?? enter));
      } else {
        points.push(...(this.graph(at).route(here, enter) ?? enter));
      }
      points.push(...leave);
      here = leave;
      at = to;
    }
    return { points, end: here! };
  }

  private pinOf(node: number): Point | null {
    const pin = this.drawing.pins.find((p) => p.node === node);
    return pin ? [pin.x, pin.y] : null;
  }

  /** Where the charge of a node ends up: the gates it controls and the output pin. */
  private loads(node: number): Point[] {
    const loads = this.drawing.devices.filter((d) => d.gate === node).map((d) => this.gate(d));
    const pin = this.inputs.has(node) ? null : this.pinOf(node);
    return (pin ? [pin, ...loads] : loads).slice(0, 10);
  }

  /** Lengthens a line that starts or ends at a pin to the border of the box. */
  private withLead(node: number, points: number[]): number[] {
    const lead = this.leads.find((l) => l.node === node);
    if (!lead) {
      return points;
    }
    const [x, y] = [lead.points.at(-2)!, lead.points.at(-1)!];
    if (points[0] === x && points[1] === y) {
      return [...lead.points, ...points.slice(2)];
    }
    if (points.at(-2) === x && points.at(-1) === y) {
      return [...points, ...flip(lead.points).slice(2)];
    }
    return points;
  }

  private shifted(points: number[]): number[] {
    return points.map((v, i) => (i % 2 === 0 ? v + this.ox : v + this.oy));
  }

  private leadPins(outline: Outline): Lead[] {
    const scale = this.w / outline.w;
    const leads: Lead[] = [];
    const west = outline.pins.filter((p) => p.side === 'W').sort((a, b) => a.y - b.y);
    const inner = (name: string): { node: number; x: number; y: number } | null => {
      const pin = this.drawing.pins.find((p) => p.name === name);
      return pin ? { node: pin.node, x: pin.x + this.ox, y: pin.y + this.oy } : null;
    };
    const westInner = west.map((p) => inner(p.port)?.y ?? p.y * scale);
    const ordered = westInner.every((y, i) => i === 0 || y > westInner[i - 1]!);
    const tracks = ordered ? trackOrder(west.map((p) => p.y * scale), westInner, 1) : west.map((_, i) => i + 1);
    const others = outline.pins.filter((p) => p.side === 'N' || p.side === 'S');
    const lanes = west.length + others.length + 1;
    const step = Math.min(2.5, (this.ox + 3) / (lanes + 1));
    for (const pin of outline.pins) {
      const to = inner(pin.port);
      if (!to) {
        continue;
      }
      const from: Point = [pin.x * scale, pin.y * scale];
      let points: number[];
      if (pin.side === 'W') {
        const x = tracks[west.indexOf(pin)]! * step;
        points = [...from, x, from[1], x, to.y, to.x, to.y];
      } else if (pin.side === 'E') {
        const x = (to.x + from[0]) / 2;
        points = [...from, x, from[1], x, to.y, to.x, to.y];
      } else {
        const index = others.indexOf(pin);
        const x = (west.length + 1 + index) * step;
        const y = pin.side === 'N' ? Math.min(7, Math.max(2, this.oy * 0.5)) + index * 1.5 : this.h - 2 - index * 1.5;
        points = [...from, from[0], y, x, y, x, to.y, to.x, to.y];
      }
      leads.push({ node: to.node, name: pin.port, points: squeeze(points) });
    }
    return leads;
  }
}

/** The wires of one node as a graph of points, to find the way from one place to another. */
class WireGraph {
  private readonly next = new Map<string, Point[]>();

  constructor(
    wires: number[][],
    private readonly labels: Point[],
  ) {
    const points: Point[] = wires.flatMap((p) => Array.from({ length: p.length / 2 }, (_, i): Point => [p[2 * i]!, p[2 * i + 1]!]));
    for (const p of wires) {
      for (let i = 2; i < p.length; i += 2) {
        const [x1, y1, x2, y2] = [p[i - 2]!, p[i - 1]!, p[i]!, p[i + 1]!];
        // Other wires may join in the middle of this piece.
        const on = points
          .filter(([x, y]) => x >= Math.min(x1, x2) && x <= Math.max(x1, x2) && y >= Math.min(y1, y2) && y <= Math.max(y1, y2))
          .sort((a, b) => a[0] - b[0] || a[1] - b[1]);
        on.slice(1).forEach((point, k) => this.join(on[k]!, point));
      }
    }
  }

  has(point: Point): boolean {
    return this.next.has(key(point));
  }

  /** Points along the way, or null. Pieces that are joined only by a name are bridged at their labels. */
  route(from: Point, to: Point): number[] | null {
    if (key(from) === key(to)) {
      return [...from];
    }
    return this.search(from, (p) => key(p) === key(to)) ?? this.fromLabel(to);
  }

  /** From the farther end of a supply line to a point on it. */
  fromEnd(to: Point): number[] | null {
    let far: Point | null = null;
    let best = 0;
    for (const at of this.next.keys()) {
      const [x, y] = at.split(',').map(Number) as Point;
      const distance = Math.abs(x - to[0]) + Math.abs(y - to[1]);
      if (this.next.get(at)!.length === 1 && distance > best && x <= to[0]) {
        const way = this.search([x, y], (p) => key(p) === key(to));
        if (way) {
          best = distance;
          far = [x, y];
        }
      }
    }
    return far ? this.search(far, (p) => key(p) === key(to)) : null;
  }

  private fromLabel(to: Point): number[] | null {
    const labels = new Set(this.labels.map(key));
    const back = this.search(to, (p) => labels.has(key(p)));
    return back ? flip(back) : null;
  }

  private search(from: Point, goal: (p: Point) => boolean): number[] | null {
    const cameFrom = new Map<string, Point | null>([[key(from), null]]);
    const queue: Point[] = [from];
    while (queue.length > 0) {
      const at = queue.shift()!;
      if (goal(at)) {
        const way: number[] = [];
        for (let p: Point | null = at; p; p = cameFrom.get(key(p)) ?? null) {
          way.unshift(...p);
        }
        return way;
      }
      for (const point of this.next.get(key(at)) ?? []) {
        if (!cameFrom.has(key(point))) {
          cameFrom.set(key(point), at);
          queue.push(point);
        }
      }
    }
    return null;
  }

  private join(a: Point, b: Point): void {
    if (key(a) !== key(b)) {
      for (const [p, q] of [[a, b], [b, a]] as const) {
        const list = this.next.get(key(p)) ?? [];
        list.push(q);
        this.next.set(key(p), list);
      }
    }
  }
}

const key = (p: Point): string => `${p[0]},${p[1]}`;

function flip(points: number[]): number[] {
  const result: number[] = [];
  for (let i = points.length - 2; i >= 0; i -= 2) {
    result.push(points[i]!, points[i + 1]!);
  }
  return result;
}

/** Removes repeated points. */
function squeeze(points: number[]): number[] {
  const result: number[] = [];
  for (let i = 0; i < points.length; i += 2) {
    if (result.length === 0 || Math.abs(result.at(-2)! - points[i]!) > 1e-9 || Math.abs(result.at(-1)! - points[i + 1]!) > 1e-9) {
      result.push(points[i]!, points[i + 1]!);
    }
  }
  return result;
}
