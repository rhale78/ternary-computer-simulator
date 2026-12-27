import type { CellDto, InstanceDto, PortDto } from '../../net/protocol';
import { LEVEL_FLOATING, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { LEVEL_UNKNOWN } from '../draw/palette';
import type { GeoBar, GeoNode, GeoWire, Geometry, Outline, Pin, Side } from '../layout/types';
import { digits } from './digits';
import { BAR, type Diagram, type Pins, type Writer } from './types';

/** A diagram as the explorer takes it: a module with nets, parts and a drawing, and the levels of all its nets. */
export interface Drawn {
  cell: CellDto;
  /** The cells of the blocks, in the order of the instances. */
  blocks: CellDto[];
  draw(outline: Outline): Geometry;
}

const notes = new WeakMap<CellDto, ReadonlyMap<string, string>>();

/** What an inner wire of a diagram is for. */
export const noteOf = (cell: CellDto, net: string): string | null => notes.get(cell)?.get(net) ?? null;

/** @param real The part as the design has it: its pins stay the pins of the drawing. */
export function build(diagram: Diagram, real: CellDto): Drawn {
  const nets: NonNullable<CellDto['nets']> = [];
  let offset = 0;
  const add = (name: string, width: number, role: PortDto['role']): void => {
    nets.push({ id: nets.length, name, width, role, binary: false, offset });
    offset += width;
  };
  real.ports.forEach((port) => add(port.name, port.width, port.role));
  Object.entries(diagram.nets).forEach(([name, net]) => add(name, net.width, net.role ?? 'data'));
  const netOf = (name: string): (typeof nets)[number] => {
    const net = nets.find((n) => n.name === name);
    if (!net) {
      throw new Error(`${diagram.cell}: there is no wire ${name}.`);
    }
    return net;
  };

  const names = Object.keys(diagram.blocks);
  const ends = names.map((): Map<string, PortDto> => new Map());
  const instances = names.map((name): InstanceDto => ({ name, cell: `${diagram.cell}.${name}`, title: diagram.blocks[name]!.title, kind: 'macro', connections: {} }));
  const connect = (end: unknown, net: (typeof nets)[number], first: number, width: number, direction: 'in' | 'out'): void => {
    const [block, pin] = typeof end === 'string' ? (end.split('.') as [string, string?]) : [''];
    if (pin === undefined) {
      return;
    }
    const index = names.indexOf(block);
    if (index < 0 || !diagram.blocks[block]!.pins[pin]) {
      throw new Error(`${diagram.cell}: there is no pin ${end}.`);
    }
    instances[index]!.connections[pin] = [[net.id, first, width]];
    ends[index]!.set(pin, { name: pin, direction: diagram.blocks[block]!.both?.includes(pin) ? 'inout' : direction, width, role: net.role, binary: false });
  };
  for (const [name, from, ...rest] of diagram.wires) {
    const { net, first, width } = sliceOf(name, netOf);
    connect(from, net, first, width, 'out');
    connect(rest.at(-1), net, first, width, 'in');
  }

  const cell: CellDto = {
    ...real,
    nets,
    // These name wires of the real circuit, not those of the drawing.
    aliases: undefined,
    portNets: Object.fromEntries(real.ports.map((port, id) => [port.name, id])),
    instances,
  };
  notes.set(cell, new Map(Object.entries(diagram.nets).map(([name, net]) => [name, net.about])));
  const blocks = names.map((name, i): CellDto => ({
    name: `${diagram.cell}.${name}`,
    title: diagram.blocks[name]!.title,
    summary: diagram.blocks[name]!.about,
    doc: '',
    kind: 'macro',
    ports: [...ends[i]!.values()],
    totals: { gates: 0, flops: 0, transistors: 0 },
  }));
  return { cell, blocks, draw: (outline) => lay(diagram, cell, blocks, outline) };
}

type Net = NonNullable<CellDto['nets']>[number];

/** "ROW[6..11]" are six trits of ROW, "SELECT[0]" is one. */
function sliceOf(name: string, netOf: (name: string) => Net): { net: Net; first: number; width: number } {
  const [, whole = name, low, high = low] = /^(.*?)(?:\[(\d+)(?:\.\.(\d+))?\])?$/.exec(name) ?? [];
  const net = netOf(whole);
  return low === undefined ? { net, first: 0, width: net.width } : { net, first: Number(low), width: Number(high) - Number(low) + 1 };
}

function lay(diagram: Diagram, cell: CellDto, blocks: CellDto[], outline: Outline): Geometry {
  const widthOf = (port: string): number => cell.ports.find((p) => p.name === port)!.width;
  // Without places of its own the drawing takes the border of the box, so that the wires go on where they arrive.
  const scale = diagram.h / outline.h;
  const w = diagram.ports ? diagram.w : outline.w * scale;
  const ports = diagram.ports
    ? Object.entries(diagram.ports).map(([port, [side, along]]): Pin => ({ port, side, width: widthOf(port), ...onSide(side, along, w, diagram.h) }))
    : outline.pins.map((pin): Pin => ({ ...pin, x: pin.x * scale, y: pin.y * scale }));
  const nodes = blocks.map((block, instance): GeoNode => {
    const plan = diagram.blocks[cell.instances![instance]!.name]!;
    const [x, y, bw, bh] = plan.at;
    return { instance, x, y, w: bw, h: bh, pins: block.ports.map((p): Pin => ({ port: p.name, side: plan.pins[p.name]![0], width: p.width, ...onSide(plan.pins[p.name]![0], plan.pins[p.name]![1], bw, bh) })) };
  });
  const place = (end: string): { x: number; y: number; side: Side; port: boolean } => {
    const [name, pin] = end.split('.') as [string, string?];
    if (pin === undefined) {
      const port = ports.find((p) => p.port === name);
      if (!port) {
        throw new Error(`${diagram.cell}: there is no pin ${end}.`);
      }
      return { ...port, port: true };
    }
    const node = nodes.find((n) => cell.instances![n.instance]!.name === name)!;
    const at = node.pins.find((p) => p.port === pin)!;
    return { x: node.x + at.x, y: node.y + at.y, side: at.side, port: false };
  };

  const dots: number[] = [];
  const bars = (diagram.bars ?? []).map(([net, x, y, high]): GeoBar => ({ kind: 'split', x, y, w: BAR, h: high, net: cell.nets!.findIndex((n) => n.name === net) }));
  const onBar = (x: number, y: number): boolean => bars.some((b) => x >= b.x && x <= b.x + b.w && y >= b.y && y <= b.y + b.h);
  const wires: GeoWire[] = [];
  for (const [name, from, ...rest] of diagram.wires) {
    const { net, first, width } = sliceOf(name, (wanted) => cell.nets!.find((n) => n.name === wanted)!);
    const last = rest.at(-1)!;
    const to = typeof last === 'string' ? place(last) : { x: (last as [number, number])[0], y: (last as [number, number])[1], side: 'W' as const };
    const start = typeof from === 'string' ? place(from) : { x: from[0], y: from[1], side: null };
    const points = [start.x, start.y];
    let level = start.side === 'W' || start.side === 'E';
    if (start.side === null && onBar(start.x, start.y)) {
      level = true;
    } else if (start.side === null) {
      // A branch leaves its wire across, never along it.
      const lies = directionAt(wires.filter((wire) => wire.net === net.id), start.x, start.y);
      if (lies === null) {
        throw new Error(`${diagram.cell}: no wire ${name} passes ${start.x}, ${start.y}.`);
      }
      level = lies === 'upright';
      dots.push(wires.length, start.x, start.y);
    }
    for (const corner of rest.slice(0, -1) as number[]) {
      points.push(level ? corner : points.at(-2)!, level ? points.at(-1)! : corner);
      level = !level;
    }
    const [x, y] = [points.at(-2)!, points.at(-1)!];
    if (Math.abs(x - to.x) > 0.01 && Math.abs(y - to.y) > 0.01) {
      points.push(level ? to.x : x, level ? y : to.y);
      level = !level;
    }
    points.push(to.x, to.y);
    const arrives = Math.abs(points.at(-1)! - points.at(-3)!) <= 0.01;
    if (arrives !== (to.side === 'W' || to.side === 'E') || (Math.abs(points.at(-2)! - points.at(-4)!) > 0.01 && Math.abs(points.at(-1)! - points.at(-3)!) > 0.01)) {
      throw new Error(`${diagram.cell}: the wire ${name} does not arrive straight at ${String(rest.at(-1))}.`);
    }
    if (typeof last !== 'string' && !onBar(to.x, to.y)) {
      dots.push(wires.length, to.x, to.y);
    }
    wires.push({ net: net.id, trits: [[net.offset + first, width]], width, points });
  }
  return { cell: cell.name, w, h: diagram.h, ports, nodes, wires, bars, dots, labels: [] };
}

function directionAt(wires: readonly GeoWire[], x: number, y: number): 'level' | 'upright' | null {
  const between = (v: number, a: number, b: number): boolean => v > Math.min(a, b) - 0.01 && v < Math.max(a, b) + 0.01;
  for (const { points: p } of wires) {
    for (let i = 2; i < p.length; i += 2) {
      if (between(x, p[i - 2]!, p[i]!) && between(y, p[i - 1]!, p[i + 1]!)) {
        return p[i - 1] === p[i + 1] ? 'level' : 'upright';
      }
    }
  }
  return null;
}

const onSide = (side: Side, along: number, w: number, h: number): { x: number; y: number } =>
  side === 'W' ? { x: 0, y: along } : side === 'E' ? { x: w, y: along } : side === 'N' ? { x: along, y: 0 } : { x: along, y: h };

/** Where the trits of a name lie among the levels that the server sends. */
export type Places = ReadonlyMap<string, { offset: number; width: number }>;

export const placesOf = (list: readonly { name: string; width: number; offset?: number }[]): Places => {
  let next = 0;
  return new Map(
    list.map((net) => {
      const offset = net.offset ?? next;
      next = offset + net.width;
      return [net.name, { offset, width: net.width }];
    }),
  );
};

export class Reader implements Pins {
  constructor(
    private readonly places: Places,
    readonly levels: Uint8Array,
  ) {}

  on(name: string): boolean {
    return this.level(name) === LEVEL_PLUS;
  }

  level(name: string, trit = 0): number {
    const place = this.places.get(name);
    return place ? this.levels[place.offset + trit]! : LEVEL_FLOATING;
  }

  value(name: string, first = 0, count?: number): number | null {
    const place = this.places.get(name);
    if (!place) {
      return null;
    }
    let value = 0;
    for (let i = first + (count ?? place.width - first) - 1; i >= first; i--) {
      const level = this.levels[place.offset + i]!;
      if (level > LEVEL_PLUS) {
        return null;
      }
      value = value * 3 + level - LEVEL_ZERO;
    }
    return value;
  }
}

/** The levels of all wires of a diagram, from the real ones. */
export function levelsOf<F>(diagram: Diagram<F>, cell: CellDto, pins: Reader, facts: F): Uint8Array {
  const nets = cell.nets!;
  const last = nets.at(-1)!;
  const levels = new Uint8Array(last.offset + last.width).fill(LEVEL_FLOATING);
  const at = (name: string): (typeof nets)[number] => {
    const net = nets.find((n) => n.name === name);
    if (!net) {
      throw new Error(`${diagram.cell}: there is no wire ${name}.`);
    }
    return net;
  };
  for (const port of cell.ports) {
    const { offset, width } = at(port.name);
    for (let i = 0; i < width; i++) {
      levels[offset + i] = pins.level(port.name, i);
    }
  }
  const writer: Writer = {
    value(name, value) {
      const { offset, width } = at(name);
      levels.set(value === null ? new Uint8Array(width).fill(LEVEL_FLOATING) : digits(value, width), offset);
    },
    flag(name, on) {
      levels[at(name).offset] = on ? LEVEL_PLUS : LEVEL_ZERO;
    },
    unknown(name) {
      const { offset, width } = at(name);
      levels.fill(LEVEL_UNKNOWN, offset, offset + width);
    },
    copy(name, from) {
      const { offset, width } = at(name);
      const source = at(from).offset;
      levels.copyWithin(offset, source, source + width);
    },
  };
  diagram.drive(facts, writer, pins);
  return levels;
}
