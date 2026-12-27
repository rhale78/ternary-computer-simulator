import { LEVEL_MINUS, LEVEL_PLUS, type PortDto } from '../../net/protocol';
import type { GeoBar } from '../layout/types';
import type { Kit } from './library';
import type { Part } from './part';

/** A stretch of a wire in the direction away from the driver. 1.5 is the middle between the wire's second and third point. */
export interface Span {
  from: number;
  to: number;
}

interface Line {
  points: ArrayLike<number>;
}

const NEAR = 0.05;

/**
 * Follows the metal from the given points to everywhere else. Gives the stretches of each wire in the direction they are
 * reached. A stretch that several wires share belongs to the first of them, so its electrons are not drawn twice.
 */
export function spansFrom(wires: readonly Line[], bars: readonly Pick<GeoBar, 'x' | 'y' | 'w' | 'h'>[], sources: readonly (readonly [number, number])[]): Span[][] {
  const nodes: { x: number; y: number }[] = [];
  const nodeAt = (px: number, py: number): number => {
    const found = nodes.findIndex((n) => Math.abs(n.x - px) < NEAR && Math.abs(n.y - py) < NEAR);
    return found >= 0 ? found : nodes.push({ x: px, y: py }) - 1;
  };
  const queue = [...new Set(sources.map(([x, y]) => nodeAt(x, y)))];
  for (const { points } of wires) {
    for (let i = 0; i < points.length; i += 2) {
      nodeAt(points[i]!, points[i + 1]!);
    }
  }

  const pieces: { a: number; b: number; wire: number; from: number; to: number }[] = [];
  const known = new Set<string>();
  const links: number[][] = nodes.map(() => []);
  wires.forEach(({ points }, wire) => {
    for (let i = 2; i < points.length; i += 2) {
      const [x1, y1, x2, y2] = [points[i - 2]!, points[i - 1]!, points[i]!, points[i + 1]!];
      const long = Math.abs(x2 - x1) + Math.abs(y2 - y1);
      if (long < NEAR) {
        continue;
      }
      const cuts = nodes
        .map((n, id) => ({ id, along: ((n.x - x1) * Math.sign(x2 - x1) + (n.y - y1) * Math.sign(y2 - y1)) / long, off: x1 === x2 ? Math.abs(n.x - x1) : Math.abs(n.y - y1) }))
        .filter((c) => c.off < NEAR && c.along > -NEAR / long && c.along < 1 + NEAR / long)
        .sort((a, b) => a.along - b.along);
      for (let c = 1; c < cuts.length; c++) {
        const [a, b] = [cuts[c - 1]!, cuts[c]!];
        const key = `${Math.min(a.id, b.id)} ${Math.max(a.id, b.id)}`;
        if (known.has(key)) {
          continue;
        }
        known.add(key);
        const base = i / 2 - 1;
        const place = (along: number): number => base + Math.round(Math.min(1, Math.max(0, along)) * 1e6) / 1e6;
        links[a.id]!.push(b.id);
        links[b.id]!.push(a.id);
        pieces.push({ a: a.id, b: b.id, wire, from: place(a.along), to: place(b.along) });
      }
    }
  });
  for (const bar of bars) {
    const touching = nodes.flatMap((n, id) => (n.x > bar.x - NEAR && n.x < bar.x + bar.w + NEAR && n.y > bar.y - NEAR && n.y < bar.y + bar.h + NEAR ? [id] : []));
    touching.forEach((id) => links[id]!.push(...touching.filter((other) => other !== id)));
  }

  const order = new Int32Array(nodes.length).fill(-1);
  queue.forEach((start, i) => (order[start] = i));
  for (let at = 0; at < queue.length; at++) {
    for (const next of links[queue[at]!]!) {
      if (order[next]! < 0) {
        order[next] = queue.push(next) - 1;
      }
    }
  }
  const result: Span[][] = wires.map(() => []);
  for (const { a, b, wire, from, to } of pieces) {
    // What cannot be reached from here keeps the direction in which it was drawn.
    const forward = order[a]! < 0 || order[a]! <= order[b]!;
    const spans = result[wire]!;
    const last = spans.at(-1);
    if (last && forward && last.to === from && last.from < last.to) {
      last.to = to;
    } else if (last && !forward && last.from === from && last.from > last.to) {
      last.from = to;
    } else {
      spans.push(forward ? { from, to } : { from: to, to: from });
    }
  }
  return result;
}

/** Wires that are one piece of metal, and the pins that can drive it. */
interface Shared {
  wires: number[];
  bars: GeoBar[];
  /** Places of the pins that may drive, by the number of the part; -1 is the module's own pin. */
  pins: Map<number, [number, number][]>;
  spans: Map<string, Span[][]>;
}

/** What is known about the directions in one kind of module. */
export class Currents {
  private readonly groups: Shared[] = [];
  /** For each wire, its stretches, or null where the drawing already runs from the driver to the reader. */
  private readonly flow: (Span[] | null)[];

  constructor(private readonly kit: Kit) {
    const { cell, inside, roots, children } = kit;
    const { wires, nodes, bars, ports } = inside!;
    this.flow = wires.map(() => null);
    const nets = cell.nets!;
    const rootOf = (net: number, offset = 0): number => roots[nets[net]!.offset + offset]!;
    const groups = new Map<number, Shared>();
    const owner = new Map<number, Shared>();
    const start = (net: number): Shared => {
      const group: Shared = { wires: [], bars: [], pins: new Map(), spans: new Map() };
      groups.set(net, group);
      for (let t = 0; t < nets[net]!.width; t++) {
        owner.set(rootOf(net, t), group);
      }
      return group;
    };
    if (inside!.board) {
      nets.filter((net) => net.role !== 'power').forEach((net) => start(net.id));
    } else {
      for (const port of ports) {
        if (cell.ports.find((p) => p.name === port.port)!.direction === 'inout') {
          start(cell.portNets![port.port]!).pins.set(-1, [[port.x, port.y]]);
        }
      }
    }
    if (groups.size === 0) {
      return;
    }
    wires.forEach((wire, i) => owner.get(roots[wire.trits[0]![0]]!)?.wires.push(i));
    bars.forEach((bar) => owner.get(rootOf(bar.net))?.bars.push(bar));
    nodes.forEach((node) => {
      const child = children[node.instance]!.cell;
      for (const pin of node.pins) {
        const slice = cell.instances![node.instance]!.connections[pin.port]?.[0];
        const group = slice && owner.get(rootOf(slice[0], slice[1]));
        const direction = child.ports.find((p) => p.name === pin.port)!.direction;
        if (group && direction !== 'in' && child.kind !== 'passive') {
          group.pins.set(node.instance, [...(group.pins.get(node.instance) ?? []), [node.x + pin.x, node.y + pin.y]]);
        }
      }
    });
    for (const group of groups.values()) {
      if (group.wires.length === 0 || group.pins.size === 0) {
        continue;
      }
      if (group.pins.size === 1) {
        this.apply(group, [...group.pins.keys()]);
      } else {
        this.groups.push(group);
      }
    }
  }

  of(part: Part): readonly (Span[] | null)[] {
    for (const group of this.groups) {
      this.apply(group, this.driver(part, group));
    }
    return this.flow;
  }

  private apply(group: Shared, drivers: readonly number[]): void {
    const key = drivers.join();
    let spans = group.spans.get(key);
    if (!spans) {
      const { wires } = this.kit.inside!;
      spans = spansFrom(group.wires.map((i) => wires[i]!), group.bars, drivers.flatMap((driver) => group.pins.get(driver)!));
      group.spans.set(key, spans);
    }
    group.wires.forEach((wire, i) => (this.flow[wire] = spans[i]!));
  }

  private driver(part: Part, group: Shared): number[] {
    if (this.kit.inside!.board) {
      return speakers(part, [...group.pins.keys()]);
    }
    let through = -1;
    for (const index of group.pins.keys()) {
      if (index < 0) {
        continue;
      }
      const child = this.kit.children[index]!.cell;
      if (child.ports.some((p) => p.name === 'EN')) {
        if (levelAt(part, index, 'EN') === LEVEL_PLUS) {
          return [index];
        }
      } else {
        through = index;
      }
    }
    // The part passes the bus on to parts further inside; whether they drive it is decided by the bus itself.
    return through >= 0 && speaks(part) ? [through] : group.pins.has(-1) ? [-1] : [...group.pins.keys()].slice(0, 1);
  }
}

/** The stretches of each wire of an open module in the direction away from whoever drives it now. */
export function flowOf(part: Part): readonly (Span[] | null)[] {
  const { kit } = part;
  kit.currents ??= new Currents(kit);
  return kit.currents.of(part);
}

function levelAt(part: Part, index: number, port: string): number {
  const slice = part.kit.cell.instances![index]!.connections[port]?.[0];
  return slice && part.levels ? part.levels[part.kit.cell.nets![slice[0]]!.offset + slice[1]]! : -1;
}

/**
 * The chips that drive a shared bus of the board, by the rules of the bus: the processor while it writes, otherwise
 * the memory controller for memory, and the selected chip for a port. Between the memory chips and their controller
 * the selected ones speak, each on its own lines.
 */
function speakers(board: Part, chips: readonly number[]): number[] {
  const ports = (index: number): PortDto[] => board.kit.children[index]!.cell.ports;
  const has = (index: number, port: string, direction: string): boolean => ports(index).some((p) => p.name === port && p.direction === direction);
  const selected = chips.filter((i) => ports(i).some((p) => /^(BANK_)?SEL/.test(p.name) && p.direction === 'in' && levelAt(board, i, p.name) === LEVEL_PLUS));
  const master = chips.find((i) => has(i, 'RW', 'out'));
  if (master === undefined) {
    return selected.length > 0 ? selected : [...chips];
  }
  if (levelAt(board, master, 'RW') === LEVEL_MINUS) {
    return [master];
  }
  if (levelAt(board, master, 'SPACE') !== LEVEL_MINUS) {
    return [chips.find((i) => has(i, 'SPACE', 'in')) ?? master];
  }
  return selected.length > 0 ? selected : [master];
}

/** Whether the chip that this part lies in drives the bus of the board. */
function speaks(part: Part): boolean {
  let chip = part;
  while (chip.parent && !chip.parent.kit.inside?.board && !chip.parent.kit.inside?.sheet) {
    chip = chip.parent;
  }
  const board = chip.parent;
  if (!board) {
    return true;
  }
  const isSpeaker = (index: number): boolean => board.kit.children[index]!.cell.ports.some((p) => p.name === 'D' && p.direction === 'inout');
  return speakers(board, board.kit.children.flatMap((_, i) => (isSpeaker(i) ? [i] : []))).includes(chip.index);
}
