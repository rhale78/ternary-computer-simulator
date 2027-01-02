import { JOINT, newPart, partOf, sameEnd, type Circuit, type End, type Part, type Turn } from './circuit';
import { Draft } from './draft';
import { boundsOf, boxOf, nearest, overlaps, pinPoint, shift, tidy, type Box, type Spot } from './geometry';
import { freshContact, isContact } from './contacts';
import { INPUTS, INSTRUMENTS, isInstrument, type PartLibrary, type Side } from './library';
import { Netlist } from './nets';
import { RouteMap, type Terminal } from './route';

/** Every change of a circuit. All functions answer a new circuit, or the same one when nothing changed. */

/** Where a new wire begins or ends: at a pin, or somewhere on a wire. */
export type Target = { kind: 'pin'; end: End } | { kind: 'wire'; wire: number; x: number; y: number };

export type NewPart = Pick<Part, 'type' | 'x' | 'y'> & Partial<Part>;

export function addPart(circuit: Circuit, library: PartLibrary, part: NewPart): Circuit {
  const draft = new Draft(circuit, library);
  const { id: _, ...plain } = newPart(0, part.type, part.x, part.y, {
    ...part,
    name: part.name ?? freshName(circuit, part.type),
    ...(isContact(part.type) && { value: part.value ?? freshContact(circuit, part.type) }),
  });
  const added = draft.addPart(plain);
  draft.follow(new Set([added.id]));
  return joinTouching(draft.done(), library, new Set([added.id]));
}

const INPUT_NAMES = 'ABCDEFGHIJKLMNOPQRSTUVW';
const OUTPUT_NAMES = 'XYZWVUTSRQPONM';

export function freshName(circuit: Circuit, type: string): string {
  const letters = isInstrument(type) ? INSTRUMENTS[type].letters : null;
  if (type === 'text') {
    return 'Note';
  }
  if (letters === null) {
    return '';
  }
  const used = new Set(circuit.parts.map((part) => part.name));
  const names = letters === 'inputs' ? INPUT_NAMES : OUTPUT_NAMES;
  for (let round = 0; ; round++) {
    for (const letter of names) {
      const name = round === 0 ? letter : `${letter}${round}`;
      if (!used.has(name)) {
        return name;
      }
    }
  }
}

/** Joins two places by a wire, along the given corners if there are any. */
export function connect(circuit: Circuit, library: PartLibrary, a: Target, b: Target, corners: readonly (readonly [number, number])[] = []): Circuit {
  const draft = new Draft(circuit, library);
  const from = resolve(draft, a);
  const to = resolve(draft, b);
  if (!from || !to) {
    return circuit;
  }
  const now = draft.done();
  const nets = new Netlist(now, library);
  const own = [nets.at(from), nets.at(to)];
  if (own[0] === own[1]) {
    return circuit;
  }
  const map = new RouteMap(now, library, (wire) => nets.ofWire(wire.id), new Set(), corners.map(([x, y]) => ({ x, y })));
  const stops: Terminal[] = [draft.point(from), ...corners.map(([x, y]) => ({ x, y })), draft.point(to)];
  const share = a.kind === 'pin' && b.kind === 'pin' && corners.length === 0;
  draft.addWire(from, to, through(map, stops, own, share), corners.length > 0);
  draft.settle();
  return draft.done();
}

/** The way a wire would take, for showing it while the user pulls. */
export function preview(circuit: Circuit, library: PartLibrary, a: Target, b: Target | Spot, corners: readonly (readonly [number, number])[]): number[] {
  const at = (target: Target | Spot): Terminal => {
    if (!('kind' in target)) {
      return target;
    }
    if (target.kind === 'wire') {
      return { x: target.x, y: target.y };
    }
    const part = partOf(circuit, target.end.part)!;
    const point = pinPoint(library, part, target.end.pin)!;
    return part.type === JOINT ? { x: point.x, y: point.y } : point;
  };
  const nets = new Netlist(circuit, library);
  const netAt = (target: Target): number => (target.kind === 'pin' ? nets.at(target.end) : nets.ofWire(target.wire));
  const own = 'kind' in b ? [netAt(a), netAt(b)] : [netAt(a)];
  const stops = [at(a), ...corners.map(([x, y]) => ({ x, y })), at(b)];
  const map = new RouteMap(circuit, library, (wire) => nets.ofWire(wire.id), new Set(), stops);
  return through(map, stops, own, a.kind === 'pin' && corners.length === 0);
}

function through(map: RouteMap, stops: readonly Terminal[], own: readonly number[], share: boolean): number[] {
  const points: number[] = [];
  let not: Side | undefined;
  for (let i = 1; i < stops.length; i++) {
    const leg = map.route({ ...stops[i - 1]!, ...(not && { not }) }, stops[i]!, own, share);
    points.push(...leg);
    if (leg.length >= 4) {
      // The next leg must not run back over this one, or the corner would be lost.
      const [dx, dy] = [leg.at(-2)! - leg.at(-4)!, leg.at(-1)! - leg.at(-3)!];
      not = dx > 0 ? 'W' : dx < 0 ? 'E' : dy > 0 ? 'N' : 'S';
    }
  }
  return tidy(points);
}

function resolve(draft: Draft, target: Target): End | null {
  if (target.kind === 'pin') {
    return draft.parts.has(target.end.part) ? target.end : null;
  }
  const wire = draft.wires.get(target.wire);
  if (wire) {
    return draft.split(wire.id, nearest(wire.points, target.x, target.y).along);
  }
  // Both ends on one wire: the first split has cut it, so the place lies on its other half.
  for (const other of draft.wires.values()) {
    const place = nearest(other.points, target.x, target.y);
    if (place.gap === 0) {
      return draft.split(other.id, place.along);
    }
  }
  return null;
}

/** A pin that lies on another pin or on a wire touches it, so they are connected. */
export function joinTouching(circuit: Circuit, library: PartLibrary, ids: ReadonlySet<number>): Circuit {
  let result = circuit;
  for (const id of ids) {
    const part = partOf(result, id);
    for (const pin of part ? library.shape(part).pins : []) {
      const at = pinPoint(library, part!, pin.name)!;
      for (const other of result.parts) {
        const touching = other.id === id ? undefined : library.shape(other).pins.find((p) => other.x + p.x === at.x && other.y + p.y === at.y);
        if (touching) {
          result = connect(result, library, { kind: 'pin', end: { part: id, pin: pin.name } }, { kind: 'pin', end: { part: other.id, pin: touching.name } });
        }
      }
      const end = { part: id, pin: pin.name };
      const wire = result.wires.find((other) => !sameEnd(other.from, end) && !sameEnd(other.to, end) && nearest(other.points, at.x, at.y).gap === 0);
      if (wire) {
        result = connect(result, library, { kind: 'pin', end }, { kind: 'wire', wire: wire.id, x: at.x, y: at.y });
      }
    }
  }
  return result;
}

/** Joints between moving parts move along, wherever they are. */
function withJoints(circuit: Circuit, ids: ReadonlySet<number>): Set<number> {
  const moving = new Set([...circuit.parts.filter((part) => part.type === JOINT).map((part) => part.id), ...ids]);
  for (let changed = true; changed; ) {
    changed = false;
    for (const wire of circuit.wires) {
      for (const [near, far] of [[wire.from.part, wire.to.part], [wire.to.part, wire.from.part]] as const) {
        if (moving.has(near) && !ids.has(near) && !moving.has(far)) {
          moving.delete(near);
          changed = true;
        }
      }
    }
  }
  return moving;
}

export function moveParts(circuit: Circuit, library: PartLibrary, ids: ReadonlySet<number>, dx: number, dy: number): Circuit {
  if (dx === 0 && dy === 0) {
    return circuit;
  }
  const moving = withJoints(circuit, ids);
  const draft = new Draft(circuit, library);
  for (const id of moving) {
    const part = draft.parts.get(id);
    if (part) {
      draft.parts.set(id, { ...part, x: part.x + dx, y: part.y + dy });
    }
  }
  draft.follow(moving, (points) => shift(points, dx, dy));
  return draft.done();
}

/** Turns or mirrors parts around their common middle. Instruments with writing on them are mirrored instead of turned. */
export function turnParts(circuit: Circuit, library: PartLibrary, ids: ReadonlySet<number>, how: 'turn' | 'mirror'): Circuit {
  const bounds = boundsOf(library, circuit, ids);
  if (!bounds) {
    return circuit;
  }
  const alone = [...ids].filter((id) => partOf(circuit, id)?.type !== JOINT).length === 1;
  const moving = withJoints(circuit, ids);
  const middle = { x: bounds.x + bounds.w / 2, y: bounds.y + bounds.h / 2 };
  if (!alone && how === 'turn' && (middle.x + middle.y) % 10 !== 0) {
    // Around a point between the lines of the grid the parts would not land on them. Steps of 20 keep it from wandering.
    if (middle.x % 10 !== 0) {
      middle.x = Math.round(middle.x / 20) * 20;
    } else {
      middle.y = Math.round(middle.y / 20) * 20;
    }
  }
  const draft = new Draft(circuit, library);
  for (const id of moving) {
    const part = draft.parts.get(id);
    if (!part) {
      continue;
    }
    const box = boxOf(library, part);
    const [cx, cy] = [box.x + box.w / 2 - middle.x, box.y + box.h / 2 - middle.y];
    const turns = how === 'turn' && (library.turns(part.type) || !alone);
    const next: Part = { ...part };
    if (!library.turns(part.type)) {
      next.mirror = turns ? part.mirror : !part.mirror;
    } else if (how === 'turn') {
      next.turn = ((part.turn + 1) % 4) as Turn;
    } else {
      next.mirror = !part.mirror;
      next.turn = ((4 - part.turn) % 4) as Turn;
    }
    const { w, h } = library.shape(next);
    const [nx, ny] = turns ? [-cy, cx] : [-cx, cy];
    next.x = snap(middle.x + nx - w / 2);
    next.y = snap(middle.y + ny - h / 2);
    draft.parts.set(id, next);
  }
  draft.follow(moving, (points) =>
    points.map((v, i) => {
      if (how === 'mirror') {
        return i % 2 === 0 ? 2 * middle.x - v : v;
      }
      return i % 2 === 0 ? middle.x - (points[i + 1]! - middle.y) : middle.y + (points[i - 1]! - middle.x);
    }),
  );
  return draft.done();
}

export const snap = (v: number): number => Math.round(v / 10) * 10;

export function removeItems(circuit: Circuit, library: PartLibrary, parts: ReadonlySet<number>, wires: ReadonlySet<number>): Circuit {
  const draft = new Draft(circuit, library);
  parts.forEach((id) => draft.parts.delete(id));
  for (const wire of circuit.wires) {
    if (wires.has(wire.id) || parts.has(wire.from.part) || parts.has(wire.to.part)) {
      draft.wires.delete(wire.id);
    }
  }
  draft.clean();
  return draft.done();
}

/** Changes settings of a part. Wires of pins that no longer exist go away, the others follow. */
export function changePart(circuit: Circuit, library: PartLibrary, id: number, change: Partial<Omit<Part, 'id'>>): Circuit {
  const part = partOf(circuit, id);
  if (!part) {
    return circuit;
  }
  const next = { ...part, ...change };
  const draft = new Draft(circuit, library);
  draft.parts.set(id, next);
  if (library.shape(part) !== library.shape(next)) {
    const names = new Set(library.shape(next).pins.map((pin) => pin.name));
    for (const wire of circuit.wires) {
      if ([wire.from, wire.to].some((end) => end.part === id && !names.has(end.pin))) {
        draft.wires.delete(wire.id);
      }
    }
    draft.clean();
    draft.follow(new Set([id]));
  }
  return draft.done();
}

export const setWidth = (circuit: Circuit, library: PartLibrary, id: number, width: number): Circuit => changePart(circuit, library, id, { width });

/** Moves one straight piece of a wire sideways. The wire keeps the shape from then on. */
export function movePiece(circuit: Circuit, library: PartLibrary, id: number, piece: number, delta: number): Circuit {
  const draft = new Draft(circuit, library);
  const wire = draft.wires.get(id);
  if (!wire || delta === 0) {
    return circuit;
  }
  const p = [...wire.points];
  const i = piece * 2;
  const flat = p[i + 1] === p[i + 3];
  const [dx, dy] = flat ? [0, delta] : [delta, 0];
  const last = i + 4 >= p.length;
  const middle = [p[i]! + dx, p[i + 1]! + dy, p[i + 2]! + dx, p[i + 3]! + dy];
  // An end piece keeps a short stub at its pin.
  const stub = (at: number, toward: number): number[] => {
    const step = 10 * Math.sign(flat ? p[toward]! - p[at]! : p[toward + 1]! - p[at + 1]!);
    return flat ? [p[at]!, p[at + 1]!, p[at]! + step, p[at + 1]!] : [p[at]!, p[at + 1]!, p[at]!, p[at + 1]! + step];
  };
  const before = i === 0 ? stub(0, 2) : p.slice(0, i);
  const after = last ? stub(p.length - 2, i) : p.slice(i + 4);
  if (i === 0) {
    middle[flat ? 0 : 1] = before[flat ? 2 : 3]!;
  }
  if (last) {
    middle[flat ? 2 : 3] = after[flat ? 2 : 3]!;
    after.push(...after.splice(0, 2));
  }
  draft.wires.set(id, { ...wire, points: tidy([...before, ...middle, ...after]), manual: true });
  draft.settle();
  return draft.done();
}

/** Lays wires as if they had just been drawn. */
export function straighten(circuit: Circuit, library: PartLibrary, wires: ReadonlySet<number>): Circuit {
  const draft = new Draft(circuit, library);
  draft.reroute(new Set([...wires].filter((id) => draft.wires.has(id))));
  draft.settle();
  return draft.done();
}

/** Some parts with the wires between them. */
export function copyParts(circuit: Circuit, library: PartLibrary, ids: ReadonlySet<number>): Circuit {
  const all = withJoints(circuit, ids);
  const wires = circuit.wires.filter((wire) => all.has(wire.from.part) && all.has(wire.to.part));
  const used = new Set(wires.flatMap((wire) => [wire.from.part, wire.to.part]));
  const parts = circuit.parts.filter((part) => all.has(part.id) && (part.type !== JOINT || used.has(part.id)));
  return removeItems({ parts, wires, next: circuit.next }, library, new Set(), new Set());
}

export function paste(circuit: Circuit, library: PartLibrary, piece: Circuit, dx: number, dy: number): { circuit: Circuit; added: Set<number> } {
  const draft = new Draft(circuit, library);
  const ids = new Map<number, number>();
  let named = circuit;
  for (const { id, ...part } of piece.parts) {
    const taken = part.name !== '' && part.type !== 'text' && named.parts.some((other) => other.name === part.name);
    const made = draft.addPart({ ...part, x: part.x + dx, y: part.y + dy, name: taken ? freshName(named, part.type) : part.name,
      // Two answers on one pin fight, two readers of one pin do not.
      ...(part.type === 'topin' && named.parts.some((other) => other.type === 'topin' && other.value === part.value) && { value: freshContact(named, 'topin') }),
    });
    ids.set(id, made.id);
    named = { ...named, parts: [...named.parts, made] };
  }
  for (const wire of piece.wires) {
    const points = wire.points.map((v, i) => v + (i % 2 === 0 ? dx : dy));
    draft.addWire({ ...wire.from, part: ids.get(wire.from.part)! }, { ...wire.to, part: ids.get(wire.to.part)! }, points, wire.manual);
  }
  return { circuit: draft.done(), added: new Set(ids.values()) };
}

/** The place nearest to the wanted one where a box touches nothing. */
export function freePlace(circuit: Circuit, library: PartLibrary, size: { w: number; h: number }, near: Spot): Spot {
  const taken: Box[] = circuit.parts.filter((part) => part.type !== JOINT).map((part) => boxOf(library, part));
  const start = { x: snap(near.x), y: snap(near.y) };
  for (let ring = 0; ring < 80; ring++) {
    for (let i = -ring; i <= ring; i++) {
      for (const [cx, cy] of [[i, -ring], [i, ring], [-ring, i], [ring, i]] as const) {
        const spot = { x: start.x + cx * 20, y: start.y + cy * 20 };
        const box = { x: spot.x - 20, y: spot.y - 10, w: size.w + 40, h: size.h + 20 };
        if (!taken.some((other) => overlaps(box, other))) {
          return spot;
        }
      }
    }
  }
  return start;
}

export const isInput = (part: Part): boolean => INPUTS.has(part.type);
