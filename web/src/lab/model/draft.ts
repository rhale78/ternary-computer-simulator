import { endKey, JOINT, JOINT_PIN, newPart, sameEnd, type Circuit, type End, type Part, type Wire } from './circuit';
import { boxOf, cut, flip, lengthOf, overlaps, pinPoint, STEP, tidy, together, type Box } from './geometry';
import type { PartLibrary } from './library';
import { Netlist } from './nets';
import { RouteMap, type Terminal } from './route';

/** A circuit while it is being edited. What did not change keeps its identity in the result. */
export class Draft {
  readonly parts: Map<number, Part>;
  readonly wires: Map<number, Wire>;
  private next: number;

  constructor(
    circuit: Circuit,
    private readonly library: PartLibrary,
  ) {
    this.parts = new Map(circuit.parts.map((part) => [part.id, part]));
    this.wires = new Map(circuit.wires.map((wire) => [wire.id, wire]));
    this.next = circuit.next;
  }

  done(): Circuit {
    return { parts: [...this.parts.values()], wires: [...this.wires.values()], next: this.next };
  }

  addPart(part: Omit<Part, 'id'>): Part {
    const made = { ...part, id: this.next++ };
    this.parts.set(made.id, made);
    return made;
  }

  addWire(from: End, to: End, points: number[], manual?: boolean): Wire {
    const wire: Wire = { id: this.next++, from, to, points, ...(manual && { manual }) };
    this.wires.set(wire.id, wire);
    return wire;
  }

  isJoint(id: number): boolean {
    return this.parts.get(id)?.type === JOINT;
  }

  point(end: End): Terminal {
    const at = pinPoint(this.library, this.parts.get(end.part)!, end.pin)!;
    return this.isJoint(end.part) ? { x: at.x, y: at.y } : at;
  }

  private joint(x: number, y: number): End {
    const { id: _, ...part } = newPart(0, JOINT, x, y);
    return { part: this.addPart(part).id, pin: JOINT_PIN };
  }

  /** Wires at a pin or joint. */
  wiresAt(end: End): Wire[] {
    return [...this.wires.values()].filter((wire) => sameEnd(wire.from, end) || sameEnd(wire.to, end));
  }

  /** Puts a joint into a wire, or answers the end of the wire if that is where the point lies. */
  split(id: number, along: number): End {
    const wire = this.wires.get(id)!;
    const length = lengthOf(wire.points);
    if (along <= 0 || along >= length) {
      return along <= 0 ? wire.from : wire.to;
    }
    const [first, second] = cut(wire.points, along);
    const joint = this.joint(second[0]!, second[1]!);
    this.wires.set(id, { ...wire, to: joint, points: first });
    this.addWire(joint, wire.to, second, wire.manual);
    return joint;
  }

  // -- Ways -----------------------------------------------------------------------------------------------------------

  /** Lays some wires anew. The others stay exactly where they are. */
  reroute(ids: ReadonlySet<number>): void {
    if (ids.size === 0) {
      return;
    }
    const circuit = this.done();
    const nets = new Netlist(circuit, this.library);
    const list = [...ids].map((id) => this.wires.get(id)!);
    const map = new RouteMap(circuit, this.library, (wire) => nets.ofWire(wire.id), ids, []);
    const gap = (wire: Wire): number => {
      const [a, b] = [this.point(wire.from), this.point(wire.to)];
      return Math.abs(a.x - b.x) + Math.abs(a.y - b.y);
    };
    for (const wire of list.sort((a, b) => gap(a) - gap(b))) {
      const share = !this.isJoint(wire.from.part) && !this.isJoint(wire.to.part);
      const points = map.route(this.point(wire.from), this.point(wire.to), [nets.ofWire(wire.id)], share);
      const laid: Wire = { id: wire.id, from: wire.from, to: wire.to, points };
      this.wires.set(wire.id, laid);
      map.add(laid);
    }
  }

  /**
   * Lays every wire anew that touches one of the parts or runs through it.
   * @param along How a wire between two moved parts moves with them. It keeps its shape where that reaches both pins.
   */
  follow(moved: ReadonlySet<number>, along?: (points: readonly number[]) => number[]): void {
    const boxes: Box[] = [...moved].filter((id) => !this.isJoint(id)).map((id) => boxOf(this.library, this.parts.get(id)!));
    const again = new Set<number>();
    for (const wire of this.wires.values()) {
      const from = moved.has(wire.from.part);
      const to = moved.has(wire.to.part);
      const carried = from && to && along ? along(wire.points) : null;
      if (carried && this.reaches(wire, carried)) {
        this.wires.set(wire.id, { ...wire, points: carried });
      } else if (from || to) {
        const bent = wire.manual ? this.bend(wire) : null;
        if (bent) {
          this.wires.set(wire.id, bent);
        } else {
          again.add(wire.id);
        }
      } else if (!wire.manual && boxes.some((box) => crosses(wire.points, box))) {
        again.add(wire.id);
      }
    }
    this.reroute(again);
    this.settle();
  }

  /** Keeps the shape the user gave to a wire and only moves its ends. Null when that leads through a part. */
  private bend(wire: Wire): Wire | null {
    const points = [...wire.points];
    if (points.length < 8) {
      return null;
    }
    [wire.from, wire.to].forEach((end, i) => {
      const at = this.point(end);
      const [x, y, nx, ny] = i === 0 ? [0, 1, 2, 3] : [points.length - 2, points.length - 1, points.length - 4, points.length - 3];
      const flat = points[y] === points[ny];
      points[flat ? ny : nx] = flat ? at.y : at.x;
      points[x] = at.x;
      points[y] = at.y;
    });
    const bent = { ...wire, points: tidy(points) };
    const blocked = [...this.parts.values()].some((part) => part.type !== JOINT && crosses(bent.points, boxOf(this.library, part)));
    return blocked || !this.leavesWell(bent) ? null : bent;
  }

  private reaches(wire: Wire, points: readonly number[]): boolean {
    const [a, b] = [this.point(wire.from), this.point(wire.to)];
    return points[0] === a.x && points[1] === a.y && points.at(-2) === b.x && points.at(-1) === b.y;
  }

  private leavesWell(wire: Wire): boolean {
    const check = (end: End, p: readonly number[]): boolean => {
      const { side } = this.point(end);
      if (side === undefined || p.length < 4) {
        return true;
      }
      return Math.sign(p[2]! - p[0]!) === STEP[side].x && Math.sign(p[3]! - p[1]!) === STEP[side].y;
    };
    return check(wire.from, wire.points) && check(wire.to, flip(wire.points));
  }

  // -- Joints ---------------------------------------------------------------------------------------------------------

  /** Puts joints where wires of a net part, and removes those that join nothing. */
  settle(): void {
    const most = 200 + 4 * this.wires.size;
    for (let i = 0; i < most && this.shareBeginnings(); i++) {
      // Each round moves one joint further along.
    }
    this.clean();
  }

  /** Joints with two wires become one wire, joints with one wire vanish with it. */
  clean(): void {
    const again = new Set<number>();
    for (let changed = true; changed; ) {
      changed = false;
      for (const part of this.parts.values()) {
        if (part.type !== JOINT) {
          continue;
        }
        const here = { part: part.id, pin: JOINT_PIN };
        const wires = this.wiresAt(here);
        if (wires.length > 2) {
          continue;
        }
        wires.forEach((wire) => this.wires.delete(wire.id));
        this.parts.delete(part.id);
        changed = true;
        if (wires.length === 2) {
          const [a, b] = wires.map((wire) => outward(wire, here)) as [Outward, Outward];
          if (!sameEnd(a.far, b.far)) {
            const keep = wires[0]!;
            const manual = wires.some((wire) => wire.manual);
            const merged: Wire = { id: keep.id, from: a.far, to: b.far, points: tidy([...flip(a.points), ...b.points]), ...(manual && { manual }) };
            this.wires.set(merged.id, merged);
            again.delete(wires[1]!.id);
            if (!this.leavesWell(merged)) {
              again.add(merged.id);
            }
          }
        }
      }
    }
    this.reroute(new Set([...again].filter((id) => this.wires.has(id))));
  }

  /**
   * Where two wires leave a pin or joint side by side, the common stretch becomes one wire and the joint moves to the
   * place where they part. Returns whether anything changed.
   */
  private shareBeginnings(): boolean {
    const ends = new Map<string, { here: End; all: Wire[] }>();
    for (const wire of this.wires.values()) {
      for (const here of [wire.from, wire.to]) {
        const key = endKey(here);
        const known = ends.get(key);
        if (known) {
          known.all.push(wire);
        } else {
          ends.set(key, { here, all: [wire] });
        }
      }
      if (wire.points.length < 4 && this.mergeJoint(wire)) {
        return true;
      }
    }
    for (const { here, all } of ends.values()) {
      if (all.length < 2) {
        continue;
      }
      const wires = all.map((wire) => outward(wire, here)).filter((wire) => wire.points.length >= 4);
      for (const first of wires) {
        const group = wires.filter((wire) => wire === first || together(first.points, wire.points) > 0);
        if (group.length < 2) {
          continue;
        }
        const shared = Math.min(...group.filter((wire) => wire !== first).map((wire) => together(first.points, wire.points)));
        const whole = group.find((wire) => lengthOf(wire.points) <= shared);
        if (whole) {
          group.filter((wire) => wire !== whole).forEach((wire) => this.begin(wire, whole.far, shared));
          return true;
        }
        const [stretch, rest] = cut(first.points, shared);
        const others = wires.filter((wire) => !group.includes(wire));
        if (this.isJoint(here.part) && others.length <= 1 && all.length === wires.length) {
          this.parts.set(here.part, { ...this.parts.get(here.part)!, x: rest[0]!, y: rest[1]! });
          group.forEach((wire) => this.begin(wire, here, shared));
          others.forEach((wire) => this.put(wire, here, tidy([...flip(stretch), ...wire.points])));
        } else {
          const joint = this.joint(rest[0]!, rest[1]!);
          group.forEach((wire) => this.begin(wire, joint, shared));
          this.addWire(here, joint, stretch);
        }
        return true;
      }
    }
    return false;
  }

  /** A joint that came to lie on its neighbour is not needed. */
  private mergeJoint(wire: Wire): boolean {
    const joint = this.isJoint(wire.from.part) ? wire.from : this.isJoint(wire.to.part) ? wire.to : null;
    if (!joint) {
      return false;
    }
    const other = joint === wire.from ? wire.to : wire.from;
    this.wires.delete(wire.id);
    for (const rest of this.wiresAt(joint)) {
      const out = outward(rest, joint);
      this.put(out, other, out.points);
    }
    this.parts.delete(joint.part);
    return true;
  }

  /** Lets a wire begin somewhere else, a little further along its way. */
  private begin(wire: Outward, at: End, along: number): void {
    if (sameEnd(wire.far, at)) {
      this.wires.delete(wire.id);
      return;
    }
    this.put(wire, at, cut(wire.points, along)[1]);
  }

  private put(wire: Outward, at: End, points: number[]): void {
    const { manual } = this.wires.get(wire.id)!;
    this.wires.set(wire.id, { id: wire.id, from: at, to: wire.far, points, ...(manual && { manual }) });
  }
}

/** A wire seen from one of its ends. */
interface Outward {
  id: number;
  far: End;
  points: number[];
}

const outward = (wire: Wire, here: End): Outward =>
  sameEnd(wire.from, here) ? { id: wire.id, far: wire.to, points: wire.points } : { id: wire.id, far: wire.from, points: flip(wire.points) };

/** Runs through the inside of a box. Along its border does not count. */
export function crosses(points: readonly number[], box: Box): boolean {
  for (let i = 2; i < points.length; i += 2) {
    const x = Math.min(points[i]!, points[i - 2]!);
    const y = Math.min(points[i + 1]!, points[i - 1]!);
    const piece = { x, y, w: Math.abs(points[i]! - points[i - 2]!) || 0.5, h: Math.abs(points[i + 1]! - points[i - 1]!) || 0.5 };
    if (overlaps(piece, { x: box.x + 1, y: box.y + 1, w: box.w - 2, h: box.h - 2 })) {
      return true;
    }
  }
  return false;
}
