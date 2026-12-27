import type { DevicesBlock } from '../../net/protocol';
import { LEVEL_PLUS } from '../../net/protocol';
import { share } from './digits';
import { count, tryteText, wordText } from './text';
import type { BlockPlan, Diagram, NetPlan, Pins, WirePlan } from './types';

/** The parts that stay arrays when every gate is simulated: what lies behind the selecting gates of MemoryGates.cs, and the small memories of U8. */

export interface CellsFacts {
  line: number | null;
  column: number | null;
  /** What a second reader has selected at the same time: the beam. */
  beamLine: number | null;
  beamColumn: number | null;
  reads: boolean;
  writes: boolean;
  tryte: number | null;
  beamTryte: number | null;
  kept: number | null;
}

interface Kind {
  cell: string;
  /** Widths of the groups of wires, lowest trits first. */
  columns: readonly number[];
  lines: readonly number[];
  writable: boolean;
  beam: boolean;
}

const total = (groups: readonly number[]): number => groups.reduce((product, width) => product * width, 1);
const tritsOf = (groups: readonly number[]): number => Math.round(Math.log(total(groups)) / Math.log(3));

/** The number that a set of groups means: in each of them one wire is plus. Null when that is not so. */
function chosen(pins: Pins, prefix: string, groups: readonly number[]): number | null {
  let number = 0;
  let weight = 1;
  for (const [i, width] of groups.entries()) {
    const plus = Array.from({ length: width }, (_, wire) => wire).filter((wire) => pins.level(`${prefix}${i}`, wire) === LEVEL_PLUS);
    if (plus.length !== 1) {
      return null;
    }
    number += (plus[0]! - (width - 1) / 2) * weight;
    weight *= width;
  }
  return number;
}

function cellsOf({ cell, columns, lines, writable, beam }: Kind): Diagram<CellsFacts> {
  const [allLines, allColumns] = [total(lines), total(columns)];
  const readers = beam ? ['', 'BEAM_'] : [''];
  const groups = readers.flatMap((reader) => [
    { name: `${reader.toLowerCase()}column_gates`, wire: `${reader.toLowerCase()}column`, pins: columns.map((_, i) => `${reader}COLUMN${i}`), all: allColumns, what: 'column' },
    { name: `${reader.toLowerCase()}line_gates`, wire: `${reader.toLowerCase()}line`, pins: lines.map((_, i) => `${reader}LINE${i}`), all: allLines, what: 'line' },
  ]);
  // The planner spreads the pins of a box evenly over its sides; the drawing has to meet them there.
  const west = [...groups.slice(0, 2).flatMap((group) => group.pins), ...(writable ? ['D'] : []), ...groups.slice(2).flatMap((group) => group.pins)];
  const east = ['BITS', ...(writable ? ['KEPT'] : []), ...(beam ? ['BEAM_BITS'] : [])];
  const pitch = 75;
  const h = pitch * (west.length + 1);
  const w = h * { RamArray: 96 / 120, UpperRamArray: 114 / 133, RomArray: 96 / 81, VideoArray: 132 / 198 }[cell]!;
  const yOf = (pin: string): number => pitch * (west.indexOf(pin) + 1);
  const outAt = (pin: string): number => (h * (east.indexOf(pin) + 1)) / (east.length + 1);
  const [left, top, wide] = [210, 50, w - 260];
  const middle = (pins: readonly string[]): number => (yOf(pins[0]!) + yOf(pins.at(-1)!)) / 2 + 12;
  const orders = writable ? ['OPEN', 'STORE'] : ['OPEN'];
  const orderAt = (i: number): number => (w * (i + 1)) / (orders.length + 1);
  return {
    cell,
    w,
    h,
    note: '',
    nets: Object.fromEntries(
      groups.map(({ wire, all, what }): [string, NetPlan] => [
        wire,
        { width: tritsOf(what === 'line' ? lines : columns), role: 'address', about: `Stands for ${count(all, 0)} wires, one for each ${what}. One of them is plus, and the value is its number.` },
      ]),
    ),
    blocks: {
      ...Object.fromEntries(
        groups.map(({ name, wire, pins, all, what }): [string, BlockPlan] => [
          name,
          {
            title: `1 of ${count(all, 0)}`,
            about: `For each ${what} there is one gate. It gives plus when its wire in each of the ${pins.length} groups is plus.`,
            at: [40, yOf(pins[0]!) - 25, 125, yOf(pins.at(-1)!) - yOf(pins[0]!) + 50],
            pins: { ...Object.fromEntries(pins.map((pin): [string, ['W', number]] => [pin, ['W', yOf(pin) - yOf(pins[0]!) + 25]])), [wire.toUpperCase()]: ['E', middle(pins) - yOf(pins[0]!) + 25] },
          },
        ]),
      ),
      cells: {
        title: `${count(allLines, 0)} lines of ${count(allColumns, 0)} trytes`,
        about: writable
          ? 'Nine cells of 22 transistors for each tryte. The simulation keeps them as numbers; beside this part one cell is drawn, with a trit that is in here now.'
          : 'Nine fixed connections for each tryte, made with the chip: to minus, to zero or to plus. The simulation keeps them as numbers.',
        at: [left, top, wide, h - 2 * top],
        pins: {
          ...Object.fromEntries(groups.map(({ wire, pins }): [string, ['W', number]] => [wire.toUpperCase(), ['W', middle(pins) - top]])),
          ...(writable ? { D: ['W', yOf('D') - top] as ['W', number] } : {}),
          ...Object.fromEntries(east.map((pin): [string, ['E', number]] => [pin, ['E', outAt(pin) - top]])),
          ...Object.fromEntries(orders.map((pin, i): [string, ['N', number]] => [pin, ['N', wide * (0.35 + 0.4 * i)]])),
        },
      },
    },
    wires: [
      ...groups.flatMap(({ name, wire, pins }): WirePlan[] => [...pins.map((pin): WirePlan => [pin, pin, `${name}.${pin}`]), [wire, `${name}.${wire.toUpperCase()}`, `cells.${wire.toUpperCase()}`]]),
      ...(writable ? [['D', 'D', 'cells.D'] as WirePlan] : []),
      ...east.map((pin): WirePlan => [pin, `cells.${pin}`, pin]),
      ...orders.map((pin, i): WirePlan => (Math.abs(orderAt(i) - (left + wide * (0.35 + 0.4 * i))) < 0.01 ? [pin, pin, `cells.${pin}`] : [pin, pin, 32 - 16 * i, `cells.${pin}`])),
    ],
    derive: (pins) => ({
      line: chosen(pins, 'LINE', lines),
      column: chosen(pins, 'COLUMN', columns),
      beamLine: beam ? chosen(pins, 'BEAM_LINE', lines) : null,
      beamColumn: beam ? chosen(pins, 'BEAM_COLUMN', columns) : null,
      reads: pins.on('OPEN'),
      writes: writable && pins.on('STORE'),
      tryte: writable && pins.on('STORE') ? pins.value('D') : pins.on('OPEN') ? pins.value('BITS') : null,
      beamTryte: beam ? pins.value('BEAM_BITS') : null,
      kept: writable ? pins.value('KEPT') : null,
    }),
    drive(facts, wires) {
      wires.value('line', facts.line);
      wires.value('column', facts.column);
      if (beam) {
        wires.value('beam_line', facts.beamLine);
        wires.value('beam_column', facts.beamColumn);
      }
    },
    faces(facts) {
      const { line, column, reads, writes, tryte, beamLine, beamColumn } = facts;
      const open = line !== null && column !== null;
      const gates = (number: number | null, what: string): { kind: 'rows'; rows: [string, string][] } => ({ kind: 'rows', rows: [[what, count(number, 5)]] });
      return {
        line_gates: gates(line, 'line'),
        column_gates: gates(column, 'column'),
        ...(beam ? { beam_line_gates: gates(beamLine, 'line'), beam_column_gates: gates(beamColumn, 'column') } : {}),
        cells: {
          kind: 'cells',
          reach: [0, 0],
          row: open ? share(line, allLines) : null,
          column: open ? share(column, allColumns) : null,
          way: !open ? null : writes ? 'write' : reads ? 'read' : null,
          text: !open ? 'no line' : writes ? `takes ${tryteText(tryte)}` : reads ? `gives ${tryteText(tryte)}` : 'rests',
          ...(beamLine === null || beamColumn === null ? {} : { also: [share(beamLine, allLines), share(beamColumn, allColumns)] as [number, number] }),
        },
      };
    },
  };
}

export const RAM_CELLS = cellsOf({ cell: 'RamArray', columns: [9, 9, 9], lines: [9, 9, 9], writable: true, beam: false });
export const UPPER_RAM_CELLS = cellsOf({ cell: 'UpperRamArray', columns: [9, 9, 9], lines: [9, 9, 9, 3], writable: true, beam: false });
export const ROM_CELLS = cellsOf({ cell: 'RomArray', columns: [9, 9], lines: [9, 9], writable: false, beam: false });
export const VIDEO_CELLS = cellsOf({ cell: 'VideoArray', columns: [9, 9, 3], lines: [9, 9, 3], writable: true, beam: true });

// -- The small memories of the video controller ---------------------------------------------------------------------------

interface CharacterFacts {
  character: number | null;
  row: number | null;
  dots: number | null;
}

/** Nine dots from left to right: dark, half and full. The leftmost is the highest trit. */
function dotsText(tryte: number | null): string {
  if (tryte === null) {
    return '?';
  }
  // From 0 to 19,682, so that every trit has the values 0 to 2.
  return Array.from({ length: 9 }, (_, i) => '.+#'[Math.floor((tryte + 9841) / 3 ** (8 - i)) % 3]).join('');
}

export const CHARACTERS: Diagram<CharacterFacts> = {
  cell: 'CharacterRom',
  w: 600,
  h: 320,
  note: '',
  nets: { place: { width: 12, role: 'address', about: 'Character and row, written one after the other: the address of one row of dots.' } },
  blocks: {
    address: { title: 'one number of two', about: 'The three trits of the row and the nine of the character stand side by side. Nothing has to be computed.', at: [60, 70, 170, 180], pins: { CHARACTER: ['W', 320 / 3 - 70], ROW: ['W', 640 / 3 - 70], PLACE: ['E', 90] } },
    shapes: { title: '19,683 characters', about: 'Sixteen rows of nine dots for each character. A dot is dark, half or full. The simulation keeps them as numbers.', at: [300, 90, 230, 140], pins: { PLACE: ['W', 70], DOTS: ['E', 70] } },
  },
  wires: [
    ['CHARACTER', 'CHARACTER', 'address.CHARACTER'],
    ['ROW', 'ROW', 'address.ROW'],
    ['place', 'address.PLACE', 'shapes.PLACE'],
    ['DOTS', 'shapes.DOTS', 'DOTS'],
  ],
  derive: (pins) => ({ character: pins.value('CHARACTER'), row: pins.value('ROW'), dots: pins.value('DOTS') }),
  drive: ({ character, row }, wires) => wires.value('place', character === null || row === null ? null : 27 * character + row),
  faces: ({ character, row, dots }) => ({
    address: { kind: 'rows', rows: [['character', tryteText(character)], ['row', count(row, 3)]] },
    // The rows count from -13.
    shapes: { kind: 'rows', rows: [['row', count(row === null ? null : row + 13, 2)], ['dots', dotsText(dots)]] },
  }),
};

interface PaletteFacts {
  list: number[];
  front: number | null;
  index: number | null;
  writes: boolean;
}

export const PALETTE: Diagram<PaletteFacts> = {
  cell: 'PaletteMemory',
  w: 540,
  h: 405,
  note: '',
  nets: {},
  blocks: {
    colours: {
      title: '27 colours',
      about: 'Three doors to the same 27 trytes: one for the processor, one for the front and one for the back colour of the dot. The mark is the front colour.',
      at: [110, 60, 320, 290],
      pins: { INDEX: ['W', 21], D: ['W', 102], FRONT: ['W', 183], BACK: ['W', 264], WRITE: ['N', 160], Q: ['E', 101.25 - 60], FRONT_COLOUR: ['E', 202.5 - 60], BACK_COLOUR: ['E', 303.75 - 60] },
    },
  },
  wires: [
    ...['INDEX', 'D', 'FRONT', 'BACK', 'WRITE'].map((pin): WirePlan => [pin, pin, `colours.${pin}`]),
    ...['Q', 'FRONT_COLOUR', 'BACK_COLOUR'].map((pin): WirePlan => [pin, `colours.${pin}`, pin]),
  ],
  derive: (pins, devices: DevicesBlock | null) => ({ list: devices?.video.palette ?? [], front: pins.value('FRONT'), index: pins.value('INDEX'), writes: pins.on('WRITE') }),
  drive: () => undefined,
  faces: ({ list, front, index, writes }) => ({
    colours: { kind: 'colours', list, at: front === null ? null : front + 13, text: writes ? `takes colour ${count(index, 3)}` : `gives colour ${count(front, 3)}` },
  }),
};

export const PICTURES: Diagram<{ pictures: number | null }> = {
  cell: 'PictureCount',
  w: 408,
  h: 256,
  note: '',
  nets: {},
  blocks: { real_time: { title: '60 per second', about: 'Counts 60 pictures in each second of real time, so that programs move things at an even pace however fast the simulation runs.', at: [50, 70, 290, 116], pins: { COUNT: ['E', 58] } } },
  wires: [['COUNT', 'real_time.COUNT', 'COUNT']],
  derive: (pins) => ({ pictures: pins.value('COUNT') }),
  drive: () => undefined,
  faces: ({ pictures }) => ({ real_time: { kind: 'rows', rows: [['pictures', wordText(pictures)]] } }),
};
