import type { CellDto, NetSlice } from '../../net/protocol';
import type { GeoBar, TritRun } from './types';

/** A place where a wire can end. node: 'i' + instance index, 'b' + bar index, or 'root' for the module's own ports. */
export interface Terminal {
  node: string;
  port: string;
}

export interface Link {
  from: Terminal;
  to: Terminal;
  net: number;
  trits: TritRun[];
  width: number;
}

export interface Bar {
  kind: GeoBar['kind'];
  net: number;
  inputs: string[];
  outputs: string[];
}

export interface Netlist {
  bars: Bar[];
  links: Link[];
}

interface Source extends Terminal {
  width: number;
}

/** A stretch of a source: trits start to start + width - 1 of that pin. */
interface Piece {
  source: number;
  start: number;
  width: number;
}

/**
 * Turns the nets of a module into point to point links between pins, and adds a bar wherever a bus has to be split,
 * put together, or shared by several drivers. Works trit by trit, so any mixture of slices and renamed wires comes
 * out as the fewest possible bars.
 */
export function buildNetlist(cell: CellDto, children: ReadonlyMap<string, CellDto>): Netlist {
  const nets = cell.nets ?? [];
  const total = nets.reduce((sum, net) => sum + net.width, 0);
  const root = tritRoots(cell);
  const netOf = new Int32Array(total);
  nets.forEach((net) => netOf.fill(net.id, net.offset, net.offset + net.width));
  const expand = (slices: NetSlice[]): number[] => slices.flatMap(([net, offset, width]) => range(nets[net]!.offset + offset, width));

  const sources: Source[] = [];
  const readers: (Terminal & { trits: number[] })[] = [];
  /** For each electrical trit, the pins that drive it as [source, position in that pin]. */
  const drivers: [number, number][][] = Array.from({ length: total }, () => []);
  const drive = (terminal: Terminal, trits: number[]): void => {
    sources.push({ ...terminal, width: trits.length });
    trits.forEach((t, i) => drivers[root[t]!]!.push([sources.length - 1, i]));
  };

  const shared: (Terminal & { trits: number[] })[] = [];
  for (const port of cell.ports) {
    const net = nets[cell.portNets![port.name]!]!;
    const end = { node: 'root', port: port.name, trits: range(net.offset, net.width) };
    if (port.direction === 'in') {
      drive(end, end.trits);
    } else {
      (port.direction === 'out' ? readers : shared).push(end);
    }
  }
  (cell.instances ?? []).forEach((instance, index) => {
    for (const port of children.get(instance.cell)!.ports) {
      const slices = instance.connections[port.name];
      if (!slices) {
        continue;
      }
      const end = { node: `i${index}`, port: port.name, trits: expand(slices) };
      if (port.direction === 'out' || port.direction === 'inout') {
        drive(end, end.trits);
      } else {
        readers.push(end);
      }
    }
  });
  // Two-way ports of the module, and wires nobody drives: they still need a point to start from.
  for (const end of [...shared, ...readers]) {
    if (end.trits.every((t) => drivers[root[t]!]!.length === 0)) {
      drive(end, end.trits);
      (end as { done?: boolean }).done = true;
    }
  }
  const ends = [...shared, ...readers].filter((end) => !(end as { done?: boolean }).done);

  const bars: Bar[] = [];
  const links: Link[] = [];
  /** Split bar of each source that has one. */
  const splits = new Map<number, string>();
  const tritsOfSource = new Map<number, number[]>();
  const connect = (from: Terminal, to: Terminal, trits: number[]): void => {
    links.push({ from, to, net: netOf[trits[0]!]!, trits: toRuns(trits), width: trits.length });
  };

  /** Trits with several drivers get a bar that stands for the shared wire and is then the only driver. */
  const seen = new Uint8Array(total);
  for (let first = 0; first < total; first++) {
    const group = drivers[root[first]!]!;
    if (group.length < 2 || seen[root[first]!]) {
      continue;
    }
    const trits: number[] = [];
    for (let t = first; t < total; t++) {
      const next = drivers[root[t]!]!;
      const step = t - first;
      if (next.length !== group.length || !next.every(([s, p], i) => s === group[i]![0] && p === group[i]![1] + step)) {
        break;
      }
      trits.push(t);
      seen[root[t]!] = 1;
    }
    const bar: Bar = { kind: 'shared', net: netOf[first]!, inputs: [], outputs: ['out'] };
    const node = `b${bars.push(bar) - 1}`;
    const members = group.map(([s, p]): Piece => ({ source: s, start: p, width: trits.length }));
    sources.push({ node, port: 'out', width: trits.length });
    const self = sources.length - 1;
    trits.forEach((t, i) => (drivers[root[t]!] = [[self, i]]));
    members.forEach((piece, i) => {
      bar.inputs.push(`in${i}`);
      tap(piece, { node, port: `in${i}` }, trits);
    });
  }

  function tap(piece: Piece, to: Terminal, trits: number[]): void {
    const source = sources[piece.source]!;
    if (piece.width === source.width) {
      connect(source, to, trits);
      return;
    }
    let node = splits.get(piece.source);
    if (!node) {
      node = `b${bars.push({ kind: 'split', net: netOf[trits[0]!]!, inputs: ['in'], outputs: [] }) - 1}`;
      splits.set(piece.source, node);
      const whole = wholeOf(piece.source);
      connect(source, { node, port: 'in' }, whole);
      bars[Number(node.slice(1))]!.net = netOf[whole[0]!]!;
    }
    const port = `${piece.start}+${piece.width}`;
    const outputs = bars[Number(node.slice(1))]!.outputs;
    if (!outputs.includes(port)) {
      outputs.push(port);
    }
    connect({ node, port }, to, trits);
  }

  function wholeOf(source: number): number[] {
    let trits = tritsOfSource.get(source);
    if (!trits) {
      trits = new Array<number>(sources[source]!.width).fill(0);
      const s = sources[source]!;
      if (s.node === 'root') {
        const net = nets[cell.portNets![s.port]!]!;
        trits = range(net.offset, net.width);
      } else if (s.node.startsWith('i')) {
        trits = expand(cell.instances![Number(s.node.slice(1))]!.connections[s.port]!);
      } else {
        for (let t = total - 1; t >= 0; t--) {
          const [d] = drivers[root[t]!]!;
          if (d?.[0] === source) {
            trits[d[1]] = t;
          }
        }
      }
      tritsOfSource.set(source, trits);
    }
    return trits;
  }

  const joins = new Map<string, string>();
  for (const end of ends) {
    const pieces: (Piece & { trits: number[] })[] = [];
    for (const t of end.trits) {
      const driver = drivers[root[t]!]![0];
      if (!driver) {
        continue;
      }
      const last = pieces.at(-1);
      if (last && last.source === driver[0] && last.start + last.width === driver[1]) {
        last.width++;
        last.trits.push(t);
      } else {
        pieces.push({ source: driver[0], start: driver[1], width: 1, trits: [t] });
      }
    }
    if (pieces.length === 1) {
      tap(pieces[0]!, end, pieces[0]!.trits);
    } else if (pieces.length > 1) {
      const key = pieces.map((p) => `${p.source}:${p.start}+${p.width}`).join();
      let node = joins.get(key);
      if (!node) {
        const bar: Bar = { kind: 'join', net: netOf[end.trits[0]!]!, inputs: [], outputs: ['out'] };
        node = `b${bars.push(bar) - 1}`;
        joins.set(key, node);
        pieces.forEach((piece, i) => {
          bar.inputs.push(`in${i}`);
          tap(piece, { node: node!, port: `in${i}` }, piece.trits);
        });
      }
      connect({ node, port: 'out' }, end, end.trits);
    }
  }
  return { bars, links };
}

/** For each trit of the module, the first trit that is the same piece of metal. */
export function tritRoots(cell: CellDto): Int32Array {
  const nets = cell.nets ?? [];
  const parent = new Int32Array(nets.reduce((sum, net) => sum + net.width, 0)).map((_, i) => i);
  const find = (t: number): number => {
    while (parent[t] !== t) {
      parent[t] = parent[parent[t]!]!;
      t = parent[t]!;
    }
    return t;
  };
  for (const alias of cell.aliases ?? []) {
    const flat = (slices: NetSlice[]): number[] => slices.flatMap(([net, offset, width]) => range(nets[net]!.offset + offset, width));
    const target = flat(alias.target);
    flat(alias.source).forEach((s, i) => {
      const a = find(s);
      const b = find(target[i]!);
      parent[Math.max(a, b)] = Math.min(a, b);
    });
  }
  return parent.map((_, i) => find(i));
}

export const range = (start: number, count: number): number[] => Array.from({ length: count }, (_, i) => start + i);

export function toRuns(trits: number[]): TritRun[] {
  const runs: TritRun[] = [];
  for (const t of trits) {
    const last = runs.at(-1);
    if (last && last[0] + last[1] === t) {
      last[1]++;
    } else {
      runs.push([t, 1]);
    }
  }
  return runs;
}
