import type { CellDto } from '../../net/protocol';
import { JOINT, JOINT_PIN, type Part } from './circuit';

export type Side = 'E' | 'S' | 'W' | 'N';
export const SIDES: readonly Side[] = ['E', 'S', 'W', 'N'];

export interface Pin {
  name: string;
  /** Written beside the pin when there is room. */
  label: string;
  direction: 'in' | 'out' | 'both';
  /** Only - and + make sense here. */
  binary: boolean;
  /** Can let go of the wire. */
  tristate: boolean;
  side: Side;
  /** Seen from the top left corner of the box. */
  x: number;
  y: number;
}

export interface Shape {
  w: number;
  h: number;
  pins: readonly Pin[];
}

export type Instrument = 'switch' | 'toggle' | 'button' | 'level' | 'clock' | 'number' | 'lamp' | 'trits' | 'decimal' | 'probe' | 'text' | 'frompin' | 'topin';

export interface InstrumentInfo {
  title: string;
  summary: string;
  /** First letters of new names. */
  letters: 'inputs' | 'outputs' | null;
}

export const INSTRUMENTS: Record<Instrument, InstrumentInfo> = {
  switch: { title: 'Three-way switch', summary: 'Gives -, 0 or +. Click a position to set it.', letters: 'inputs' },
  toggle: { title: 'Two-way switch', summary: 'Gives - or +, for binary circuits and control inputs.', letters: 'inputs' },
  button: { title: 'Push button', summary: 'Gives + while it is held down, otherwise -.', letters: 'inputs' },
  number: { title: 'Number input', summary: 'Gives a number from -13 to 13 as three trits.', letters: 'inputs' },
  level: { title: 'Constant level', summary: 'Always gives the same trit. It is wired straight to a supply.', letters: null },
  clock: { title: 'Clock', summary: 'Goes through -, 0, +, 0 again and again. Flip-flops take their input when it rises to +.', letters: null },
  lamp: { title: 'Lamp', summary: 'Shows the trit on its wire.', letters: 'outputs' },
  trits: { title: 'Trit display', summary: 'Shows several trits side by side, the highest on the left.', letters: 'outputs' },
  decimal: { title: 'Number display', summary: 'Adds up its trits with their weights 1, 3, 9 and shows the decimal number.', letters: 'outputs' },
  probe: { title: 'Probe', summary: 'Draws what its wire did, one column per step.', letters: null },
  text: { title: 'Label', summary: 'A note on the board. It has no electrical effect.', letters: null },
  frompin: { title: 'Pin from the computer', summary: 'Gives the level that the TERN-1 has on a pin of its header J10. A program sets it with pin_write.', letters: null },
  topin: { title: 'Pin to the computer', summary: 'Puts the level of its wire on a pin of the header J10. A program reads it with pin_read.', letters: null },
};

export const isInstrument = (type: string): type is Instrument => Object.hasOwn(INSTRUMENTS, type);

/** Instruments the user sets, and those that show something. They are the inputs and outputs of a circuit. */
export const INPUTS: ReadonlySet<string> = new Set(['switch', 'toggle', 'button', 'number']);
export const OUTPUTS: ReadonlySet<string> = new Set(['lamp', 'trits', 'decimal']);

export const MAX_WIDTH = 9;

/** What a flip-flop of the server can do, read from its name. */
export interface FlopKind {
  enable: boolean;
  /** The trit it takes while reset is +, or null without a reset. */
  reset: -1 | 0 | 1 | null;
}

export function flopKind(type: string): FlopKind | null {
  const match = /^DFF(E?)(R[NZP])?$/.exec(type);
  return match && { enable: match[1] === 'E', reset: match[2] === undefined ? null : match[2] === 'RN' ? -1 : match[2] === 'RZ' ? 0 : 1 };
}

export const flopType = (kind: FlopKind): string => `DFF${kind.enable ? 'E' : ''}${kind.reset === null ? '' : kind.reset < 0 ? 'RN' : kind.reset === 0 ? 'RZ' : 'RP'}`;

const FLOPS = ['', 'E', 'RN', 'RZ', 'RP', 'ERN', 'ERZ', 'ERP'].map((more) => `DFF${more}`);

export const TERNARY_ONE = ['STI', 'NTI', 'PTI', 'BUF', 'ISZ', 'ISP'];
export const TERNARY_TWO = ['MIN', 'MAX', 'SUM', 'CONS', 'ANY', 'MUL', 'NMIN', 'NMAX', 'SAME', 'LEAD'];
export const SELECTORS = ['MUX3', 'MUX2', 'GATE0'];
export const BINARY = ['INV', 'AND2', 'OR2', 'XOR2', 'NAND2', 'NOR2', 'XNOR2', 'AND3', 'OR3'];

/** Every cell the bench can place. */
export const CELL_NAMES: readonly string[] = [...TERNARY_ONE, ...TERNARY_TWO, ...SELECTORS, ...BINARY, 'TBUF', ...FLOPS];

export interface Group {
  title: string;
  types: readonly string[];
}

export const GROUPS: readonly Group[] = [
  { title: 'Inputs', types: ['switch', 'number', 'toggle', 'button', 'level', 'clock'] },
  { title: 'Outputs', types: ['lamp', 'trits', 'decimal', 'probe', 'text'] },
  { title: 'Computer', types: ['frompin', 'topin'] },
  { title: 'Inverters and detectors', types: TERNARY_ONE },
  { title: 'Two inputs', types: TERNARY_TWO },
  { title: 'Selectors', types: SELECTORS },
  { title: 'Memory', types: ['DFF', 'DFFRZ', 'DFFE'] },
  { title: 'Bus', types: ['TBUF'] },
  { title: 'Binary gates', types: BINARY },
];

/** Short names for the palette and for under a symbol. */
const SHORT: Record<string, string> = {
  switch: 'Switch',
  toggle: 'Two-way',
  button: 'Button',
  number: 'Number',
  level: 'Constant',
  clock: 'Clock',
  lamp: 'Lamp',
  trits: 'Trits',
  decimal: 'Decimal',
  probe: 'Probe',
  text: 'Label',
  frompin: 'From pin',
  topin: 'To pin',
  ISZ: 'IS ZERO',
  ISP: 'IS PLUS',
  GATE0: 'ZERO GATE',
  DFF: 'Flip-flop',
  DFFE: 'with enable',
  DFFRZ: 'with reset',
  TBUF: 'Driver',
  INV: 'NOT',
  AND2: 'AND',
  OR2: 'OR',
  XOR2: 'XOR',
  NAND2: 'NAND',
  NOR2: 'NOR',
  XNOR2: 'XNOR',
  AND3: 'AND 3',
  OR3: 'OR 3',
};

export const shortName = (type: string): string => SHORT[type] ?? (type.startsWith('DFF') ? 'Flip-flop' : type);

/** Knows the box, the pins and the truth table of everything that can lie on the bench. */
export class PartLibrary {
  private readonly cells: ReadonlyMap<string, CellDto>;
  private readonly shapes = new Map<string, Shape>();

  constructor(cells: readonly CellDto[]) {
    this.cells = new Map(cells.map((cell) => [cell.name, cell]));
  }

  cell(type: string): CellDto | undefined {
    return this.cells.get(type);
  }

  has(type: string): boolean {
    return type === JOINT || isInstrument(type) || this.cells.has(type);
  }

  title(type: string): string {
    return isInstrument(type) ? INSTRUMENTS[type].title : (this.cells.get(type)?.title ?? type);
  }

  summary(type: string): string {
    return isInstrument(type) ? INSTRUMENTS[type].summary : (this.cells.get(type)?.summary ?? '');
  }

  /** Box and pins as the part lies on the bench. */
  shape(part: Pick<Part, 'type' | 'turn' | 'mirror' | 'width' | 'name'>): Shape {
    const size = part.type === 'text' ? Math.max(4, part.name.length) : (part.width ?? 3);
    const key = `${part.type}/${size}/${part.turn}/${part.mirror ? 1 : 0}`;
    let shape = this.shapes.get(key);
    if (!shape) {
      shape = turned(this.plain(part.type, size), part.turn, part.mirror);
      this.shapes.set(key, shape);
    }
    return shape;
  }

  /** The same before mirroring and turning. Pins keep their order. */
  upright(part: Pick<Part, 'type' | 'width' | 'name'>): Shape {
    return this.shape({ ...part, turn: 0, mirror: false });
  }

  pin(part: Part, name: string): Pin | undefined {
    return this.shape(part).pins.find((pin) => pin.name === name);
  }

  /** Gates can be turned; the others only look the other way, so that what is written on them stays upright. */
  turns(type: string): boolean {
    return this.cells.has(type) || type === 'lamp' || type === JOINT;
  }

  private plain(type: string, size: number): Shape {
    if (type === JOINT) {
      return { w: 0, h: 0, pins: [pin(JOINT_PIN, 'both', 'E', 0, 0)] };
    }
    if (isInstrument(type)) {
      return instrument(type, size);
    }
    const cell = this.cells.get(type);
    if (!cell) {
      return { w: 60, h: 40, pins: [] };
    }
    return cell.kind === 'flop' ? flop(cell) : gate(cell);
  }
}

const pin = (name: string, direction: Pin['direction'], side: Side, x: number, y: number, more: Partial<Pin> = {}): Pin => ({
  name,
  label: name,
  direction,
  binary: false,
  tristate: false,
  side,
  x,
  y,
  ...more,
});

function gate(cell: CellDto): Shape {
  const inputs = cell.ports.filter((port) => port.direction === 'in');
  const output = cell.ports.find((port) => port.direction !== 'in')!;
  const above = ['mux3', 'mux2', 'gate0'].includes(cell.symbol ?? '') || cell.kind === 'tristate' ? inputs[0] : undefined;
  const west = inputs.filter((port) => port !== above);
  const w = 60;
  const h = west.length === 1 ? 40 : west.length === 2 && !above ? 40 : (west.length + (above ? 1 : 0)) * 20;
  const first = west.length === 1 ? 20 : above ? 20 : 10;
  const pins = west.map((port, i) => pin(port.name, 'in', 'W', 0, first + i * 20, { binary: port.binary }));
  if (above) {
    pins.unshift(pin(above.name, 'in', 'N', 30, 0, { binary: above.binary }));
  }
  pins.push(pin(output.name, 'out', 'E', w, h / 2, { binary: output.binary, tristate: cell.kind === 'tristate' }));
  return { w, h, pins };
}

function flop(cell: CellDto): Shape {
  const place: Record<string, [Side, number, number]> = { D: ['W', 0, 20], EN: ['N', 60, 0], CLK: ['S', 20, 60], RST: ['S', 60, 60], Q: ['E', 80, 20] };
  return {
    w: 80,
    h: 60,
    pins: cell.ports.map((port) => pin(port.name, port.direction === 'in' ? 'in' : 'out', ...place[port.name]!, { binary: port.binary })),
  };
}

function instrument(type: Instrument, size: number): Shape {
  switch (type) {
    case 'switch':
      return { w: 80, h: 40, pins: [pin('Y', 'out', 'E', 80, 20)] };
    case 'toggle':
      return { w: 60, h: 40, pins: [pin('Y', 'out', 'E', 60, 20, { binary: true })] };
    case 'button':
      return { w: 50, h: 40, pins: [pin('Y', 'out', 'E', 50, 20, { binary: true })] };
    case 'level':
      return { w: 40, h: 20, pins: [pin('Y', 'out', 'E', 40, 10)] };
    case 'clock':
      return { w: 80, h: 40, pins: [pin('Y', 'out', 'E', 80, 20)] };
    case 'number':
      return { w: 80, h: 80, pins: weights(3, 'out', 'E', 80) };
    case 'lamp':
      return { w: 40, h: 40, pins: [pin('A', 'in', 'W', 0, 20)] };
    case 'trits':
    case 'decimal': {
      const w = type === 'trits' ? Math.max(60, 40 + size * 20) : Math.max(80, 50 + size * 10);
      return { w, h: (size + 1) * 20, pins: weights(size, 'in', 'W', 0) };
    }
    case 'probe':
      return { w: 180, h: 40, pins: [pin('A', 'in', 'W', 0, 20)] };
    case 'frompin':
      return { w: 80, h: 40, pins: [pin('Y', 'out', 'E', 80, 20)] };
    case 'topin':
      return { w: 80, h: 40, pins: [pin('A', 'in', 'W', 0, 20)] };
    case 'text':
      return { w: Math.ceil((size * 7 + 10) / 10) * 10, h: 20, pins: [] };
  }
}

/** Pins for the trits of a number, the lowest on top as everywhere in the machine. */
const weights = (count: number, direction: 'in' | 'out', side: Side, x: number): Pin[] =>
  Array.from({ length: count }, (_, i) => pin(`T${i}`, direction, side, x, (i + 1) * 20, { label: String(3 ** i) }));

function turned(shape: Shape, turn: number, mirror: boolean): Shape {
  let { w, h } = shape;
  let pins = shape.pins;
  if (mirror) {
    pins = pins.map((p) => ({ ...p, x: w - p.x, side: p.side === 'E' ? 'W' : p.side === 'W' ? 'E' : p.side }));
  }
  for (let i = 0; i < turn; i++) {
    const height = h;
    pins = pins.map((p) => ({ ...p, x: height - p.y, y: p.x, side: SIDES[(SIDES.indexOf(p.side) + 1) % 4]! }));
    [w, h] = [h, w];
  }
  return { w, h, pins };
}
