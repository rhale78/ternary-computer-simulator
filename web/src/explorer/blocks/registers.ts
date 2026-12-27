import { LEVEL_PLUS } from '../../net/protocol';
import { rowsHigh } from './ports';
import { wordText } from './text';
import type { Diagram, Pins } from './types';

/** In the order of the register field, -4 to 4. */
const NAMES = ['sp', 'fp', 'y', 'x', 'a', 'b', 'c', 'd', 'e'];

export interface ReadFacts {
  /** Line of the register that is asked for, or null while the address has no valid level. */
  row: number | null;
  stored: number | null;
  /** Where the answer comes from: 0 the register, 1 or 2 a write port that writes the same register in this cycle. */
  from: 0 | 1 | 2;
}

export interface RegisterFacts {
  values: (number | null)[];
  /** For each register the port that writes it at the next clock edge, or 0. */
  written: (0 | 1 | 2)[];
  reads: [ReadFacts, ReadFacts];
}

function readOf(pins: Pins, port: 1 | 2, values: (number | null)[]): ReadFacts {
  const address = pins.value(`RA${port}`);
  const aims = (write: 1 | 2): boolean => address !== null && pins.on(`WE${write}`) && pins.value(`WA${write}`) === address;
  return { row: address === null ? null : address + 4, stored: address === null ? null : values[address + 4]!, from: aims(1) ? 1 : aims(2) ? 2 : 0 };
}

const [TOP, TALL] = [60, 500];

/** A second view of a part that is a real circuit. Its values are nets of that circuit. */
export const REGISTERS: Diagram<RegisterFacts> = {
  cell: 'RegisterFile',
  w: 777,
  h: 800,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  noteAt: 300,
  note: '',
  nets: {
    out_1: { width: 18, about: 'The register that read port 1 asks for, as it is stored now.' },
    out_2: { width: 18, about: 'The register that read port 2 asks for, as it is stored now.' },
  },
  blocks: {
    write_decoder: {
      title: '9 lines, twice',
      about: 'Two decoders, one for each write port. Each opens the one register that its address names, while its write line is plus.',
      at: [120, TOP, 130, TALL],
      pins: { WE1: ['N', 35], WE2: ['N', 75], WA1: ['W', 278.8], WA2: ['W', 364.3] },
    },
    nine_registers: {
      title: '18 trits each',
      about: 'A register takes a new word at the clock edge while its line is open. If both ports write the same one, port 1 wins.',
      at: [290, TOP, 230, TALL],
      pins: { WD1: ['S', 90], WD2: ['S', 120], CLK: ['S', 20], RST: ['S', 45] },
    },
    read_selectors: {
      title: '1 of 9, twice',
      about: 'All nine values reach both selectors. Each connects the one that its address names.',
      at: [560, TOP, 150, TALL],
      pins: { RA2: ['N', 125], RA1: ['S', 25], READ1: ['S', 55], READ2: ['S', 115] },
    },
    bypass_1: {
      title: 'the stored word or the new one',
      about: 'A register written in this cycle still holds its old word. Then the word from the write port goes straight to the reader.',
      at: [440, 612, 125, rowsHigh(1) + 4],
      pins: { STORED: ['N', 60], WD1: ['S', 25], WD2: ['S', 50], OUT: ['S', 100] },
    },
    bypass_2: {
      title: 'the stored word or the new one',
      about: 'The same for read port 2.',
      at: [610, 612, 125, rowsHigh(1) + 4],
      pins: { STORED: ['N', 65], WD1: ['S', 25], WD2: ['S', 50], OUT: ['E', 25] },
    },
  },
  wires: [
    ['WE1', 'WE1', 18, 'write_decoder.WE1'],
    ['WE2', 'WE2', 46, 'write_decoder.WE2'],
    ['WA1', 'WA1', 100, 'write_decoder.WA1'],
    ['WA2', 'WA2', 90, 'write_decoder.WA2'],
    ['WD1', 'WD1', 75, 705, 'bypass_2.WD1'],
    ['WD1', [380, 705], 'nine_registers.WD1'],
    ['WD1', [465, 705], 'bypass_1.WD1'],
    ['WD2', 'WD2', 55, 720, 'bypass_2.WD2'],
    ['WD2', [410, 720], 'nine_registers.WD2'],
    ['WD2', [490, 720], 'bypass_1.WD2'],
    ['CLK', 'CLK', 745, 310, 'nine_registers.CLK'],
    ['RST', 'RST', 760, 335, 'nine_registers.RST'],
    ['RA1', 'RA1', 95, 580, 'read_selectors.RA1'],
    ['RA2', 'RA2', 40, 32, 'read_selectors.RA2'],
    ['out_1', 'read_selectors.READ1', 595, 'bypass_1.STORED'],
    ['out_2', 'read_selectors.READ2', 'bypass_2.STORED'],
    ['RD1', 'bypass_1.OUT', 'RD1'],
    ['RD2', 'bypass_2.OUT', 755, 'RD2'],
  ],
  derive(pins) {
    const values = NAMES.map((name) => pins.value(name));
    return {
      values,
      written: NAMES.map((_, i) => (pins.level('decode1', i) === LEVEL_PLUS ? 1 : pins.level('decode2', i) === LEVEL_PLUS ? 2 : 0)),
      reads: [readOf(pins, 1, values), readOf(pins, 2, values)],
    };
  },
  drive({ reads }, wires) {
    wires.value('out_1', reads[0].stored);
    wires.value('out_2', reads[1].stored);
  },
  faces: ({ values, written, reads }) => ({
    // Two trits name a line: -4 is SP, 4 is E.
    write_decoder: { kind: 'lines', part: 'opens', rows: written.map((port) => (port === 0 ? null : `port ${port}`)) },
    nine_registers: { kind: 'lines', part: 'holds', rows: values.map((value, i) => [NAMES[i]!, wordText(value)]), lit: written.map((port) => port !== 0) },
    read_selectors: { kind: 'lines', part: 'reads', rows: NAMES, at: [reads[0].row, reads[1].row], pins: ['READ1', 'READ2'] },
    bypass_1: { kind: 'rows', rows: [['takes', TAKES[reads[0].from]]] },
    bypass_2: { kind: 'rows', rows: [['takes', TAKES[reads[1].from]]] },
  }),
};

const TAKES = ['register', 'port 1', 'port 2'];
