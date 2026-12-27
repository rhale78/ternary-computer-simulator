import { partWords } from '../explorer/names/words';
import type { CellDto, CellKind, InstanceDto } from '../net/protocol';
import { placeWords } from './railTarget';

/** One gate, flip-flop or tri-state driver on the two deepest bands of the rail. */
export interface Probe {
  path: string;
  /** The name as the circuit view writes it: "by OP0 14". */
  label: string;
  /** Where it is: "Decode, control, source 1". */
  place: string;
  cell: string;
  title: string;
  kind: CellKind;
}

/** A part and what the rail can say about it. */
export interface Target {
  path: string;
  label: string;
  title: string;
  kind: CellKind;
  /** The innermost module: the part itself, or the one around a gate. Null for a part that lies on the board. */
  holder: { path: string; label: string; title: string } | null;
  probe: Probe | null;
  /** Why there is no gate to show. */
  why: string | null;
}

type LoadCell = (name: string) => Promise<CellDto>;

/** Parts that tell the most about what a unit does come first. */
const PREFERRED = [/^sum/i, /fa0$|^bit0$/i, /adder|alu/i, /datapath|core|execute/i];
/** What has transistors to look at. */
const SWITCHING: readonly CellKind[] = ['gate', 'flop', 'tristate'];
/** A search that has seen so many parts finds nothing worth waiting for. */
const PATIENCE = 200;

/** Buffers pass on what they get, so there is nothing to see in them. */
const isBuffer = (part: InstanceDto): boolean => part.cell.startsWith('BUF');

/** The name as the explorer writes it: U1 as on the board, words without underscores further in. */
const labelOf = (path: string, name: string): string => (path.includes('/') ? name.replaceAll('_', ' ') : name.toUpperCase());

const probeOf = (path: string, part: InstanceDto): Probe => ({ path, label: labelOf(path, part.name), place: placeWords(path), cell: part.cell, title: part.title, kind: part.kind });

/** The most telling part first. */
function ordered(instances: readonly InstanceDto[]): InstanceDto[] {
  const rank = (part: InstanceDto): number => {
    const found = PREFERRED.findIndex((pattern) => pattern.test(part.cell) || pattern.test(part.name));
    return found < 0 ? PREFERRED.length : found;
  };
  return [...instances].sort((a, b) => rank(a) - rank(b));
}

/** Gates of the module itself, then those further in, then flip-flops and drivers, and buffers only when there is nothing else. */
function candidates(cell: CellDto): InstanceDto[] {
  const instances = cell.instances ?? [];
  const some = instances.filter((part) => !isBuffer(part));
  const of = (list: readonly InstanceDto[], ...kinds: CellKind[]): InstanceDto[] => ordered(list.filter((part) => kinds.includes(part.kind)));
  return [...of(some, 'gate'), ...of(some, 'module'), ...of(some, 'flop', 'tristate'), ...of(instances.filter(isBuffer), 'gate', 'module')];
}

async function search(cell: CellDto, path: string, load: LoadCell, seen: { count: number }): Promise<Probe | null> {
  for (const part of candidates(cell)) {
    const at = path === '' ? part.name : `${path}/${part.name}`;
    if (part.kind !== 'module') {
      return probeOf(at, part);
    }
    if (++seen.count > PATIENCE) {
      return null;
    }
    const found = await search(await load(part.cell), at, load, seen);
    if (found) {
      return found;
    }
  }
  return null;
}

const WHY: Partial<Record<CellKind, string>> = {
  macro: 'Simulated as a whole block, without gates',
  passive: 'A part of the board, without gates',
  const: 'A fixed level, without gates',
};

/** Walks from the board to a part. Null when there is no such part. */
export async function locate(top: string, path: string, load: LoadCell): Promise<Target | null> {
  let cell = await load(top);
  let part: InstanceDto | null = null;
  let at = '';
  let holder: Target['holder'] = null;
  for (const name of path === '' ? [] : path.split('/')) {
    if (part?.kind === 'macro') {
      // The blocks inside such a part exist in the drawing only.
      const label = partWords(path.slice(path.lastIndexOf('/') + 1));
      return { path, label, title: part.title, kind: 'macro', holder, probe: null, why: 'A block of a diagram, without gates' };
    }
    part = cell.instances?.find((candidate) => candidate.name === name) ?? null;
    if (!part) {
      return null;
    }
    at = at === '' ? name : `${at}/${name}`;
    if (part.kind === 'module') {
      holder = { path: at, label: at.includes('/') ? partWords(name) : name.toUpperCase(), title: part.title };
      cell = await load(part.cell);
    }
  }
  if (!part) {
    const probe = await search(cell, '', load, { count: 0 });
    return { path, label: 'Board', title: cell.title, kind: 'module', holder: null, probe, why: probe ? null : NOTHING };
  }
  const probe = SWITCHING.includes(part.kind) || part.cell === 'MEMCELL' ? probeOf(at, part) : part.kind === 'module' ? await search(cell, at, load, { count: 0 }) : null;
  return { path, label: labelOf(at, part.name), title: part.title, kind: part.kind, holder, probe, why: probe ? null : (WHY[part.kind] ?? NOTHING) };
}

const NOTHING = 'Nothing in it is made of gates';
