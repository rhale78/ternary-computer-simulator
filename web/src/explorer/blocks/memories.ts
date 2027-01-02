import { LEVEL_PLUS } from '../../net/protocol';
import { lower, share, upper } from './digits';
import { rowsHigh } from './ports';
import { count, tryteText } from './text';
import type { BlockPlan, Diagram, Face, NetPlan, WirePlan } from './types';

// -- U7, the ROM --------------------------------------------------------------------------------------------------------

export interface BankFacts {
  row: number | null;
  column: number | null;
  address: number | null;
  reads: boolean;
  tryte: number | null;
}

/** 3^4: lines of one bank, and trytes in each of them. */
const ROM_LINES = 81;
/** Middle of the ROM in the memory map. */
const ROM_CENTRE = -1_594_323;
const BANKS = [0, 1, 2] as const;
const bankX = (i: number): number => 90 + 290 * i;

export const ROM: Diagram<{ banks: BankFacts[] }> = {
  cell: 'Rom',
  w: 920,
  h: 880,
  note: 'The contents were made with the chip and cannot be changed, so there is no way for writing.',
  ports: { ROW0: ['W', 40], ROW1: ['W', 64], ROW2: ['W', 88], Q0: ['W', 670], Q1: ['W', 694], Q2: ['W', 718], SELECT: ['W', 780], READ: ['W', 810] },
  nets: Object.fromEntries(
    BANKS.flatMap((i): [string, NetPlan][] => [
      [`open_${i}`, { width: 1, role: 'control', about: `Plus while bank ${i} is selected and read.` }],
      [`from_cells_${i}`, { width: 9, about: 'The tryte of the chosen line and column.' }],
    ]),
  ),
  bars: BANKS.map((i) => [`ROW${i}`, bankX(i) - 34, 196, 44]),
  blocks: {
    ...Object.fromEntries(
      BANKS.flatMap((i): [string, BlockPlan][] => [
        [
          `decoder_${i}`,
          { title: '4 trits to 81 lines', about: 'The upper four trits of the row open one of 81 lines.', at: [bankX(i), 130, 84, 330], pins: { ROW: ['W', 80], OPEN: ['S', 42] } },
        ],
        [`cells_${i}`, { title: '81 lines of 81 trytes', about: 'Fixed trytes: each cell was connected to minus, zero or plus when the chip was made.', at: [bankX(i) + 98, 130, 136, 330], pins: {} }],
        [
          `column_selector_${i}`,
          { title: '1 of 81 trytes', about: 'The lower four trits of the row connect one tryte of the open line to the driver.', at: [bankX(i) + 98, 484, 136, 50], pins: { COLUMN: ['W', 25], READ: ['S', 122] } },
        ],
        [
          `output_driver_${i}`,
          { title: `drives Q${i}`, about: 'Connects the tryte to the pins while the bank is selected and read.', at: [bankX(i) + 98, 580, 136, 44], pins: { IN: ['N', 122], ENABLE: ['W', 24], OUT: ['S', 40] } },
        ],
      ]),
    ),
    control: {
      title: 'and',
      about: 'Opens a bank while READ and its trit of SELECT are plus.',
      at: [20, 762, 90, 80],
      pins: { SELECT: ['W', 18], READ: ['W', 48], OPEN_0: ['E', 18], OPEN_1: ['E', 36], OPEN_2: ['E', 54] },
    },
  },
  wires: [
    ['SELECT', 'SELECT', 'control.SELECT'],
    ['READ', 'READ', 'control.READ'],
    ...BANKS.flatMap((i): WirePlan[] => [
      [`ROW${i}`, `ROW${i}`, bankX(i) - 50, 210, [bankX(i) - 34, 210]],
      [`ROW${i}[4..7]`, [bankX(i) - 30, 210], `decoder_${i}.ROW`],
      [`ROW${i}[0..3]`, [bankX(i) - 30, 230], bankX(i) - 14, `column_selector_${i}.COLUMN`],
      [`from_cells_${i}`, `column_selector_${i}.READ`, `output_driver_${i}.IN`],
      [`Q${i}`, `output_driver_${i}.OUT`, `Q${i}`],
      [`open_${i}`, `control.OPEN_${i}`, `decoder_${i}.OPEN`],
      [`open_${i}`, [bankX(i) + 42, 604], `output_driver_${i}.ENABLE`],
    ]),
  ],
  derive: (pins) => ({
    banks: BANKS.map((i): BankFacts => {
      const row = pins.value(`ROW${i}`);
      const reads = pins.on('READ') && pins.level('SELECT', i) === LEVEL_PLUS;
      return {
        row: row === null ? null : upper(row, ROM_LINES),
        column: row === null ? null : lower(row, ROM_LINES),
        address: row === null ? null : ROM_CENTRE + 3 * row + i - 1,
        reads,
        tryte: reads ? pins.value(`Q${i}`) : null,
      };
    }),
  }),
  drive({ banks }, wires) {
    banks.forEach(({ reads }, i) => {
      wires.flag(`open_${i}`, reads);
      if (reads) {
        wires.copy(`from_cells_${i}`, `Q${i}`);
      }
    });
  },
  faces: ({ banks }) =>
    Object.fromEntries(
      banks.flatMap(({ row, column, address, reads, tryte }, i): [string, Face][] => {
        const open = reads && row !== null && column !== null;
        const [at, across] = open ? [share(row, ROM_LINES), share(column, ROM_LINES)] : [null, null];
        return [
          [`decoder_${i}`, { kind: 'decoder', at, text: open ? count(row, 3) : '' }],
          [`cells_${i}`, { kind: 'cells', reach: [14, 24], row: at, column: across, way: open ? 'read' : null, text: open ? `[${count(address, 10)}]` : 'not selected' }],
          [`column_selector_${i}`, { kind: 'columns', at: across, way: open ? 'read' : null, text: open ? `gives ${tryteText(tryte)}` : '' }],
          [`output_driver_${i}`, { kind: 'driver', on: reads }],
        ];
      }),
    ),
};

// -- The memories of the caches -----------------------------------------------------------------------------------------

export interface CacheFacts {
  /** One of 27 or 81 lines, and one of nine entries in it. */
  line: number | null;
  place: number | null;
  inUse: boolean;
  tag: number | null;
  data: number | null;
  writes: boolean;
  clears: boolean;
  /** Another chip has written over the entry at LOOK. */
  drops: boolean;
}

const CACHE_PLACES = 9;
/** The highest trit of the tag tryte marks an entry in use. */
const TAG_TRITS = 6561;

const cacheMemory = (cell: string, lines: number, upperTrits: string, many: string): Diagram<CacheFacts> => ({
  cell,
  w: 1008,
  h: 648,
  note: `The way of the entries through ${lines} lines is a choice of this drawing.`,
  nets: {},
  bars: [['INDEX', 40, 122, 44]],
  blocks: {
    entry_decoder: { title: `1 of ${lines} lines`, about: `The upper ${many} trits of the index open one line through both memories.`, at: [90, 76, 120, 180], pins: { INDEX: ['W', 60] } },
    data_cells: { title: `${lines * CACHE_PLACES} trytes`, about: `A copy of ${lines * CACHE_PLACES} trytes of the main memory, in fast cells beside the processor.`, at: [250, 76, 270, 180], pins: {} },
    tag_cells: {
      title: `${lines * CACHE_PLACES} tags`,
      about: 'For each tryte the upper part of its address, and one trit that tells that the entry is in use. CLEAR takes it from all entries, DROP from the one at LOOK.',
      at: [580, 76, 270, 180],
      pins: { CLEAR: ['N', 92], DROP: ['N', 176], LOOK: ['E', 124] },
    },
    data_selector: { title: '1 of 9', about: 'The lower two trits of the index choose one of the nine entries in the line.', at: [250, 300, 270, 50], pins: { INDEX: ['W', 25], ENABLE: ['E', 25], WRITE: ['S', 125], READ: ['S', 200] } },
    tag_selector: { title: '1 of 9', about: 'Chooses the tag of the same entry.', at: [580, 300, 270, 50], pins: { INDEX: ['W', 25], ENABLE: ['W', 42], WRITE: ['S', 125], READ: ['S', 200] } },
    entry: { title: 'what comes out', about: 'The entry that the index asks for. Whether its tag fits the address is decided outside, by the cache.', at: [724, 540, 270, rowsHigh(2)], pins: {} },
  },
  wires: [
    ['INDEX', 'INDEX', [40, 129.6]],
    [`INDEX[${upperTrits}]`, [44, 136], 'entry_decoder.INDEX'],
    ['INDEX[0..1]', [44, 154], 66, 'data_selector.INDEX'],
    ['INDEX[0..1]', [215, 325], 375, 560, 'tag_selector.INDEX'],
    ['DATA_IN', 'DATA_IN', 20, 372, 'data_selector.WRITE'],
    ['TAG_IN', 'TAG_IN', 'tag_selector.WRITE'],
    ['WRITE', 'WRITE', 40, 540, 'tag_selector.ENABLE'],
    ['WRITE', [540, 325], 'data_selector.ENABLE'],
    ['CLEAR', 'CLEAR', 24, 'tag_cells.CLEAR'],
    ['DROP', 'DROP', 'tag_cells.DROP'],
    ['LOOK', 'LOOK', 870, 'tag_cells.LOOK'],
    ['DATA', 'data_selector.READ', 425, 910, 'DATA'],
    ['TAG', 'tag_selector.READ', 390, 890, 'TAG'],
  ],
  derive(pins) {
    const index = pins.value('INDEX');
    const tag = pins.value('TAG');
    const clears = pins.on('CLEAR');
    return {
      line: index === null ? null : upper(index, CACHE_PLACES),
      place: index === null ? null : lower(index, CACHE_PLACES),
      inUse: pins.level('TAG', 8) === LEVEL_PLUS,
      tag: tag === null ? null : lower(tag, TAG_TRITS),
      data: pins.value('DATA'),
      writes: pins.on('WRITE') && !clears,
      clears,
      drops: pins.on('DROP') && !clears,
    };
  },
  drive: () => undefined,
  faces({ line, place, inUse, tag, data, writes, clears, drops }) {
    const at = line === null ? null : share(line, lines);
    const across = place === null ? null : share(place, CACHE_PLACES);
    const way = across === null ? null : writes ? 'write' : 'read';
    return {
      entry_decoder: { kind: 'decoder', at, text: `line ${count(line, 3)}` },
      data_cells: { kind: 'cells', reach: [40, 44], row: at, column: across, way, text: writes ? 'takes a new tryte' : 'gives its tryte' },
      tag_cells: { kind: 'cells', reach: [60, 44], row: at, column: across, way, text: clears ? 'all entries go' : drops ? 'one entry goes' : writes ? 'takes a new tag' : 'gives its tag' },
      data_selector: { kind: 'columns', at: across, way, text: `entry ${count(place, 2)}` },
      tag_selector: { kind: 'columns', at: across, way, text: `entry ${count(place, 2)}` },
      entry: { kind: 'rows', rows: [[inUse ? 'in use, tag' : 'not in use, tag', tryteText(tag)], ['data', tryteText(data)]] },
    };
  },
});

export const CACHE = cacheMemory('CacheSram', 81, '2..5', 'four');
/** A third of the entries, for the processor with the small caches. */
export const SMALL_CACHE = cacheMemory('CacheSramSmall', 27, '2..4', 'three');

export interface TagCopyFacts {
  line: number | null;
  place: number | null;
  inUse: boolean;
  tag: number | null;
  change: 'clears' | 'drops' | 'writes' | null;
}

/** The tags once more for the bus listener. */
const tagCopy = (cell: string, lines: number): Diagram<TagCopyFacts> => ({
  cell,
  w: 1296,
  h: 544,
  note: `The way of the tags through ${lines} lines is a choice of this drawing.`,
  nets: {},
  blocks: {
    tag_cells: {
      title: `${lines * CACHE_PLACES} tags, once more`,
      about: 'The same tags as in the cache memory beside it. INDEX says where a new one goes, LOOK which one comes out.',
      at: [150, 96, 996, 350],
      pins: { INDEX: ['W', 40], TAG_IN: ['W', 176], LOOK: ['W', 312], WRITE: ['N', 190], CLEAR: ['N', 490], DROP: ['N', 800], TAG: ['E', 176] },
    },
  },
  wires: [
    ...['INDEX', 'TAG_IN', 'LOOK'].map((pin): WirePlan => [pin, pin, `tag_cells.${pin}`]),
    ...['WRITE', 'CLEAR', 'DROP'].map((pin): WirePlan => [pin, pin, 48, `tag_cells.${pin}`]),
    ['TAG', 'tag_cells.TAG', 'TAG'],
  ],
  derive(pins) {
    const look = pins.value('LOOK');
    const tag = pins.value('TAG');
    return {
      line: look === null ? null : upper(look, CACHE_PLACES),
      place: look === null ? null : lower(look, CACHE_PLACES),
      inUse: pins.level('TAG', 8) === LEVEL_PLUS,
      tag: tag === null ? null : lower(tag, TAG_TRITS),
      change: pins.on('CLEAR') ? 'clears' : pins.on('DROP') ? 'drops' : pins.on('WRITE') ? 'writes' : null,
    };
  },
  drive: () => undefined,
  faces({ line, place, inUse, tag, change }) {
    const words = { clears: 'all entries go', drops: 'this entry goes', writes: 'takes a new tag' };
    return {
      tag_cells: {
        kind: 'cells',
        reach: [60, 44],
        row: line === null ? null : share(line, lines),
        column: place === null ? null : share(place, CACHE_PLACES),
        way: place === null ? null : 'read',
        text: change ? words[change] : inUse ? `tag ${tryteText(tag)}, in use` : 'not in use',
      },
    };
  },
});

export const TAG_COPY = tagCopy('CacheTagCopy', 81);
export const SMALL_TAG_COPY = tagCopy('CacheTagCopySmall', 27);

// -- The memory of the network chip ---------------------------------------------------------------------------------------

export interface FrameFacts {
  row: number | null;
  writes: boolean;
  sent: number | null;
  outgoing: number | null;
  fill: number | null;
  got: number | null;
  take: number | null;
  puts: boolean;
  /** Length of the frame in each of the three places, 0 for a free one. */
  lengths: number[] | null;
}

// 2026-12-26: a block that copied whole frames stood here. The chip does that over the bus now, three trytes at a time.
export const NETWORK_MEMORY: Diagram<FrameFacts> = {
  cell: 'NetworkMemory',
  w: 624,
  h: 720,
  note: 'A memory of about 13,000 trits. The simulation keeps them as numbers and not as cells.',
  nets: {},
  blocks: {
    outgoing_frame: {
      title: 'room for 364 trytes',
      about: 'The frame that is being sent. It comes from the main memory in rows of three trytes, and the sender asks for one tryte after the other.',
      at: [80, 60, 200, 230],
      pins: { WRITE: ['N', 76], ROW: ['W', 30], D: ['W', 120], SENT: ['W', 210], OUT: ['E', 210] },
    },
    received_frames: {
      title: 'three places of 364 trytes',
      about: 'Three received frames can wait here. A frame goes to the main memory in rows of three trytes, and then its place is free again.',
      at: [80, 320, 460, 350],
      pins: { PUT: ['N', 232], KEEP: ['N', 388], ROW: ['W', 15], FILL: ['W', 40], GOT: ['W', 130], TRYTE: ['W', 220], TAKE: ['W', 310], OUT: ['N', 430], WAITING: ['E', 220] },
    },
  },
  wires: [
    ['WRITE', 'WRITE', 'outgoing_frame.WRITE'],
    ['ROW', 'ROW', 'outgoing_frame.ROW'],
    ['ROW', [50, 90], 335, 'received_frames.ROW'],
    ['D', 'D', 'outgoing_frame.D'],
    ['SENT', 'SENT', 'outgoing_frame.SENT'],
    ['OUTGOING', 'outgoing_frame.OUT', 575, 'OUTGOING'],
    ['Q', 'received_frames.OUT', 180, 'Q'],
    ['PUT', 'PUT', 'received_frames.PUT'],
    ['KEEP', 'KEEP', 'received_frames.KEEP'],
    ['FILL', 'FILL', 'received_frames.FILL'],
    ['GOT', 'GOT', 'received_frames.GOT'],
    ['TRYTE', 'TRYTE', 'received_frames.TRYTE'],
    ['TAKE', 'TAKE', 'received_frames.TAKE'],
    ['WAITING', 'received_frames.WAITING', 'WAITING'],
  ],
  derive: (pins, devices) => ({
    row: pins.value('ROW'),
    writes: pins.on('WRITE'),
    sent: pins.value('SENT'),
    outgoing: pins.value('OUTGOING'),
    fill: pins.value('FILL'),
    got: pins.value('GOT'),
    take: pins.value('TAKE'),
    puts: pins.on('PUT'),
    lengths: devices?.network.lengths ?? null,
  }),
  drive: () => undefined,
  faces: (facts) => ({
    outgoing_frame: {
      kind: 'rows',
      rows: [
        ['tryte number', count(facts.sent, 6)],
        ['holds', tryteText(facts.outgoing)],
        ['next clock', facts.writes ? `takes row ${count(facts.row, 4)}` : 'keeps it'],
      ],
    },
    received_frames: {
      kind: 'rows',
      rows: [
        ...[-1, 0, 1].map((place): [string, string] => {
          const length = facts.lengths?.[place + 1];
          return [`place ${place}`, length === undefined ? '?' : length === 0 ? 'free' : `${count(length, 3)} trytes`];
        }),
        [`fills place ${facts.fill ?? '?'}`, facts.puts ? `tryte ${count(facts.got, 4)}` : 'nothing comes'],
      ],
      ...(facts.take === null ? {} : { mark: facts.take + 1 }),
    },
  }),
};
