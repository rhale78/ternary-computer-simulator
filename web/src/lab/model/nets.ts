import { endKey, type Circuit, type End } from './circuit';
import type { Pin, PartLibrary } from './library';

export interface NetPin {
  end: End;
  pin: Pin;
}

/** Everything that hangs on one piece of wire. */
export interface Net {
  pins: NetPin[];
  /** Ids of its wires. */
  wires: number[];
}

/** Which pins are connected. A pin without a wire is a net of its own. */
export class Netlist {
  readonly nets: Net[] = [];
  private readonly byEnd = new Map<string, number>();
  private readonly byWire = new Map<number, number>();

  constructor(circuit: Circuit, library: PartLibrary) {
    const pins: NetPin[] = [];
    const index = new Map<string, number>();
    for (const part of circuit.parts) {
      for (const pin of library.shape(part).pins) {
        const end = { part: part.id, pin: pin.name };
        index.set(endKey(end), pins.length);
        pins.push({ end, pin });
      }
    }
    const parent = pins.map((_, i) => i);
    const root = (i: number): number => {
      while (parent[i] !== i) {
        parent[i] = parent[parent[i]!]!;
        i = parent[i]!;
      }
      return i;
    };
    for (const wire of circuit.wires) {
      const a = index.get(endKey(wire.from));
      const b = index.get(endKey(wire.to));
      if (a !== undefined && b !== undefined) {
        parent[root(a)] = root(b);
      }
    }
    const numbers = new Map<number, number>();
    pins.forEach((pin, i) => {
      const top = root(i);
      let net = numbers.get(top);
      if (net === undefined) {
        net = this.nets.length;
        numbers.set(top, net);
        this.nets.push({ pins: [], wires: [] });
      }
      this.nets[net]!.pins.push(pin);
      this.byEnd.set(endKey(pin.end), net);
    });
    for (const wire of circuit.wires) {
      const net = this.byEnd.get(endKey(wire.from));
      if (net !== undefined) {
        this.nets[net]!.wires.push(wire.id);
        this.byWire.set(wire.id, net);
      }
    }
  }

  /** Number of the net at a pin, or -1 when there is no such pin. */
  at(end: End): number {
    return this.byEnd.get(endKey(end)) ?? -1;
  }

  ofWire(id: number): number {
    return this.byWire.get(id) ?? -1;
  }
}
