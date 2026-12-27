import type { CellDto, ImageDto } from '../../net/protocol';
import { decimalRoom } from '../../design/number';
import { LEVEL_FLOATING } from '../../net/protocol';
import { range } from '../layout/netlist';
import type { Part } from '../scene/part';
import { flatten, NetTrace } from '../scene/trace';
import { ends, levelText, mainNet, textValue, type End } from '../ui/nets';
import { aboutWire, givesOrders, orderOf } from './about';
import { valueFacts, type ValueFacts } from './value';
import { nameOfTrits, partWords, pinText, wordsOf } from './words';

/** What a card shows. Any view can fill one; see FactsCard. */
export interface CardFacts {
  /** In plain words. */
  name: string;
  /** The name in the design, where it differs. */
  own?: string | null;
  /** What it is for, in one sentence. */
  about?: string | null;
  /** First what is under the pointer, then the whole bus it belongs to. Null facts while no level has come; `trits` tells how much room they will take. */
  values?: { label: string | null; facts: ValueFacts | null; trits?: number }[];
  /** What the present level of a control line orders. Empty when this level orders nothing; the line then stays, empty. */
  order?: string | null;
  /** The value before the last clock step, when it was another one. */
  before?: string | null;
  /** Rows such as "Driven by" and "Read by", or the pins of a part. */
  rows?: FactRow[];
}

export interface FactRow {
  label: string;
  text: string;
  /** The same in pieces, where values in it change while somebody reads. */
  items?: LiveItem[];
}

export interface LiveItem {
  /** Empty when the row has only one value. */
  name: string;
  value: string;
  /** Letters that the longest value takes. */
  room: number;
}

const FEW = 3;
const PINS = 5;
/** Levels of one step arrive within this time, as in the renderer. */
const SAME_STEP = 60;

/** At most three names, then how many more. */
export function listed(names: readonly string[], few = FEW): string {
  const rest = names.length - few;
  return rest > 0 ? `${names.slice(0, few).join(', ')} and ${rest} more` : names.length < 2 ? (names[0] ?? '') : `${names.slice(0, -1).join(', ')} and ${names.at(-1)!}`;
}

/** A value in few letters: "5", "+ (+5 V)", "floating". */
export function brief(signs: string): string {
  const value = textValue(signs);
  if (value === null) {
    return signs.includes('!') ? 'conflict' : 'floating';
  }
  return signs.length === 1 ? signs : value.toLocaleString('en-US');
}

/** What is known about a wire. `wire` is its number in the drawing of `at`, or -1 for the net as a whole. */
export function wireFacts(at: Part, wire: number, trace: NetTrace, stoodAt: number | null, images: readonly ImageDto[] = []): CardFacts {
  const { cell, roots, inside } = at.kit;
  const drawn = wire >= 0 ? inside!.wires[wire]! : null;
  if (drawn?.bundle) {
    return bundleFacts(at, drawn.bundle, drawn.trits);
  }
  const trits = drawn ? drawn.trits.flatMap(([first, count]) => range(first, count)) : tritsOf(cell, roots, trace.inside(at) ?? trace.trits);
  const name = nameOfTrits(cell, roots, trits);
  const { net } = name;
  const all = range(net.offset, net.width);
  const part = trits.length < net.width;
  const look = (list: readonly number[], whole: boolean): ValueFacts | null =>
    at.levels ? valueFacts(levelText(at.levels, list), { own: net.name, role: net.role, whole }, images) : null;
  const values = [{ label: part ? spanText(name.low, name.count) : null, facts: look(trits, !part), trits: trits.length }];
  if (part) {
    values.push({ label: `Whole bus, ${net.width} trits`, facts: look(all, true), trits: all.length });
  }
  const above = trace.owner === at ? null : ownerName(trace);
  return {
    name: name.text,
    own: name.own !== '' && name.own.toLowerCase() !== name.text.toLowerCase() ? name.own : null,
    about: aboutWire(name, cell) ?? (above ? aboutWire(above, trace.owner.kit.cell) : null),
    values,
    order: (at.levels ? orderOf(name, levelText(at.levels, all)) : null) ?? (givesOrders(name) ? '' : null),
    before: beforeText(at, trits, stoodAt),
    rows: endRows(trace),
  };
}

const spanText = (low: number, count: number): string => (count === 1 ? `Trit ${low}` : `Trits ${low} to ${low + count - 1}`);

function tritsOf(cell: CellDto, roots: ArrayLike<number>, wire: ReadonlySet<number>): number[] {
  const net = mainNet(cell, roots, wire);
  return range(net.offset, net.width).filter((t) => wire.has(roots[t]!));
}

function ownerName(trace: NetTrace) {
  const { cell, roots } = trace.owner.kit;
  return nameOfTrits(cell, roots, tritsOf(cell, roots, trace.trits));
}

/** The value of some trits before the last step, or null when it was the same or the machine is running. */
export function beforeText(at: Part, trits: readonly number[], stoodAt: number | null): string | null {
  if (!at.levels || stoodAt === null) {
    return null;
  }
  const old = trits.map((t) => (at.changed[t]! >= stoodAt - SAME_STEP ? at.before[t]! : at.levels![t]!));
  return old.every((level, i) => level === at.levels![trits[i]!]) ? null : brief(levelText(old, old.map((_, i) => i)));
}

function bundleFacts(at: Part, text: string, runs: readonly (readonly [number, number])[]): CardFacts {
  const { cell, roots } = at.kit;
  const rows = runs.map(([first, count]) => {
    const trits = range(first, count);
    return { label: nameOfTrits(cell, roots, trits).text, text: at.levels ? brief(levelText(at.levels, trits)) : '' };
  });
  const more = rows.length - 8;
  return {
    name: text,
    about: `${rows.length} wires that run side by side.`,
    rows: more > 1 ? [...rows.slice(0, 8), { label: `and ${more} more`, text: '' }] : rows,
  };
}

/** Name of a part among its neighbours: "U3 Memory controller" on the board, words elsewhere. */
export function endName(owner: Part, end: Pick<End, 'index' | 'name' | 'title'>): string {
  if (!owner.kit.inside?.board) {
    return partWords(end.name);
  }
  const title = (end.title || owner.kit.children[end.index]!.cell.title).replace(/,.*$/, '');
  return `${end.name.toUpperCase()} ${title.charAt(0).toLowerCase() === title.charAt(0) ? title : title.replace(/^[A-Z](?=[a-z])/, (letter) => letter.toLowerCase())}`;
}

/** Who drives a wire and who reads it. */
export function endRows(trace: NetTrace): { label: string; text: string }[] {
  const { owner, trits } = trace;
  const { cell, children, roots } = owner.kit;
  const { drivers, readers, ports } = ends(cell, children.map((kit) => kit.cell), roots, trits);
  const names = (list: End[]): string[] => {
    // Resistors and capacitors touch many wires; the chips say more.
    const active = list.filter((end) => children[end.index]!.cell.kind !== 'passive');
    return [...new Set((active.length > 0 ? active : list).map((end) => endName(owner, end)))];
  };
  const [from, to] = [names(drivers), names(readers)];
  const outside = ports.length > 0;
  return [
    { label: from.length > 1 ? 'Driven by one of' : 'Driven by', text: from.length > 0 ? listed(from) : outside ? 'a pin from outside' : 'nobody' },
    { label: 'Read by', text: to.length > 0 ? listed(to) : outside ? 'a pin to the outside' : 'nobody' },
  ];
}

/** What is known about a part: its text and the values at its pins. */
export function partFacts(part: Part): CardFacts {
  const { cell } = part.kit;
  const rows: FactRow[] = [];
  const { parent, instance } = part;
  if (parent?.levels && instance && cell.kind !== 'passive') {
    for (const direction of ['in', 'out', 'inout'] as const) {
      const ports = cell.ports.filter((port) => port.direction === direction && instance.connections[port.name]);
      if (ports.length === 0) {
        continue;
      }
      const items = ports.map((port): LiveItem => ({
        name: ports.length === 1 && port.name.length < 2 ? '' : port.width === 1 && port.name.length < 3 ? port.name : wordsOf(port.name, port.role, port.direction) || pinText(port.name),
        value: brief(levelText(parent.levels!, flatten(parent, instance.connections[port.name]!))),
        room: Math.max('floating'.length, port.width === 1 ? 0 : decimalRoom(port.width)),
      }));
      const texts = items.map(({ name, value }) => `${name}${name && ' '}${value}`);
      const rest = texts.length - PINS;
      const label = direction === 'in' ? 'Inputs' : direction === 'out' ? 'Outputs' : 'Both ways';
      rows.push({ label: ports.length === 1 ? label.replace(/s$/, '') : label, text: rest > 1 ? `${texts.slice(0, PINS).join(', ')} and ${rest} more` : texts.join(', '), items: rest > 1 ? [...items.slice(0, PINS), { name: `and ${rest} more`, value: '', room: 0 }] : items });
    }
  }
  const title = instance?.title || cell.title;
  const label = part.parent?.kit.inside?.board ? part.label : partWords(part.name) || part.label;
  return { name: label, own: title.toLowerCase() === label.toLowerCase() ? null : title, about: firstSentence(cell.summary), rows };
}

/** The trits of the module around a part that one of its pins is wired to. For the outermost module, its own. */
export function pinTrits(part: Part, port: string): number[] {
  if (part.parent && part.instance) {
    const slices = part.instance.connections[port];
    return slices ? flatten(part.parent, slices) : [];
  }
  const { cell } = part.kit;
  const net = cell.portNets?.[port];
  return net === undefined ? [] : flatten(part, [[net, 0, cell.nets![net]!.width]]);
}

const WAYS = { in: 'input', out: 'output', inout: 'both ways' } as const;

/** What is known about a pin of a part. Null when nobody has written down what it is for. */
export function pinFacts(part: Part, name: string, stoodAt: number | null, images: readonly ImageDto[] = []): CardFacts | null {
  const port = part.kit.cell.ports.find((p) => p.name === name);
  if (!port?.doc) {
    return null;
  }
  const words = { name: pinText(port.name), own: `Pin of ${part.label}, ${WAYS[port.direction]}`, about: port.doc };
  const around = part.parent ?? part;
  const trits = pinTrits(part, name);
  if (trits.length === 0) {
    return { ...words, rows: [{ label: 'Driven by', text: 'nobody, it is not connected' }] };
  }
  const facts = around.levels ? valueFacts(levelText(around.levels, trits), { own: port.name, role: port.role, whole: true }, images) : null;
  return {
    ...words,
    values: [{ label: null, facts, trits: trits.length }],
    before: beforeText(around, trits, stoodAt),
    rows: around.kit.roots.length === 0 ? [] : endRows(NetTrace.from(around, trits)),
  };
}

function firstSentence(text: string): string | null {
  const plain = text.replace(/[*`]/g, '').trim();
  return plain === '' ? null : (/^.*?[.!?](?=\s|$)/s.exec(plain)?.[0] ?? plain);
}

/** What is known about a wire between transistors. */
export function nodeFacts(part: Part, node: number): CardFacts {
  const found = part.kit.schematic!.drawing.nodes[node]!;
  const level = part.fets?.[node] ?? found.level ?? LEVEL_FLOATING;
  const { devices } = part.kit.schematic!.drawing;
  const controls = devices.filter((d) => d.gate === node).map((d) => d.name);
  const channels = devices.filter((d) => d.drain === node || d.source === node).map((d) => d.name);
  const known = part.fets !== null || found.level !== null;
  const words = nodeWords(found.name);
  return {
    name: words,
    own: words.toLowerCase() === found.name.toLowerCase() ? null : found.name,
    about: found.meaning === '' ? null : `${found.meaning.charAt(0).toUpperCase()}${found.meaning.slice(1)}${/[.!?]$/.test(found.meaning) ? '' : '.'}`,
    values: [{ label: null, facts: known ? valueFacts(levelText([level], [0]), { own: found.name, role: 'data', whole: true }) : null }],
    rows: [
      ...(channels.length > 0 ? [{ label: 'Connects', text: listed(channels) }] : []),
      ...(controls.length > 0 ? [{ label: 'Switches', text: listed(controls) }] : []),
    ],
  };
}

/** The name of a node between transistors: "NOR" for "OR3.NOR", "joint 1" for "NAND.j1". */
export function nodeWords(name: string): string {
  const last = name.replace(/^.*\./, '').replaceAll('_', ' ');
  return last.replace(/^j(\d+)$/, 'joint $1');
}
