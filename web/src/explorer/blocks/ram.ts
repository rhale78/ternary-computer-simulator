import { lower, share, upper } from './digits';
import { count, tryteText } from './text';
import type { Diagram } from './types';

/** 3^6: the trytes in each line of the cell array. */
const COLUMNS = 729;

export interface RamFacts {
  /** The trits of ROW above the lowest six: which line. Null while ROW has no valid level. */
  row: number | null;
  /** Lower six trits of ROW: which of the 729 trytes in the line. */
  column: number | null;
  address: number | null;
  selected: boolean;
  reads: boolean;
  writes: boolean;
  /** The tryte at that place as far as the pins tell it: the one that is read, or the one that is written. */
  tryte: number | null;
}

/** One kind of RAM chip. Pins as in MacroChips.cs, function as in RamBehavior. */
interface Kind {
  cell: string;
  lines: number;
  /** Trits of ROW that choose the line, and how many those are in words. */
  trits: string;
  many: string;
  /** Lines behind one field of the drawing. */
  field: number;
  holds: string;
  /** Address of row 0 of the middle bank, and the number of that chip. */
  centre: number;
  middle: number;
}

const bank = ({ cell, lines, trits, many, field, holds, centre, middle }: Kind): Diagram<RamFacts> => ({
  cell,
  w: 840,
  h: 560,
  note: `Each field stands for ${field} lines of 27 trytes. The place of the lines is exact.`,
  ports: { ROW: ['W', 95], D: ['W', 409], Q: ['W', 446], SELECT: ['W', 500], READ: ['W', 516], WRITE: ['W', 532] },
  nets: {
    drive: { width: 1, role: 'control', about: 'Plus while the chip is selected and read: the output may drive the bus.' },
    take: { width: 1, role: 'control', about: 'Plus while the chip is selected and written: the tryte goes in at the next clock edge.' },
    from_cells: { width: 9, about: 'The tryte of the chosen line and column on its way out.' },
    sensed: { width: 9, about: 'The tryte that was read, now with full levels.' },
    to_cells: { width: 9, about: 'The tryte on its way into the chosen cells.' },
  },
  blocks: {
    row_decoder: {
      title: `${many} trits to ${lines.toLocaleString('en-US')} lines`,
      about: `The upper ${many} trits of the row choose one of ${lines.toLocaleString('en-US')} lines. Only that line opens its cells.`,
      at: [150, 36, 120, 270],
      pins: { ROW: ['W', 59], SELECT: ['W', 240] },
    },
    cells: {
      title: `${lines.toLocaleString('en-US')} lines of 729 trytes`,
      about: `Each trit is kept by a cell of 22 transistors. ${lines.toLocaleString('en-US')} lines of 729 trytes are ${holds}. With every gate (page Hardware) you can open one.`,
      at: [310, 36, 500, 270],
      pins: {},
    },
    column_selector: {
      title: '1 of 729 trytes',
      about: 'The lower six trits of the row connect one tryte of the open line: out of the cells for reading, into them for writing.',
      at: [310, 346, 500, 50],
      pins: { COLUMN: ['W', 25], READ: ['S', 120], WRITE: ['S', 370] },
    },
    sense_amplifiers: {
      title: 'make weak levels strong',
      about: 'A cell gives only a trace of a level. Nine amplifiers make full levels of it.',
      at: [345, 423, 150, 44],
      pins: { IN: ['N', 85], ENABLE: ['S', 85], OUT: ['W', 23] },
    },
    output_driver: {
      title: 'drives Q',
      about: 'Connects the tryte to the pins while the chip is selected and read. Otherwise it lets go of them.',
      at: [150, 423, 140, 44],
      pins: { IN: ['E', 23], ENABLE: ['S', 70], OUT: ['W', 23] },
    },
    write_driver: {
      title: 'drives the cells',
      about: 'Pushes the tryte from the pins into the chosen cells while the chip is selected and written.',
      at: [610, 423, 140, 44],
      pins: { IN: ['W', 23], ENABLE: ['S', 70], OUT: ['N', 70] },
    },
    control: {
      title: 'read or write',
      about: 'Lets READ and WRITE through only while SELECT is plus.',
      at: [150, 488, 140, 60],
      pins: { SELECT: ['W', 12], READ: ['W', 28], WRITE: ['W', 44], DRIVE: ['N', 70], TAKE: ['E', 36] },
    },
  },
  bars: [['ROW', 88, 80, 44]],
  wires: [
    ['ROW', 'ROW', [88, 95]],
    [`ROW[${trits}]`, [92, 95], 'row_decoder.ROW'],
    ['ROW[0..5]', [92, 114], 115, 371, 'column_selector.COLUMN'],
    ['SELECT', 'SELECT', 'control.SELECT'],
    ['SELECT', [50, 500], 276, 'row_decoder.SELECT'],
    ['READ', 'READ', 'control.READ'],
    ['WRITE', 'WRITE', 'control.WRITE'],
    ['from_cells', 'column_selector.READ', 'sense_amplifiers.IN'],
    ['sensed', 'sense_amplifiers.OUT', 'output_driver.IN'],
    ['Q', 'output_driver.OUT', 'Q'],
    ['D', 'D', 580, 'write_driver.IN'],
    ['to_cells', 'write_driver.OUT', 'column_selector.WRITE'],
    ['drive', 'control.DRIVE', 'output_driver.ENABLE'],
    ['drive', [220, 478], 430, 'sense_amplifiers.ENABLE'],
    ['take', 'control.TAKE', 680, 'write_driver.ENABLE'],
  ],
  derive(pins, _devices, part) {
    const row = pins.value('ROW');
    const selected = pins.on('SELECT');
    const reads = selected && pins.on('READ');
    const writes = selected && pins.on('WRITE');
    return {
      row: row === null ? null : upper(row, COLUMNS),
      column: row === null ? null : lower(row, COLUMNS),
      address: row === null ? null : centre + 3 * row + Number(part.slice(1)) - middle,
      selected,
      reads,
      writes,
      tryte: writes ? pins.value('D') : reads ? pins.value('Q') : null,
    };
  },
  drive(facts, wires) {
    wires.flag('drive', facts.reads);
    wires.flag('take', facts.writes);
    if (facts.reads) {
      wires.copy('from_cells', 'Q');
      wires.copy('sensed', 'Q');
    }
    if (facts.writes) {
      wires.copy('to_cells', 'D');
    }
  },
  faces(facts) {
    const { row, column, reads, writes, address, tryte } = facts;
    const open = facts.selected && row !== null && column !== null;
    const at = open ? share(row, lines) : null;
    const across = open ? share(column, COLUMNS) : null;
    const way = !open ? null : writes ? 'write' : reads ? 'read' : null;
    return {
      row_decoder: { kind: 'decoder', at, text: `line ${count(open ? row : null, 4)}` },
      cells: { kind: 'cells', row: at, column: across, way, text: open ? `[${count(address, 9)}] ${writes ? 'takes' : 'holds'} ${tryteText(tryte)}` : 'not selected' },
      column_selector: { kind: 'columns', at: across, way, text: `tryte ${count(open ? column : null, 4)}` },
      sense_amplifiers: { kind: 'driver', on: reads },
      output_driver: { kind: 'driver', on: reads },
      write_driver: { kind: 'driver', on: writes },
    };
  },
});

/** U4, U5 and U6. */
export const RAM = bank({ cell: 'RamBank', lines: 729, trits: '6..11', many: 'six', field: 27, holds: '531,441 trytes, a third of the first RAM', centre: 0, middle: 5 });

/** U20, U21 and U22. */
export const UPPER_RAM = bank({ cell: 'UpperRamBank', lines: 2187, trits: '6..12', many: 'seven', field: 81, holds: '1,594,323 trytes, a third of the upper RAM', centre: 4782969, middle: 21 });
