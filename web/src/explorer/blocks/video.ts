import type { DevicesBlock } from '../../net/protocol';
import { LEVEL_PLUS } from '../../net/protocol';
import { lower, share, upper } from './digits';
import { portFacts, rowsHigh, type PortFacts } from './ports';
import { count, tryteText, wordText } from './text';
import type { BlockPlan, Diagram, Face, NetPlan, WirePlan } from './types';

/** 3^5: lines of a bank, and trytes in each of them. */
const LINES = 243;
/** 3^11 trytes of video memory around this address. */
const TRYTES = 177_147;
const CENTRE = 1_594_323;
/** The picture of the beam as docs/spec/02-machine.md gives it: lines that are seen, and the share of a line that is. */
const SEEN_LINES = 486;
const SEEN_SHARE = 0.8;
/** Every place of the beam at the start of a cycle is a whole number of these parts of a line, see VideoBeam.cs. */
const LINE_PARTS = 3969;
const TEXT = { w: 720, h: 400, cellW: 9, cellH: 16, columns: 80 };
const PIXELS = { w: 243, linesEach: 3 };
const FINE = { w: 648, trytes: 216, each: 3 };
const MODES = ['text', 'graphics', 'fine graphics'] as const;

interface Bank {
  row: number | null;
  address: number | null;
  reads: boolean;
  writes: boolean;
  tryte: number | null;
}

interface Beam {
  /** The beam draws the picture. Otherwise it is in one of the pauses. */
  seen: boolean;
  line: number;
  /** Dot of the picture that the mode has, from the left upper corner. */
  x: number;
  y: number;
  /** The tryte that the dot comes from, counted from the middle of the video memory. */
  offset: number;
  /** Text: 9 times the line in the cell plus the column. Fine graphics: which of the three pixels. */
  inside: number;
  /** - at the end of a line, + at the end of a frame. */
  pause: -1 | 0 | 1;
  red: number;
  green: number;
  blue: number;
  /** The entry of the palette with this colour, or null when there is none or more than one. */
  entry: number | null;
}

export interface VideoFacts {
  banks: Bank[];
  beam: Beam | null;
  port: PortFacts;
}

const BANKS = [0, 1, 2] as const;
const bankY = (i: number): number => 45 + 115 * i;

function beamOf({ video }: DevicesBlock): Beam {
  const { mode, start, palette } = video;
  const { line, along, red, green, blue } = video.beam;
  const pause = line >= SEEN_LINES ? 1 : along >= SEEN_SHARE ? -1 : 0;
  const seen = pause === 0;
  // In whole numbers: with fractions the beam fell one dot short wherever it stands exactly at the start of one.
  const dotOf = (dots: number): number => Math.floor((Math.round(along * LINE_PARTS) * 5 * dots) / (LINE_PARTS * 4));
  let [x, y, place, inside] = [0, 0, 0, 0];
  if (seen && mode === 0) {
    x = dotOf(TEXT.w);
    y = Math.floor((line * TEXT.h) / SEEN_LINES);
    place = 2 * (Math.floor(y / TEXT.cellH) * TEXT.columns + Math.floor(x / TEXT.cellW));
    inside = 9 * (y % TEXT.cellH) + (x % TEXT.cellW);
  } else if (seen && mode === 1) {
    x = dotOf(PIXELS.w);
    y = Math.floor(line / PIXELS.linesEach);
    place = y * PIXELS.w + x;
  } else if (seen) {
    x = dotOf(FINE.w);
    y = line;
    place = y * FINE.trytes + Math.floor(x / FINE.each);
    inside = x % FINE.each;
  }
  const colour = 729 * red + 27 * green + blue;
  const only = palette.indexOf(colour);
  const entry = seen && mode !== 1 && only >= 0 && palette.lastIndexOf(colour) === only ? only : null;
  return { seen, line, x, y, offset: lower(start + place, TRYTES), inside, pause, red, green, blue, entry };
}

const bank = (i: number): [string, BlockPlan] => [
  `bank_${i}`,
  {
    title: `every third tryte, ${['the first', 'the second', 'the third'][i]}`,
    about: '243 lines of 243 trytes. A decoder for the line and a selector for the column are inside, as in the memory chips.',
    at: [400, bankY(i), 190, 104],
    pins: { PLACE: ['W', 35], DATA: ['W', 75], BEAM: ['E', 35], SEEN: ['E', 75] },
    both: ['DATA'],
  },
];

/** U8. The memory is part of the simulation; the way of the beam through the chip is worked out from its place at this cycle. */
export const VIDEO: Diagram<VideoFacts> = {
  cell: 'VideoController',
  w: 900,
  h: 1060,
  note: 'The beam reads faster than the clock runs. You see the dot at the start of the cycle.',
  ports: {
    ROW0: ['W', 65], ROW1: ['W', 89], ROW2: ['W', 113], BANK_D: ['W', 160], Q0: ['W', 205], Q1: ['W', 229], Q2: ['W', 253], BANK_SELECT: ['W', 300], READ: ['W', 324], WRITE: ['W', 348],
    D: ['S', 125], REG: ['S', 310], RW: ['S', 360], READY: ['S', 410], SELECT: ['S', 460],
    RED: ['E', 855], GREEN: ['E', 905], BLUE: ['E', 955], SYNC: ['E', 1020],
  },
  nets: {
    ...Object.fromEntries(
      BANKS.flatMap((i): [string, NetPlan][] => [
        [`place_${i}`, { width: 10, role: 'address', about: 'Line and column that the processor asks for in this bank.' }],
        [`data_${i}`, { width: 9, about: 'The tryte that goes between the processor and this bank.' }],
      ]),
    ),
    fetch: { width: 11, role: 'address', about: 'The tryte that the beam needs, counted from the middle of the video memory. The lowest trit chooses the bank.' },
    seen: { width: 9, about: 'The tryte that the beam gets. In the text mode a second one with the colours follows it.' },
    line: { width: 7, about: 'The line that the beam draws, from the top.' },
    dot: { width: 7, about: 'The dot of the picture in this line, from the left.' },
    inside: { width: 6, about: 'Which dot of the character cell, or which of the three pixels in the tryte.' },
    pause: { width: 1, role: 'control', about: 'Minus in the pause after a line, plus in the pause after a frame, zero while the picture is drawn.' },
    mode: { width: 2, role: 'control', about: 'Text, graphics or fine graphics. It chooses the way from the memory to the colours.' },
    start: { width: 18, about: 'Where the picture begins in the video memory.' },
    cursor: { width: 18, about: 'The cell with the cursor, from 0 to 1999.' },
    shape: { width: 1, role: 'control', about: 'Minus hides the cursor, zero is a line, plus a block.' },
    new_colour: { width: 9, about: 'The colour in the palette at the chosen index. A program writes it through port 43.' },
    letter: { width: 3, about: 'Colour number of this dot: that of the character or that of its ground.' },
    pixel: { width: 3, about: 'Colour number of this pixel.' },
    from_palette: { width: 9, about: 'Red, green and blue of the colour number.' },
    colour: { width: 9, about: 'Three trits each for red, green and blue.' },
    reads: { width: 1, role: 'control', about: 'Plus while the processor reads a port of this chip.' },
    register: { width: 2, role: 'address', about: 'Which register the processor means.' },
    takes: { width: 1, role: 'control', about: 'Plus in the cycle in which a register takes the word from the bus.' },
    written: { width: 18, about: 'The word on its way from the bus to a register.' },
    answer: { width: 18, about: 'The register on its way to the bus.' },
  },
  bars: [['colour', 700, 840, 130]],
  blocks: {
    processor_side: {
      title: 'the way of the processor',
      about: 'To the processor this is memory like any other. It reaches one, two or three neighbouring trytes at a time.',
      at: [110, 45, 200, 334],
      pins: {
        ROW0: ['W', 20], ROW1: ['W', 44], ROW2: ['W', 68], BANK_D: ['W', 115], Q0: ['W', 160], Q1: ['W', 184], Q2: ['W', 208], BANK_SELECT: ['W', 255], READ: ['W', 279], WRITE: ['W', 303],
        ...Object.fromEntries(BANKS.flatMap((i): [string, ['E', number]][] => [[`PLACE_${i}`, ['E', 35 + 115 * i]], [`DATA_${i}`, ['E', 75 + 115 * i]]])),
      },
    },
    ...Object.fromEntries(BANKS.map(bank)),
    beam_counter: { title: 'line and dot', about: 'Counts 525 lines 60 times per second. 486 of them are seen, and of each line the first 80 percent.', at: [690, 40, 185, rowsHigh(3)], pins: { LINE: ['S', 40], DOT: ['S', 120], PAUSE: ['E', 30] } },
    address_former: {
      title: 'from the dot to the tryte',
      about: 'Works out which tryte of the video memory the dot comes from: the beginning of the picture, plus the way to this line, plus the way in it.',
      at: [690, 170, 185, rowsHigh(3)],
      pins: { LINE: ['N', 40], DOT: ['N', 120], FETCH: ['W', 25], START: ['W', 65], INSIDE: ['S', 30] },
    },
    registers: {
      title: 'nine ports',
      about: 'Mode, beginning of the picture, cursor and palette, as programs set them through the ports.',
      at: [250, 430, 215, rowsHigh(8) + 6],
      pins: { START: ['N', 185], CURSOR: ['E', 50], SHAPE: ['E', 70], MODE: ['E', 90], PALETTE: ['E', 160], IN: ['W', 70], OUT: ['W', 110], REGISTER: ['S', 70], TAKE: ['S', 160] },
    },
    character_generator: {
      title: 'text: the shapes of the letters',
      about: 'Holds a picture of 9 by 16 dots for each character. A dot gets the colour of the letter or the one of the ground.',
      at: [535, 450, 160, rowsHigh(3)],
      pins: { SEEN: ['N', 85], CURSOR: ['W', 30], SHAPE: ['W', 50], MODE: ['W', 70], INSIDE: ['E', 25], LETTER: ['E', 65] },
    },
    pixel_splitter: {
      title: 'fine graphics: three pixels',
      about: 'Three pixels lie in a tryte. This takes the three trits of the one under the beam.',
      at: [535, 565, 160, rowsHigh(1)],
      pins: { SEEN: ['W', 14], MODE: ['W', 34], INSIDE: ['E', 25], PIXEL: ['S', 60] },
    },
    palette: { title: '27 colours', about: 'Turns a colour number into red, green and blue. Text and fine graphics use it.', at: [535, 660, 160, 108], pins: { PIXEL: ['N', 60], LETTER: ['N', 130], NEW: ['W', 50], OUT: ['E', 60] } },
    path_selector: {
      title: 'which way is used',
      about: 'In the graphics mode a tryte is a colour itself and goes straight to the converters. In the other modes the colour comes from the palette.',
      at: [765, 640, 115, 100],
      pins: { DIRECT: ['W', 20], PALETTE: ['W', 80], MODE: ['S', 30], OUT: ['S', 85] },
    },
    bus_driver: { title: 'to and from the bus', about: 'Drives the data bus while a port is read, and takes the word from the bus when it is written.', at: [40, 880, 170, 48], pins: { BUS: ['S', 85], ENABLE: ['E', 24], WRITTEN: ['N', 50], ANSWER: ['N', 120] }, both: ['BUS'] },
    port_decoder: {
      title: 'which port',
      about: 'Finds out which register the processor means, and whether it reads or writes.',
      at: [270, 880, 220, rowsHigh(2)],
      pins: { REG: ['S', 40], RW: ['S', 90], READY: ['S', 140], SELECT: ['S', 190], READS: ['W', 24], REGISTER: ['N', 50], TAKES: ['N', 140] },
    },
    red_output: { title: '27 steps', about: 'Turns three trits into one of 27 brightnesses.', at: [745, 833, 120, 44], pins: { IN: ['W', 22], OUT: ['E', 22] } },
    green_output: { title: '27 steps', about: 'Turns three trits into one of 27 brightnesses.', at: [745, 883, 120, 44], pins: { IN: ['W', 22], OUT: ['E', 22] } },
    blue_output: { title: '27 steps', about: 'Turns three trits into one of 27 brightnesses.', at: [745, 933, 120, 44], pins: { IN: ['W', 22], OUT: ['E', 22] } },
    sync_generator: { title: 'pulses in the pauses', about: 'Tells the monitor when a new line begins and when a new picture does.', at: [700, 990, 165, 48], pins: { PAUSE: ['E', 12], OUT: ['E', 30] } },
  },
  wires: [
    ...['ROW0', 'ROW1', 'ROW2', 'BANK_D', 'BANK_SELECT', 'READ', 'WRITE'].map((pin): WirePlan => [pin, pin, `processor_side.${pin}`]),
    ...BANKS.flatMap((i): WirePlan[] => [
      [`Q${i}`, `processor_side.Q${i}`, `Q${i}`],
      [`place_${i}`, `processor_side.PLACE_${i}`, `bank_${i}.PLACE`],
      [`data_${i}`, `processor_side.DATA_${i}`, `bank_${i}.DATA`],
    ]),
    ['fetch', 'address_former.FETCH', 'bank_1.BEAM'],
    ['fetch', [650, 195], 80, 'bank_0.BEAM'],
    ['fetch', [650, 195], 310, 'bank_2.BEAM'],
    ['seen', 'bank_0.SEEN', 620, 'character_generator.SEEN'],
    ['seen', 'bank_1.SEEN', [620, 235]],
    ['seen', 'bank_2.SEEN', [620, 350]],
    ['seen', [620, 425], 518, 'pixel_splitter.SEEN'],
    ['seen', [620, 425], 742, 'path_selector.DIRECT'],
    ['line', 'beam_counter.LINE', 'address_former.LINE'],
    ['dot', 'beam_counter.DOT', 'address_former.DOT'],
    ['pause', 'beam_counter.PAUSE', 888, 'sync_generator.PAUSE'],
    ['inside', 'address_former.INSIDE', 590, 'pixel_splitter.INSIDE'],
    ['inside', [720, 475], 'character_generator.INSIDE'],
    ['start', 'registers.START', 400, 670, 'address_former.START'],
    ['cursor', 'registers.CURSOR', 'character_generator.CURSOR'],
    ['shape', 'registers.SHAPE', 'character_generator.SHAPE'],
    ['mode', 'registers.MODE', 500, 790, 795, 'path_selector.MODE'],
    ['mode', [500, 520], 'character_generator.MODE'],
    ['mode', [500, 599], 'pixel_splitter.MODE'],
    ['new_colour', 'registers.PALETTE', 482, 710, 'palette.NEW'],
    ['letter', 'character_generator.LETTER', 706, 636, 665, 'palette.LETTER'],
    ['pixel', 'pixel_splitter.PIXEL', 'palette.PIXEL'],
    ['from_palette', 'palette.OUT', 'path_selector.PALETTE'],
    ['colour', 'path_selector.OUT', 810, 680, 905, [700, 905]],
    ['colour[6..8]', [704, 855], 'red_output.IN'],
    ['colour[3..5]', [704, 905], 'green_output.IN'],
    ['colour[0..2]', [704, 955], 'blue_output.IN'],
    ['RED', 'red_output.OUT', 'RED'],
    ['GREEN', 'green_output.OUT', 'GREEN'],
    ['BLUE', 'blue_output.OUT', 'BLUE'],
    ['SYNC', 'sync_generator.OUT', 'SYNC'],
    ['D', 'D', 'bus_driver.BUS'],
    ['REG', 'REG', 'port_decoder.REG'],
    ['RW', 'RW', 'port_decoder.RW'],
    ['READY', 'READY', 'port_decoder.READY'],
    ['SELECT', 'SELECT', 'port_decoder.SELECT'],
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ['register', 'port_decoder.REGISTER', 'registers.REGISTER'],
    ['takes', 'port_decoder.TAKES', 'registers.TAKE'],
    ['written', 'bus_driver.WRITTEN', 500, 'registers.IN'],
    ['answer', 'registers.OUT', 160, 'bus_driver.ANSWER'],
  ],
  derive: (pins, devices) => ({
    banks: BANKS.map((i): Bank => {
      const row = pins.value(`ROW${i}`);
      const chosen = pins.level('BANK_SELECT', i) === LEVEL_PLUS;
      const [reads, writes] = [chosen && pins.on('READ'), chosen && pins.on('WRITE')];
      return {
        row,
        address: row === null ? null : CENTRE + 3 * row + i - 1,
        reads,
        writes,
        tryte: reads ? pins.value(`Q${i}`) : writes ? pins.value('BANK_D', 9 * i, 9) : null,
      };
    }),
    beam: devices && beamOf(devices),
    port: portFacts(pins, [['SELECT', 45]], devices, []),
  }),
  drive({ banks, beam, port }, wires) {
    banks.forEach(({ row, reads, writes, tryte }, i) => {
      wires.value(`place_${i}`, reads || writes ? row : null);
      wires.value(`data_${i}`, tryte);
    });
    wires.flag('reads', port.reads);
    wires.flag('takes', port.writes);
    if (port.port !== null) {
      wires.copy('register', 'REG');
    }
    if (port.writes) {
      wires.copy('written', 'D');
    }
    if (port.answers) {
      wires.copy('answer', 'D');
    }
    const video = port.devices?.video;
    if (!beam || !video) {
      return;
    }
    wires.value('mode', video.mode);
    wires.value('start', video.start);
    wires.value('cursor', video.cursor);
    wires.value('shape', video.shape);
    wires.value('new_colour', video.palette[video.paletteIndex + 13]!);
    wires.value('line', beam.line);
    wires.value('pause', beam.pause);
    if (!beam.seen) {
      wires.value('colour', 729 * beam.red + 27 * beam.green + beam.blue);
      return;
    }
    const colour = 729 * beam.red + 27 * beam.green + beam.blue;
    wires.value('dot', beam.x);
    wires.value('fetch', beam.offset);
    wires.value('colour', colour);
    if (video.mode === 1) {
      wires.value('seen', colour);
      return;
    }
    // The trytes under the beam are not sent to the browser: the wire has a level, but the page does not know it.
    wires.unknown('seen');
    wires.value('inside', beam.inside);
    wires.value('from_palette', colour);
    const number = video.mode === 0 ? 'letter' : 'pixel';
    if (beam.entry === null) {
      wires.unknown(number);
    } else {
      wires.value(number, beam.entry - 13);
    }
  },
  faces({ banks, beam, port }): Record<string, Face> {
    const video = port.devices?.video;
    const mode = video?.mode ?? 0;
    const seen = beam?.seen === true;
    const user = (at: Bank): string => (at.writes ? 'takes' : at.reads ? 'gives' : 'rests');
    const places = Object.fromEntries(
      banks.map((at, i): [string, Face] => {
        const open = (at.reads || at.writes) && at.row !== null;
        const here = seen && lower(beam.offset, 3) === i - 1 ? upper(beam.offset, 3) : null;
        return [
          `bank_${i}`,
          {
            kind: 'cells',
            reach: [0, 0],
            row: open ? share(upper(at.row!, LINES), LINES) : null,
            column: open ? share(lower(at.row!, LINES), LINES) : null,
            way: at.writes ? 'write' : at.reads ? 'read' : null,
            text: open ? `[${count(at.address, 9)}]` : 'processor rests',
            ...(here === null ? {} : { also: [share(upper(here, LINES), LINES), share(lower(here, LINES), LINES)] as [number, number] }),
          },
        ];
      }),
    );
    const step = (value: number | undefined): string => (value === undefined ? '?' : count(value, 3));
    return {
      processor_side: {
        kind: 'rows',
        rows: banks.flatMap((at, i): [string, string][] => [
          [`bank ${i}`, user(at)],
          ['address', at.reads || at.writes ? count(at.address, 9) : ''],
          ['tryte', at.reads || at.writes ? tryteText(at.tryte) : ''],
        ]),
      },
      ...places,
      beam_counter: {
        kind: 'rows',
        rows: [
          ['line of 525', count(beam?.line ?? null, 3)],
          ['dot', seen ? count(beam.x, 3) : 'none'],
          ['now', !beam ? '?' : seen ? 'draws' : beam.pause > 0 ? 'goes up' : 'goes left'],
        ],
      },
      address_former: {
        kind: 'rows',
        rows: [
          ['picture from', count(video?.start ?? null, 7)],
          ['this tryte', seen ? count(beam.offset, 7) : ''],
          ['address', seen ? count(CENTRE + beam.offset, 9) : 'none'],
        ],
      },
      registers: {
        kind: 'rows',
        rows: [
          ['42 border', count(video?.border ?? null, 3)],
          ['43 paldata', tryteText(video ? video.palette[video.paletteIndex + 13]! : null)],
          ['44 palindex', count(video?.paletteIndex ?? null, 3)],
          ['45 mode', video ? MODES[mode] : '?'],
          ['46 start', wordText(video?.start ?? null)],
          ['47 cursor', count(video?.cursor ?? null, 4)],
          ['48 shape', video ? ['hidden', 'line', 'block'][video.shape + 1]! : '?'],
          ['49 frame', port.devices ? wordText(Math.floor((port.devices.clock.milliseconds * 60) / 1000)) : '?'],
        ],
        ...(port.port === null ? {} : { mark: port.port - 42 }),
      },
      character_generator: {
        kind: 'rows',
        rows: [
          ['cell', seen && mode === 0 ? `${count(Math.floor(beam.y / TEXT.cellH), 2)}, ${count(Math.floor(beam.x / TEXT.cellW), 2)}` : ''],
          ['dot in it', seen && mode === 0 ? `${count(beam.y % TEXT.cellH, 2)}, ${count(beam.x % TEXT.cellW, 2)}` : ''],
          ['now', mode !== 0 ? 'rests' : seen ? 'draws' : 'waits'],
        ],
      },
      pixel_splitter: { kind: 'rows', rows: [['now', mode !== 2 ? 'rests' : seen ? `pixel ${beam.inside}` : 'waits']] },
      palette: { kind: 'colours', list: video?.palette ?? [], at: beam?.entry ?? null, text: mode === 1 ? 'rests' : beam?.entry == null ? '' : `colour ${count(beam.entry - 13, 3)}` },
      path_selector: { kind: 'rows', rows: [['', mode === 1 ? 'memory' : 'palette']] },
      bus_driver: { kind: 'driver', on: port.reads },
      port_decoder: {
        kind: 'rows',
        rows: [
          ['port', port.port === null ? 'none' : String(port.port)],
          ['now', port.port === null ? 'nothing' : port.writes ? 'takes a word' : port.answers ? 'answers' : port.reads ? 'will answer' : 'waits'],
        ],
      },
      red_output: { kind: 'rows', rows: [['level', step(beam?.red)]] },
      green_output: { kind: 'rows', rows: [['level', step(beam?.green)]] },
      blue_output: { kind: 'rows', rows: [['level', step(beam?.blue)]] },
      sync_generator: { kind: 'driver', on: beam !== null && beam.pause !== 0 },
    };
  },
};
