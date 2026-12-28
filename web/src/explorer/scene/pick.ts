import { classOf } from './filters';
import { HALF_OPEN, sizeOf, type PinSpot, type Renderer, type Sight, type Spot } from '../draw/renderer';
import { NetTrace } from './trace';
import { range } from '../layout/netlist';
import { pinTrits } from '../names/facts';
import { thicknessOf } from '../names/place';
import type { Part } from './part';
import { pinAt } from './pin';

/** Pixels a pointer may miss a wire by. */
const REACH = 6;

/** Finds the innermost thing under the pointer in the picture that was drawn last. */
export function pick(renderer: Renderer, px: number, py: number): Spot | null {
  for (let i = renderer.count - 1; i >= 0; i--) {
    const s = renderer.sights[i]!;
    if (s.alpha < 0.5 || px < s.x || py < s.y || px > s.x + s.w || py > s.y + s.h) {
      continue;
    }
    if (s.part.kit.schematic) {
      const node = nearestNode(s, px, py);
      return node < 0 ? { kind: 'part', part: s.part, close: true } : { kind: 'part', part: s.part, node };
    }
    const pinned = pinUnder(s, px, py);
    if (pinned) {
      return pinned;
    }
    const wire = nearestWire(renderer, s, px, py);
    if (wire >= 0) {
      const { trits } = s.part.kit.inside!.wires[wire]!;
      return { kind: 'net', at: s.part, wire, trace: NetTrace.from(s.part, trits.flatMap(([first, count]) => range(first, count))) };
    }
    const child = partAt(s, px, py);
    if (child >= 0 && (renderer.look.filters.passives || s.part.kit.children[child]!.cell.kind !== 'passive')) {
      const { w, h } = s.part.kit.inside!.nodes[child]!;
      return { kind: 'part', part: s.part.child(child), ...(sizeOf(w * s.k, h * s.k) >= HALF_OPEN && { close: true }) };
    }
    return s.depth === 0 ? null : { kind: 'part', part: s.part, close: true };
  }
  return null;
}

/** What the card at the pointer speaks of. A part has one only while it is seen from outside; wires and pins always have one. */
export const cardFor = (spot: Spot | null): Spot | null => (spot?.kind === 'part' && spot.close ? null : spot);

/** What a click selects. On an empty place in the part `at` that the camera is in, or in one around it, nothing: so one can let go everywhere. */
export function clicked(spot: Spot | null, at: Part | null): Spot | null {
  if (spot?.kind === 'part' && spot.close) {
    for (let part = at; part; part = part.parent) {
      if (part === spot.part) {
        return null;
      }
    }
  }
  return spot;
}

/** A pin that explains itself. On its pad the wire is meant as well, on its name within the part the part. */
function pinUnder(s: Sight, px: number, py: number): Spot | null {
  const found = pinAt(s.part.kit.inside!, (px - s.x) / s.k, (py - s.y) / s.k, s.k);
  if (!found) {
    return null;
  }
  const part = found.child < 0 ? s.part : s.part.child(found.child);
  if (!part.kit.cell.ports.find((port) => port.name === found.port)?.doc) {
    return null;
  }
  const pin: PinSpot = { part, port: found.port };
  const trits = found.child < 0 ? portTrits(s.part, found.port) : pinTrits(part, found.port);
  return trits.length === 0 || (found.child >= 0 && partAt(s, px, py) === found.child) ? { kind: 'part', part, pin } : { kind: 'net', at: s.part, wire: -1, trace: NetTrace.from(s.part, trits), pin };
}

/** The wire behind a pin, seen from inside the part. */
function portTrits({ kit: { cell } }: Part, port: string): number[] {
  const net = cell.nets?.[cell.portNets?.[port] ?? -1];
  return net ? range(net.offset, net.width) : [];
}

function partAt(s: Sight, px: number, py: number): number {
  const x = (px - s.x) / s.k;
  const y = (py - s.y) / s.k;
  return s.part.kit.inside!.nodes.findIndex((n) => x >= n.x && y >= n.y && x <= n.x + n.w && y <= n.y + n.h);
}

function nearestWire(renderer: Renderer, s: Sight, px: number, py: number): number {
  const { kit } = s.part;
  const g = kit.inside!;
  const x = (px - s.x) / s.k;
  const y = (py - s.y) / s.k;
  const reach = REACH / s.k;
  let best = -1;
  let bestDistance = Infinity;
  for (let i = 0; i < g.wires.length; i++) {
    const b = i * 4;
    const { bounds } = kit;
    const half = thicknessOf(g, g.wires[i]!, s.k) / 2 / s.k;
    const far = reach + half;
    if (x < bounds[b]! - far || y < bounds[b + 1]! - far || x > bounds[b + 2]! + far || y > bounds[b + 3]! + far) {
      continue;
    }
    if (!renderer.look.filters[classOf(kit.cell.nets![g.wires[i]!.net]!)]) {
      continue;
    }
    const p = g.wires[i]!.points;
    for (let k = 2; k < p.length; k += 2) {
      const dx = Math.max(Math.min(p[k - 2]!, p[k]!) - x, 0, x - Math.max(p[k - 2]!, p[k]!));
      const dy = Math.max(Math.min(p[k - 1]!, p[k + 1]!) - y, 0, y - Math.max(p[k - 1]!, p[k + 1]!));
      const middle = Math.hypot(dx, dy);
      if (middle > far) {
        continue;
      }
      // On both of two crossing wires, the one whose middle is nearer is meant.
      const distance = Math.max(0, middle - half) + middle * 0.001;
      if (distance < bestDistance) {
        bestDistance = distance;
        best = i;
      }
    }
  }
  return best;
}

/** The wire between transistors under the pointer, or -1. */
function nearestNode(s: Sight, px: number, py: number): number {
  const schematic = s.part.schematic!;
  const x = (px - s.x) / s.k;
  const y = (py - s.y) / s.k;
  let best = -1;
  let bestDistance = REACH / s.k;
  const look = (node: number, p: readonly number[], ox: number, oy: number): void => {
    for (let k = 2; k < p.length; k += 2) {
      const dx = Math.max(Math.min(p[k - 2]!, p[k]!) + ox - x, 0, x - ox - Math.max(p[k - 2]!, p[k]!));
      const dy = Math.max(Math.min(p[k - 1]!, p[k + 1]!) + oy - y, 0, y - oy - Math.max(p[k - 1]!, p[k + 1]!));
      const distance = Math.hypot(dx, dy);
      if (distance < bestDistance) {
        bestDistance = distance;
        best = node;
      }
    }
  };
  schematic.drawing.wires.forEach((wire) => look(wire.node, wire.points, schematic.ox, schematic.oy));
  schematic.leads.forEach((lead) => look(lead.node, lead.points, 0, 0));
  return best;
}
