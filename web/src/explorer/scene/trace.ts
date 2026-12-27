import type { NetSlice } from '../../net/protocol';
import type { Part } from './part';

/**
 * One wire followed through all levels. It is described by trits of the highest module that contains it, and worked out
 * for the modules below on demand while drawing.
 */
export class NetTrace {
  private readonly known = new Map<Part, ReadonlySet<number> | null>();

  private constructor(
    readonly owner: Part,
    /** Representative trits (see tritRoots) in the owner. */
    readonly trits: ReadonlySet<number>,
  ) {
    this.known.set(owner, trits);
  }

  /** Number of the net in the owner. */
  get net(): number {
    const lowest = Math.min(...this.trits);
    return this.owner.kit.cell.nets!.find((net) => lowest >= net.offset && lowest < net.offset + net.width)?.id ?? -1;
  }

  /** Starts from some trits of a module and climbs as long as the wire leaves through a port. */
  static from(part: Part, trits: Iterable<number>): NetTrace {
    let owner = part;
    let set = new Set([...trits].map((t) => owner.kit.roots[t]!));
    while (owner.parent !== null && owner.instance !== null) {
      const outside = new Set<number>();
      const { cell, roots } = owner.kit;
      const parent = owner.parent;
      for (const port of cell.ports) {
        const net = cell.nets![cell.portNets![port.name]!]!;
        const slices = owner.instance.connections[port.name];
        if (!slices) {
          continue;
        }
        const outer = flatten(parent, slices);
        for (let i = 0; i < port.width; i++) {
          if (set.has(roots[net.offset + i]!)) {
            outside.add(parent.kit.roots[outer[i]!]!);
          }
        }
      }
      if (outside.size === 0) {
        break;
      }
      owner = parent;
      set = outside;
    }
    return new NetTrace(owner, set);
  }

  /** The trits of the wire inside a module, or null when it does not go there. */
  inside(part: Part): ReadonlySet<number> | null {
    const known = this.known.get(part);
    if (known !== undefined) {
      return known;
    }
    let result: Set<number> | null = null;
    const above = part.parent ? this.inside(part.parent) : null;
    if (above && part.instance && part.kit.cell.nets) {
      const { cell, roots } = part.kit;
      for (const port of cell.ports) {
        const slices = part.instance.connections[port.name];
        if (!slices) {
          continue;
        }
        const net = cell.nets![cell.portNets![port.name]!]!;
        flatten(part.parent!, slices).forEach((t, i) => {
          if (above.has(part.parent!.kit.roots[t]!)) {
            (result ??= new Set()).add(roots[net.offset + i]!);
          }
        });
      }
    }
    this.known.set(part, result);
    return result;
  }
}

/** The trits of a module behind some slices, lowest first. */
export function flatten(part: Part, slices: NetSlice[]): number[] {
  const nets = part.kit.cell.nets!;
  const trits: number[] = [];
  for (const [net, offset, width] of slices) {
    for (let i = 0; i < width; i++) {
      trits.push(nets[net]!.offset + offset + i);
    }
  }
  return trits;
}
