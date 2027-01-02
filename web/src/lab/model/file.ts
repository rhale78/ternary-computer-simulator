import { EMPTY, newPart, type Circuit, type End, type Part, type Turn, type Wire } from './circuit';
import { CONTACTS, isContact } from './contacts';
import { Draft } from './draft';
import { snap } from './edit';
import { pinPoint } from './geometry';
import { MAX_WIDTH, type PartLibrary } from './library';

/** A circuit as it is saved and exported. */
export interface CircuitFile {
  name: string;
  /** The exercise it answers. */
  exercise?: string;
  circuit: Circuit;
}

const FORMAT = 'ternarysim circuit';

export const packed = (file: CircuitFile): object => ({ format: FORMAT, version: 1, ...file });
export const writeFile = (file: CircuitFile): string => JSON.stringify(packed(file), null, 1);

/** Nothing lies further out than this, so that no file can ask for a board without end. */
const FAR = 10_000;

type Loose = Record<string, unknown>;
const isObject = (value: unknown): value is Loose => typeof value === 'object' && value !== null;
const number = (value: unknown, fallback: number): number => (typeof value === 'number' && Number.isFinite(value) ? value : fallback);

/** Reads a circuit from anywhere. Throws a sentence when it is none; parts that are unknown here are left out and counted. */
export function readFile(value: unknown, library: PartLibrary): { file: CircuitFile; dropped: number } {
  if (!isObject(value) || value['format'] !== FORMAT || !isObject(value['circuit'])) {
    throw new Error('This is not a circuit from the lab.');
  }
  const { parts, wires } = value['circuit'];
  if (!Array.isArray(parts) || !Array.isArray(wires)) {
    throw new Error('This is not a circuit from the lab: it has no parts.');
  }
  const known = new Map<number, Part>();
  let dropped = 0;
  for (const item of parts as unknown[]) {
    const part = readPart(item, library);
    if (part && !known.has(part.id)) {
      known.set(part.id, part);
    } else {
      dropped++;
    }
  }
  const good: Wire[] = [];
  const broken = new Set<number>();
  const ids = new Set(known.keys());
  for (const item of wires as unknown[]) {
    const wire = readWire(item, known, library);
    if (wire && !ids.has(wire.id)) {
      ids.add(wire.id);
      good.push(wire);
      if (!fits(wire, known, library)) {
        broken.add(wire.id);
      }
    }
  }
  const circuit: Circuit = { parts: [...known.values()], wires: good, next: Math.max(EMPTY.next, Math.floor(number(value['circuit']['next'], 1)), ...[...ids].map((id) => id + 1)) };
  const file: CircuitFile = { name: typeof value['name'] === 'string' && value['name'].trim() !== '' ? value['name'].trim().slice(0, 80) : 'Circuit', circuit };
  if (typeof value['exercise'] === 'string') {
    file.exercise = value['exercise'];
  }
  if (broken.size > 0 || dropped > 0) {
    const draft = new Draft(circuit, library);
    draft.reroute(broken);
    draft.settle();
    file.circuit = draft.done();
  }
  return { file, dropped };
}

function readPart(item: unknown, library: PartLibrary): Part | null {
  if (!isObject(item) || typeof item['type'] !== 'string' || !library.has(item['type']) || !Number.isInteger(item['id'])) {
    return null;
  }
  const place = (value: unknown): number => snap(Math.max(-FAR, Math.min(FAR, number(value, 0))));
  const part = newPart(item['id'] as number, item['type'], place(item['x']), place(item['y']), {
    turn: ((((Math.round(number(item['turn'], 0)) % 4) + 4) % 4) as Turn),
    mirror: item['mirror'] === true,
    name: typeof item['name'] === 'string' ? item['name'].slice(0, 80) : '',
  });
  if (item['value'] !== undefined) {
    const value = Math.round(number(item['value'], 0));
    const most = part.type === 'number' ? 13 : 1;
    part.value = isContact(part.type) ? Math.max(0, Math.min(CONTACTS - 1, value)) : part.type === 'toggle' || part.type === 'button' ? (value > 0 ? 1 : -1) : Math.max(-most, Math.min(most, value));
  }
  if (item['width'] !== undefined) {
    part.width = Math.max(1, Math.min(MAX_WIDTH, Math.round(number(item['width'], 3))));
  }
  if (item['hz'] !== undefined) {
    part.hz = Math.max(0.1, Math.min(1000, number(item['hz'], 1)));
  }
  return part;
}

function readWire(item: unknown, parts: ReadonlyMap<number, Part>, library: PartLibrary): Wire | null {
  if (!isObject(item) || !Number.isInteger(item['id'])) {
    return null;
  }
  const end = (value: unknown): End | null => {
    if (!isObject(value) || typeof value['pin'] !== 'string') {
      return null;
    }
    const part = parts.get(value['part'] as number);
    return part && library.pin(part, value['pin']) ? { part: part.id, pin: value['pin'] } : null;
  };
  const from = end(item['from']);
  const to = end(item['to']);
  if (!from || !to || (from.part === to.part && from.pin === to.pin)) {
    return null;
  }
  const points = Array.isArray(item['points']) && item['points'].every((v) => Number.isInteger(v)) ? (item['points'] as number[]) : [];
  return { id: item['id'] as number, from, to, points, ...(item['manual'] === true && { manual: true }) };
}

/** Reaches both of its pins, on the grid and without diagonals. */
function fits(wire: Wire, parts: ReadonlyMap<number, Part>, library: PartLibrary): boolean {
  const p = wire.points;
  const a = pinPoint(library, parts.get(wire.from.part)!, wire.from.pin)!;
  const b = pinPoint(library, parts.get(wire.to.part)!, wire.to.pin)!;
  if (p.length < 2 || p.length % 2 !== 0 || p.some((v) => v % 10 !== 0) || p[0] !== a.x || p[1] !== a.y || p.at(-2) !== b.x || p.at(-1) !== b.y) {
    return false;
  }
  for (let i = 2; i < p.length; i += 2) {
    if ((p[i] === p[i - 2]) === (p[i + 1] === p[i - 1])) {
      return false;
    }
  }
  return true;
}
