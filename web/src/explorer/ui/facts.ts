import type { CellDto, DesignDto, NetSlice } from '../../net/protocol';
import { tritRoots } from '../layout/netlist';

/** Longest chains of gates through a cell. Null stands for "no way". */
interface Chains {
  /** From an input to an output, for each output. */
  through: Map<string, Map<string, number>>;
  /** From a register inside to an output. */
  start: Map<string, number>;
  longest: number;
}

export interface Place {
  cell: CellDto;
  /** How often that module contains the part. */
  count: number;
  /** One of them, as a path from the board. */
  path: string;
}

/** Answers about parts that need the whole design: how deep, how often, and where. */
export class Facts {
  private readonly chains = new Map<string, Chains>();
  private readonly examples = new Map<string, string>();
  private readonly counts = new Map<string, number>();

  constructor(
    top: string,
    private readonly cells: ReadonlyMap<string, CellDto>,
  ) {
    // Breadth first, so that the example of a cell is one near the board.
    const queue = [top];
    this.examples.set(top, '');
    while (queue.length > 0) {
      const name = queue.shift()!;
      const path = this.examples.get(name)!;
      for (const instance of cells.get(name)?.instances ?? []) {
        if (!this.examples.has(instance.cell)) {
          this.examples.set(instance.cell, path === '' ? instance.name : `${path}/${instance.name}`);
          queue.push(instance.cell);
        }
      }
    }
    this.count(top);
  }

  /** Fetches all cells of a design. They are few, because equal parts share one definition. */
  static async load(design: DesignDto, fetch: (name: string) => Promise<CellDto>): Promise<Facts> {
    const known = new Map<string, CellDto>();
    let names = [design.top];
    while (names.length > 0) {
      const found = await Promise.all(names.map(fetch));
      found.forEach((cell) => known.set(cell.name, cell));
      names = [...new Set(found.flatMap((cell) => cell.instances?.map((i) => i.cell) ?? []))].filter((name) => !known.has(name));
    }
    return new Facts(design.top, known);
  }

  /** The largest number of gates that a signal passes one after the other between registers or pins. */
  chain(name: string): number {
    return this.chainsOf(name).longest;
  }

  uses(name: string): { total: number; places: Place[] } {
    const places: Place[] = [];
    let total = 0;
    for (const cell of this.cells.values()) {
      const same = cell.instances?.filter((i) => i.cell === name) ?? [];
      const outer = this.examples.get(cell.name);
      if (same.length > 0 && outer !== undefined) {
        total += same.length * (this.counts.get(cell.name) ?? 0);
        places.push({ cell, count: same.length, path: outer === '' ? same[0]!.name : `${outer}/${same[0]!.name}` });
      }
    }
    places.sort((a, b) => b.count - a.count);
    return { total, places };
  }

  private count(top: string): void {
    const order: string[] = [];
    const seen = new Set<string>();
    const visit = (name: string): void => {
      if (!seen.has(name)) {
        seen.add(name);
        this.cells.get(name)?.instances?.forEach((i) => visit(i.cell));
        order.unshift(name);
      }
    };
    visit(top);
    this.counts.set(top, 1);
    for (const name of order) {
      const times = this.counts.get(name) ?? 0;
      this.cells.get(name)?.instances?.forEach((i) => this.counts.set(i.cell, (this.counts.get(i.cell) ?? 0) + times));
    }
  }

  private chainsOf(name: string): Chains {
    let chains = this.chains.get(name);
    if (!chains) {
      const cell = this.cells.get(name)!;
      chains = cell.kind === 'module' ? this.moduleChains(cell) : leafChains(cell);
      this.chains.set(name, chains);
    }
    return chains;
  }

  private moduleChains(cell: CellDto): Chains {
    const roots = tritRoots(cell);
    const trits = (slices: NetSlice[]): number[] => slices.flatMap(([net, first, count]) => Array.from({ length: count }, (_, i) => roots[cell.nets![net]!.offset + first + i]!));
    const portTrits = (port: string): number[] => {
      const net = cell.nets![cell.portNets![port]!]!;
      return trits([[net.id, 0, net.width]]);
    };
    const drivers = new Map<number, { chains: Chains; port: string; inputs: ReadonlyMap<string, number[]> }[]>();
    const readers: number[] = [];
    let longest = 0;
    for (const instance of cell.instances!) {
      const child = this.cells.get(instance.cell)!;
      const chains = this.chainsOf(instance.cell);
      longest = Math.max(longest, chains.longest);
      const inputs = new Map(Object.entries(instance.connections).map(([port, slices]) => [port, trits(slices)]));
      for (const port of child.ports) {
        const wires = inputs.get(port.name) ?? [];
        if (port.direction === 'in') {
          readers.push(...wires);
        } else {
          wires.forEach((t) => drivers.set(t, [...(drivers.get(t) ?? []), { chains, port: port.name, inputs }]));
        }
      }
    }
    // Longest way to each wire from one source: an input of the module, or its registers.
    const arrival = (source: string | null): ((trit: number) => number) => {
      const from = new Set(source === null ? [] : portTrits(source));
      const known = new Map<number, number>();
      const at = (trit: number): number => {
        const before = known.get(trit);
        if (before !== undefined) {
          return before;
        }
        // Also ends the search in a circle, as buses with several drivers form them.
        known.set(trit, -Infinity);
        let best = from.has(trit) ? 0 : -Infinity;
        for (const { chains, port, inputs } of drivers.get(trit) ?? []) {
          if (source === null) {
            best = Math.max(best, chains.start.get(port) ?? -Infinity);
          }
          for (const [input, depth] of chains.through.get(port) ?? []) {
            for (const t of inputs.get(input) ?? []) {
              best = Math.max(best, at(t) + depth);
            }
          }
        }
        known.set(trit, best);
        return best;
      };
      return at;
    };
    const through = new Map<string, Map<string, number>>();
    const start = new Map<string, number>();
    const outputs = cell.ports.filter((p) => p.direction !== 'in').map((p) => ({ name: p.name, trits: portTrits(p.name) }));
    outputs.forEach((o) => through.set(o.name, new Map()));
    for (const source of [null, ...cell.ports.filter((p) => p.direction !== 'out').map((p) => p.name)]) {
      const at = arrival(source);
      for (const output of outputs) {
        const depth = output.name === source ? -Infinity : Math.max(-Infinity, ...output.trits.map(at));
        if (depth > -Infinity) {
          if (source === null) {
            start.set(output.name, depth);
          } else {
            through.get(output.name)!.set(source, depth);
          }
          longest = Math.max(longest, depth);
        }
      }
      for (const trit of readers) {
        longest = Math.max(longest, at(trit));
      }
    }
    return { through, start, longest };
  }
}

function leafChains(cell: CellDto): Chains {
  const outputs = cell.ports.filter((p) => p.direction !== 'in');
  if (cell.kind === 'gate' || cell.kind === 'tristate') {
    const inputs = cell.ports.filter((p) => p.direction === 'in');
    return { through: new Map(outputs.map((o) => [o.name, new Map(inputs.map((i) => [i.name, 1]))])), start: new Map(), longest: 1 };
  }
  // Registers, constants and memory start new chains.
  return { through: new Map(), start: new Map(outputs.map((o) => [o.name, 0])), longest: 0 };
}
