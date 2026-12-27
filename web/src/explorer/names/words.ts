import type { CellDto, NetRole } from '../../net/protocol';

type Net = NonNullable<CellDto['nets']>[number];
type Way = CellDto['ports'][number]['direction'];

/** What a wire is called, and which trits of which net it carries. */
export interface WireName {
  /** Words, with the trits when it is only a part of the net: "next PC", "next PC 3", "next PC 0–8". */
  text: string;
  /** The words without the trits. */
  whole: string;
  /** A shorter form for narrow places. */
  short: string;
  /** The name in the design: "NEXT_PC", "NEXT_PC[0..8]". */
  own: string;
  net: Net;
  /** Lowest trit, counted within the net, and how many. */
  low: number;
  count: number;
}

/** Whole names and single words of names. Longer ones are taken apart at the underscores. */
const WORDS: Readonly<Record<string, string>> = {
  A: 'input A',
  B: 'input B',
  Y: 'output',
  Q: 'stored value',
  D: 'new value',
  X: 'input',
  N: 'N',
  CLK: 'clock',
  RST: 'reset',
  EN: 'enable',
  CC: 'condition',
  C: 'carry flag',
  I: 'interrupt flag',
  CIN: 'carry in',
  COUT: 'carry out',
  PC: 'PC',
  EPC: 'trap return address',
  EFL: 'saved flags',
  IVEC: 'trap vector base',
  VEC: 'vector',
  CFG: 'configuration',
  CYC: 'cycle counter',
  SCR0: 'scratch register 0',
  SCR1: 'scratch register 1',
  INSTR: 'instruction',
  IMM: 'immediate',
  OP: 'operation',
  FN: 'function',
  IRQ: 'interrupt request',
  HLDA: 'hold accepted',
  RW: 'read or write',
  RA: 'read register',
  WA: 'written register',
  WD: 'write data',
  WE: 'write enable',
  RS: 'source register',
  SP: 'SP',
  FP: 'FP',
  E: 'E',
  XI: 'crystal in',
  XO: 'crystal out',
  TX: 'sent signal',
  RX: 'received signal',
  TX_ON: 'frame on the outgoing wire',
  RX_ON: 'frame on the incoming wire',
  STATION: 'station number',
  NETWORK_IN: 'signal from the network',
  NETWORK_CARRIER: 'frame on the incoming wire',
  NETWORK_STATION: 'station number',
  SEL: 'select',
  AUX: 'extra',
  MUL: 'multiply',
  DIV: 'divide',
  MULDIV: 'multiplier',
  ALU: 'ALU',
  ALU_OP: 'ALU operation',
  RAM: 'RAM',
  ROM: 'ROM',
  ICACHE: 'instruction cache',
  DCACHE: 'data cache',
  HI: 'high',
  LO: 'low',
  CFLUSH: 'clear caches',
  ZERODIV: 'division by zero',
  LANE: 'lane',
  NEXT_NEXT: 'new next address',
  RET: 'return',
  BR3: 'three-way branch',
  DJNZ: 'count down and jump',
  INT: 'software trap',
  RETI: 'return from trap',
  SEI: 'interrupt switch',
  MTS: 'write special register',
  USES1: 'operand A needed',
  USES2: 'second register needed',
  PORT1: 'register for port 1',
  PORT2: 'register for port 2',
  WRITES_RD: 'writes a register',
  WRITES_BASE: 'writes the base back',
  OPERAND_B: 'kind of operand B',
  ADDRESS_A: 'address from operand A',
  SOURCE1: 'source register 1',
  SOURCE2: 'source register 2',
  ROT: 'rotate',
  USE_A: 'use operand A',
  USE_B: 'use operand B',
  NTI: 'negative inverter',
  PTI: 'positive inverter',
  NTI_SGN_PTI: 'inverters and sign',
  AND_CNS_OR: 'and, consensus, or',
  MSK_XOR_ABS: 'mask, xor, absolute',
  PLUS_5_VOLTS: '+5 V',
  ZERO_VOLTS: '0 V',
  MINUS_5_VOLTS: '-5 V',
  PLUS_9_VOLTS: '+9 V',
  MINUS_9_VOLTS: '-9 V',
  DO_WRITE_RD: 'do write a register',
  DO_WRITE_BASE: 'do write the base back',
  EXECUTE_RD: 'register written by Execute',
  SP_FP_Y: 'SP, FP or Y',
  X_A_B: 'X, A or B',
  C_D_E: 'C, D or E',
  STORE: 'data to store',
  BANK_D: 'data to store',
  OR_EPC: 'branch target or return address',
  IRQ_KEYBOARD: 'keyboard interrupt request',
  IRQ_MOUSE: 'mouse interrupt request',
  MEMORY_RD: 'register written by Memory',
  WRITEBACK_RD: 'register written by Writeback',
  FORWARD_A: 'forward to operand A',
  FORWARD_B: 'forward to operand B',
  STEPPED_A: 'stepped address to operand A',
  STEPPED_B: 'stepped address to operand B',
};

/** One letter on the pin of a part means what the pin does there, whatever kind of wire it is. */
const BY_PIN: Readonly<Partial<Record<Way, Readonly<Record<string, string>>>>> = {
  in: { S: 'select' },
  inout: { D: 'data bus' },
};

/** Letters that mean something else on wires of another kind. */
const BY_ROLE: Readonly<Partial<Record<NetRole, Readonly<Record<string, string>>>>> = {
  data: { S: 'sum', RD: 'read data', C: 'C', X: 'X', I: 'I', P: 'input for +', Z: 'input for 0', N: 'input for -' },
  flag: { S: 'sign flag' },
  control: { S: 'select', C: 'control C', N: 'places to shift' },
  address: { A: 'address', REG: 'register number', RD: 'destination register', D: 'new value', NEXT: 'next address', B: 'input B' },
};

/** Parts of the machine whose names are run together. */
const PARTS: Readonly<Record<string, string>> = {
  fa: 'full adder',
  t: 'trit',
  icache: 'instruction cache',
  dcache: 'data cache',
  muldiv: 'multiplier',
  alu: 'ALU',
  sram: 'cache memory',
};

const STAGES: Readonly<Record<string, string>> = { D: 'Decode', X: 'Execute', M: 'Memory', W: 'Writeback' };

/** Abbreviations that stay in capitals on a pin. */
const CAPITALS = /^(PC|EPC|EFL|IVEC|CFG|CYC|SCR|IRQ|HLDA|RW|ALU|RAM|ROM|SP|FP|OP|FN|IMM|CLK|RST|EN|CC|RD|RA|WA|WD|WE|TX|RX|XI|XO|CIN|COUT|RET|RETI|SEI|MTS|INT|BR|DJNZ|[A-Z])\d*$/;

/** The name on a pin: the one of the design, as long as that, but easier to read. */
export const pinText = (name: string): string => name.split('_').map((piece) => (piece === 'SEL' ? 'select' : CAPITALS.test(piece) ? piece : piece.toLowerCase().replace(/(?<=[a-z]{3})(?=\d$)/, ' '))).join(' ');

/** The name of a part as words: "decode to execute", "full adder 3", "U3". */
export function partWords(name: string): string {
  const stages = /^(fetch|decode|execute|memory)(Decode|Execute|Memory|Writeback)$/.exec(name);
  if (stages) {
    return `${stages[1]!} to ${stages[2]!.toLowerCase()}`;
  }
  if (/^(u|j|d|x|r|c|s|sw|q|v)\d+$/.test(name)) {
    return name.toUpperCase();
  }
  const numbered = /^([a-z]+?)(\d+)$/i.exec(name);
  if (numbered) {
    return `${PARTS[numbered[1]!] ?? numbered[1]!} ${numbered[2]!}`;
  }
  return PARTS[name] ?? name.replaceAll('_', ' ').replace(/(?<=[a-z])(?=[A-Z])/g, ' ');
}

/** The name of a net or a pin in words. For a pin, `way` tells whether it leads in, out or both ways. */
export function wordsOf(name: string, role: NetRole = 'data', way?: Way): string {
  const pin = way && role === 'data' ? BY_PIN[way]?.[name] : undefined;
  if (pin !== undefined) {
    return pin;
  }
  const dot = name.indexOf('.');
  if (dot > 0) {
    return `${wordsOf(name.slice(dot + 1), role)} of ${partWords(name.slice(0, dot))}`;
  }
  const choice = /^by_([A-Za-z_]+?)(\d?)_(\d+)$/.exec(name);
  if (choice) {
    return `choice ${choice[3]!} by ${wordsOf(choice[1]!, 'control')}${choice[2] === '' ? '' : ` ${choice[2]!}`}`;
  }
  const stage = /^([DXMW]|x(?=_(?:writes|loads)))_(.+)$/.exec(name);
  if (stage) {
    return `${wordsOf(stage[2]!, role)} in ${STAGES[stage[1]!.toUpperCase()]!}`;
  }
  // c_next is the next carry flag, epc_load loads the trap return address.
  const later = /^(?!is_)([a-z]+)_(next|load)$/.exec(name);
  if (later) {
    return `${later[2]!} ${wordsOf(later[1]!, role)}`;
  }
  const upper = name.toUpperCase();
  // The number belongs to the word before it.
  const [, stem = upper, digits = ''] = /^(.*?[A-Z])(\d+)$/.exec(upper) ?? [];
  const single = name.length === 1 && name !== upper;
  if (name === 'rd') {
    return 'destination register';
  }
  if (upper === 'MEMORY' && role === 'control') {
    return 'memory or port';
  }
  const known = single && role !== 'flag' ? undefined : (BY_ROLE[role]?.[upper] ?? WORDS[upper]);
  if (known !== undefined) {
    return known;
  }
  if (digits !== '') {
    const word = BY_ROLE[role]?.[stem] ?? WORDS[stem];
    if (word !== undefined) {
      return `${word} ${digits}`;
    }
  }
  if (upper === 'RD') {
    return 'destination register';
  }
  const pieces = name.split('_').filter((piece) => piece !== '');
  if (pieces.length > 1) {
    // The start of a name may itself be known: NEXT_WRITES_RD is "next" and "writes a register".
    const rest = pieces.slice(1).join('_');
    const first = pieces[0]!;
    if (/^next$/i.test(first)) {
      return `next ${wordsOf(rest, role)}`;
    }
    if (WORDS[rest.toUpperCase()] !== undefined || (role === 'flag' && BY_ROLE.flag![rest] !== undefined)) {
      return `${lower(first, role)} ${wordsOf(rest, role)}`;
    }
    return pieces.map((piece) => (piece.length === 1 ? piece.toUpperCase() : lower(piece, role))).join(' ');
  }
  return digits !== '' ? `${lower(name.slice(0, -digits.length), role)} ${digits}` : lower(name, role);
}

/** Inside a longer name single letters stay letters. */
const lower = (piece: string, role: NetRole): string => {
  const part = /^part(\d+)$/i.exec(piece);
  if (part) {
    return `part ${part[1]!}`;
  }
  return (piece.length > 1 ? (BY_ROLE[role]?.[piece.toUpperCase()] ?? WORDS[piece.toUpperCase()]) : undefined) ?? (piece === piece.toUpperCase() && piece.length > 1 ? piece.toLowerCase() : piece);
};

/** Names that a program made up for lack of a better one. */
const MADE = /^(t|n|net|const)?\d+$/;

const indexes = new WeakMap<CellDto, Map<number, { net: Net; at: number }[]>>();

/** For each piece of metal, all nets that contain it. */
function indexOf(cell: CellDto, roots: ArrayLike<number>): Map<number, { net: Net; at: number }[]> {
  let index = indexes.get(cell);
  if (!index) {
    index = new Map();
    for (const net of cell.nets ?? []) {
      for (let at = 0; at < net.width; at++) {
        const root = roots[net.offset + at]!;
        const list = index.get(root) ?? [];
        list.push({ net, at });
        index.set(root, list);
      }
    }
    indexes.set(cell, index);
  }
  return index;
}

/** Best net that holds the trits from `from` on in one stretch, and how far it goes. */
function stretch(cell: CellDto, roots: ArrayLike<number>, trits: readonly number[], from: number): { net: Net; low: number; count: number } {
  const ports = new Set(Object.values(cell.portNets ?? {}));
  let best = { net: cell.nets![0]!, low: 0, count: 0 };
  let bestWorth = -1;
  for (const { net, at } of indexOf(cell, roots).get(roots[trits[from]!]!) ?? []) {
    let count = 1;
    while (from + count < trits.length && at + count < net.width && roots[net.offset + at + count] === roots[trits[from + count]!]) {
      count++;
    }
    const kind = MADE.test(net.name) ? 0 : ports.has(net.id) ? 3 : net.name.includes('.') ? 1 : 2.5;
    // Long stretches first, then names that people chose, then nets that are no longer than the wire.
    const worth = count * 100 + kind * 10 + (count === net.width && kind > 0 ? 8 : 0);
    if (worth > bestWorth) {
      bestWorth = worth;
      best = { net, low: at, count };
    }
  }
  return best;
}

/** The name of a wire from the trits it carries, lowest first. */
export function nameOfTrits(cell: CellDto, roots: ArrayLike<number>, trits: readonly number[]): WireName {
  const pieces: { net: Net; low: number; count: number }[] = [];
  for (let at = 0; at < trits.length; ) {
    const piece = stretch(cell, roots, trits, at);
    pieces.push(piece);
    at += Math.max(1, piece.count);
  }
  const names = pieces.map((piece) => nameOfPiece(cell, piece));
  const first = names[0]!;
  if (names.length === 1) {
    return first;
  }
  const join = (each: (name: WireName) => string): string => {
    const all = [...new Set(names.map(each))];
    return all.length <= 2 ? all.join(' + ') : `${all[0]!} + ${all.length - 1} more`;
  };
  return { ...first, text: join((n) => n.text), whole: join((n) => n.text), short: join((n) => n.short), own: join((n) => n.own) };
}

/** How the pin leads that a net belongs to, if there is one. */
const wayOf = (cell: CellDto, net: Net): Way | undefined => cell.ports.find((port) => cell.portNets?.[port.name] === net.id)?.direction;
/** The register of the flags holds S, C and I, which are letters of general registers elsewhere. */
const roleIn = (cell: CellDto, net: Net): NetRole => (cell.name === 'FlagRegister' && /^[sci](_|$)/.test(net.name) ? 'flag' : net.role);

function nameOfPiece(cell: CellDto, { net, low, count }: { net: Net; low: number; count: number }): WireName {
  const whole = MADE.test(net.name) || net.name === '' ? byDriver(cell, net) : cell.name === 'RegisterFile' && /^[a-z]$/.test(net.name) ? `register ${net.name.toUpperCase()}` : wordsOf(net.name, roleIn(cell, net), wayOf(cell, net));
  const slice = count === net.width ? '' : count === 1 ? String(low) : `${low}–${low + count - 1}`;
  // The trits belong to the bus, not to the part it comes from: "row 0–7 of U3".
  const add = (name: string): string => {
    if (slice === '') {
      return name;
    }
    const [, bus = name, from = ''] = /^(.*?)( of .*)$/.exec(name) ?? [];
    return `${bus}${/\d$/.test(bus) ? ':' : ''} ${slice}${from}`;
  };
  const own = slice === '' ? net.name : `${net.name}[${count === 1 ? low : `${low}..${low + count - 1}`}]`;
  return { text: add(whole), whole, short: add(shorter(net.name, whole)), own, net, low, count };
}

/** The abbreviation, but without underscores and capitals where it has several words. */
function shorter(name: string, words: string): string {
  const plain = pinText(name.replace(/^.*\./, ''));
  return MADE.test(name) || name === '' || plain.length >= words.length ? words : plain;
}

/** For nets that only have a number. */
function byDriver(cell: CellDto, net: Net): string {
  for (const instance of cell.instances ?? []) {
    if (instance.connections['Y']?.some(([id]) => id === net.id) || instance.connections['Q']?.some(([id]) => id === net.id)) {
      if (instance.kind === 'const') {
        // The cell is called CONST_width_p5 or CONST_width_m5.
        const [, sign, size] = /_([pm])(\d+)$/.exec(instance.cell) ?? [];
        return size === undefined ? 'constant' : `constant ${sign === 'm' ? '-' : ''}${size}`;
      }
      const number = /\d+$/.exec(instance.name)?.[0];
      return `output of ${instance.title.toLowerCase()}${number ? ` ${number}` : ` ${partWords(instance.name)}`}`;
    }
  }
  return net.name === '' ? 'wire without a name' : `wire ${net.name}`;
}
