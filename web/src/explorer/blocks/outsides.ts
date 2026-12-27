import { LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { count, wordText } from './text';
import type { Diagram, Pins, Row } from './types';

/**
 * The parts of U11, U12, U14 and of the header J10 that are not made of gates: the disk, the keys and the mouse, a long queue, the way to the real computer,
 * and the switches of the user. Around each of them everything is gates.
 */

const yesNo = (is: boolean): string => (is ? 'yes' : 'no');

export interface PlatterFacts {
  sector: number | null;
  size: number | null;
  row: number | null;
  loads: boolean;
  stores: boolean;
  writes: boolean;
  present: boolean;
  failed: boolean;
}

export const DISK_PLATTER: Diagram<PlatterFacts> = {
  cell: 'DiskPlatter',
  w: 780,
  h: 405,
  note: 'A real disk turns and has to wait for its sector. This one gives a whole sector at one clock edge.',
  nets: {
    whole_sector: { width: 9, about: 'A whole sector of 729 trytes. It moves at one clock edge, so the page never sees a single tryte.' },
  },
  blocks: {
    disk_file: {
      title: 'sectors of 729 trytes',
      about: 'The disk, a file on your own computer. LOAD fetches a sector from it, and STORE puts one back.',
      at: [130, 50, 410, 100],
      pins: { SECTOR: ['W', 51.25], LOAD: ['N', 65], STORE: ['N', 260], DATA: ['S', 170], PRESENT: ['E', 50], SIZE: ['E', 68], FAILED: ['E', 86] },
      both: ['DATA'],
    },
    sector_buffer: {
      title: '243 rows of three trytes',
      about: 'Holds one sector. The controller reads or writes one row of it in each bus transaction.',
      at: [130, 185, 500, 160],
      pins: { ROW: ['W', 17.5], D: ['W', 118.75], WRITE: ['N', 455], DATA: ['N', 170], Q: ['N', 480] },
      both: ['DATA'],
    },
  },
  wires: [
    ['SECTOR', 'SECTOR', 'disk_file.SECTOR'],
    ['LOAD', 'LOAD', 'disk_file.LOAD'],
    ['STORE', 'STORE', 'disk_file.STORE'],
    ['whole_sector', 'disk_file.DATA', 'sector_buffer.DATA'],
    ['ROW', 'ROW', 'sector_buffer.ROW'],
    ['D', 'D', 'sector_buffer.D'],
    ['WRITE', 'WRITE', 'sector_buffer.WRITE'],
    ['Q', 'sector_buffer.Q', 81, 'Q'],
    ['PRESENT', 'disk_file.PRESENT', 740, 'PRESENT'],
    ['SIZE', 'disk_file.SIZE', 720, 'SIZE'],
    ['FAILED', 'disk_file.FAILED', 700, 'FAILED'],
  ],
  derive: (pins) => ({
    sector: pins.value('SECTOR'),
    size: pins.value('SIZE'),
    row: pins.value('ROW'),
    loads: pins.on('LOAD'),
    stores: pins.on('STORE'),
    writes: pins.on('WRITE'),
    present: pins.on('PRESENT'),
    failed: pins.on('FAILED'),
  }),
  drive({ loads, stores }, wires) {
    if (loads || stores) {
      wires.unknown('whole_sector');
    }
  },
  faces: ({ sector, size, row, loads, stores, writes, present, failed }) => ({
    disk_file: {
      kind: 'rows',
      rows: [
        ['sector', wordText(sector)],
        ['now', !present ? 'no disk' : failed ? 'does not work' : loads ? 'gives a sector' : stores ? 'takes a sector' : 'rests'],
        ['sectors in all', wordText(size)],
      ],
    },
    sector_buffer: { kind: 'rows', rows: [['row', count(row, 4)], ['next clock', writes ? 'takes a row' : 'keeps all rows']] },
  }),
};

export interface DeskFacts {
  key: boolean;
  word: number | null;
  moved: boolean;
  placed: boolean;
  column: number | null;
  line: number | null;
}

/** Pins at equal distances, as the box of a part has them. */
const step = (length: number, pins: number, i: number): number => (length / (pins + 1)) * i;

const MOUSE_PINS = ['MOVED', 'PLACED', 'COLUMN', 'LINE', 'PX', 'PY', 'BUTTONS', 'WHEEL'];
const onDesk = (i: number): number => step(688, 11, i);

export const KEYS_AND_MOUSE: Diagram<DeskFacts> = {
  cell: 'KeysAndMouse',
  w: 528,
  h: 688,
  note: 'Behind this part the simulated machine ends. The page sends what you do with your own keyboard and mouse.',
  nets: {},
  blocks: {
    keyboard: {
      title: 'hands in one key after the other',
      about: 'Keys that you press or release wait here. In each clock cycle at most one of them goes to the queue of the chip.',
      at: [80, 30, 380, 160],
      pins: { CLK: ['W', 90], KEY: ['E', onDesk(1) - 30], WORD: ['E', onDesk(2) - 30], MODS: ['E', onDesk(3) - 30] },
    },
    mouse: {
      title: 'tells where it is and what it did',
      about: 'Hands in one movement, click or turn of the wheel in a clock cycle. PLACED alone tells of a new place without an event, after a change of the video mode.',
      at: [80, 205, 380, 445],
      pins: { CLK: ['S', 184], ...Object.fromEntries(MOUSE_PINS.map((pin, i) => [pin, ['E', onDesk(i + 4) - 205] as const])) },
    },
  },
  wires: [
    ['CLK', 'CLK', 'mouse.CLK'],
    ['CLK', [264, 670], 40, 'keyboard.CLK'],
    ...['KEY', 'WORD', 'MODS'].map((pin): [string, string, string] => [pin, `keyboard.${pin}`, pin]),
    ...MOUSE_PINS.map((pin): [string, string, string] => [pin, `mouse.${pin}`, pin]),
  ],
  derive: (pins) => ({
    key: pins.on('KEY'),
    word: pins.value('WORD'),
    moved: pins.on('MOVED'),
    placed: pins.on('PLACED'),
    column: pins.value('COLUMN'),
    line: pins.value('LINE'),
  }),
  drive: () => undefined,
  faces: ({ key, word, moved, placed, column, line }) => ({
    keyboard: { kind: 'rows', rows: [['now', key ? 'hands in a key' : 'silence'], ['event word', wordText(key ? word : 0)]] },
    mouse: { kind: 'rows', rows: [['now', moved ? 'hands in an event' : placed ? 'tells its place' : 'lies still'], ['column', count(column, 4)], ['line', count(line, 4)]] },
  }),
};

export interface QueueFacts {
  fill: number | null;
  take: number | null;
  writes: boolean;
  reads: boolean;
  oldest: number | null;
}

const place = (value: number | null): string => count(value, 5);

export const KEY_MEMORY: Diagram<QueueFacts> = {
  cell: 'KeyMemory',
  w: 696,
  h: 272,
  note: 'A memory of 4,374 trits. The simulation keeps them as numbers and not as cells.',
  nets: {},
  blocks: {
    key_events: {
      title: 'room for 243 events',
      about: 'FILL says where the next event goes, and TAKE where the oldest one lies. Both pointers are made of gates and stand outside this part.',
      at: [140, 48, 416, 176],
      pins: { FILL: ['W', 20], D: ['W', 88], TAKE: ['W', 156], WRITE: ['N', step(696, 2, 1) - 140], READ: ['N', step(696, 2, 2) - 140], Q: ['E', 88] },
    },
  },
  wires: ['FILL', 'D', 'TAKE', 'WRITE', 'READ'].map((pin): [string, string, string] => [pin, pin, `key_events.${pin}`]).concat([['Q', 'key_events.Q', 'Q']]),
  derive: (pins) => ({ fill: pins.value('FILL'), take: pins.value('TAKE'), writes: pins.on('WRITE'), reads: pins.on('READ'), oldest: pins.value('Q') }),
  drive: () => undefined,
  faces: ({ fill, take, writes, reads, oldest }) => ({
    key_events: {
      kind: 'rows',
      rows: [
        ['next free place', place(fill)],
        ['oldest at place', place(take)],
        ['the oldest event', wordText(oldest)],
        ['next clock', writes ? 'takes an event in' : reads ? 'lets the oldest go' : 'keeps all'],
      ],
    },
  }),
};

export interface OutsideFacts {
  register: number | null;
  sound: boolean;
  system: boolean;
  random: boolean;
  secret: boolean;
  ready: boolean;
  number: number | null;
  speed: number | null;
}

const above = (i: number): number => step(1008, 5, i);

export const SYSTEM_OUTSIDE: Diagram<OutsideFacts> = {
  cell: 'SystemOutside',
  w: 1008,
  h: 384,
  note: 'Behind this part the simulated machine ends. Gates follow fixed rules, so true chance has to come from outside.',
  nets: {},
  blocks: {
    listener: {
      title: 'hears what is written',
      about: 'Tells the server of every write to this chip: text for the log, progress codes, the power switch, and the registers from which your browser makes the sound.',
      at: [100, 60, 290, 250],
      pins: { REG: ['W', 68], D: ['W', 196], WRITES_SOUND: ['N', above(1) - 100], WRITES_SYSTEM: ['N', above(2) - 100] },
    },
    random_numbers: {
      title: 'random numbers',
      about: 'RANDOM asks for the next number of a row that can be repeated. SECRET asks for one that nobody can guess. READY tells when it counts.',
      at: [450, 60, 440, 120],
      pins: { RANDOM: ['N', above(3) - 450], SECRET: ['N', above(4) - 450], READY: ['N', above(5) - 450], NUMBER: ['E', 68] },
    },
    clock_setting: {
      title: 'the speed that you chose',
      about: 'The number on the clock slider of the page. The chip cannot measure it, because it has no other clock to compare with.',
      at: [450, 214, 440, 96],
      pins: { SPEED: ['E', 42] },
    },
  },
  wires: [
    ...['REG', 'D', 'WRITES_SOUND', 'WRITES_SYSTEM'].map((pin): [string, string, string] => [pin, pin, `listener.${pin}`]),
    ...['RANDOM', 'SECRET', 'READY'].map((pin): [string, string, string] => [pin, pin, `random_numbers.${pin}`]),
    ['NUMBER', 'random_numbers.NUMBER', 'NUMBER'],
    ['SPEED', 'clock_setting.SPEED', 'SPEED'],
  ],
  derive: (pins) => ({
    register: pins.value('REG'),
    sound: pins.on('WRITES_SOUND'),
    system: pins.on('WRITES_SYSTEM'),
    random: pins.on('RANDOM'),
    secret: pins.on('SECRET'),
    ready: pins.on('READY'),
    number: pins.value('NUMBER'),
    speed: pins.value('SPEED'),
  }),
  drive: () => undefined,
  faces: ({ register, sound, system, random, secret, ready, number, speed }) => ({
    listener: { kind: 'rows', rows: [['now', sound ? 'hears a sound' : system ? 'hears a word' : 'silence'], ['register', sound || system ? count(register, 2) : 'none']] },
    random_numbers: {
      kind: 'rows',
      rows: [
        ['asked for', random ? 'a random number' : secret ? 'a secret number' : 'nothing'],
        // A secret is meant for one program only, so the drawing keeps it to itself like the registers of the chip do.
        ['answer', secret ? 'not shown here' : random && ready ? wordText(number) : 'none'],
      ],
    },
    clock_setting: { kind: 'rows', rows: [['kilohertz', wordText(speed)]] },
  }),
};

type Side = readonly [level: string, plugged: string, width: number];
const SIDES: Record<string, Side> = { switches_a: ['LEVEL_A', 'PLUGGED_A', 9], switches_b: ['LEVEL_B', 'PLUGGED_B', 9], counter_inputs: ['LEVEL_IN', 'PLUGGED_IN', 3] };
const SIGNS: Record<number, string> = { [LEVEL_MINUS]: '-', [LEVEL_ZERO]: '0', [LEVEL_PLUS]: '+' };

/** The levels of a group of pins, the highest first. A dot is a pin to which nothing is connected. */
function levelsText(pins: Pins, [level, plugged, width]: Side): string {
  return Array.from({ length: width }, (_, i) => width - 1 - i)
    .map((i) => (pins.level(plugged, i) === LEVEL_PLUS ? (SIGNS[pins.level(level, i)] ?? '?') : '.'))
    .join('');
}

const onBench = (i: number): number => step(428, 6, i);

export interface BenchFacts {
  sides: Record<string, string>;
  lamps: string;
}

/** The part at the header J10 that stands for what you plug in there. */
export const PIN_SWITCHES: Diagram<BenchFacts> = {
  cell: 'PinSwitches',
  w: 720,
  h: 428,
  note: 'Behind this part the simulated machine ends. You set the switches on the page, and they have no resistance or delay.',
  nets: {},
  blocks: {
    lamps: {
      title: 'three lamps',
      about: 'They show what the three outputs of the counter chip put on the header.',
      at: [50, 174, 170, 80],
      pins: { SEEN: ['W', 40] },
    },
    ...Object.fromEntries(
      (
        [
          ['switches_a', 'nine switches at port A', 'Each switch puts minus, 0 or plus on a pin of port A, or is not plugged in at all.'],
          ['switches_b', 'nine switches at port B', 'Each switch puts minus, 0 or plus on a pin of port B, or is not plugged in at all.'],
          ['counter_inputs', 'three switches at the counters', 'They lead to the inputs of the counter chip, which can count how often they change.'],
        ] as const
      ).map(([name, title, about], i) => {
        const [level, plugged] = SIDES[name]!;
        const top = onBench(2 * i + 1) - 24;
        return [name, { title, about, at: [270, top, 340, 108], pins: { [level]: ['E', 24], [plugged]: ['E', onBench(2 * i + 2) - top] } }] as const;
      }),
    ),
  } as Diagram['blocks'],
  wires: [
    ['SEEN', 'SEEN', 'lamps.SEEN'],
    ...Object.entries(SIDES).flatMap(([name, [level, plugged]]): [string, string, string][] => [[level, `${name}.${level}`, level], [plugged, `${name}.${plugged}`, plugged]]),
  ],
  derive: (pins) => ({
    sides: Object.fromEntries(Object.entries(SIDES).map(([name, side]) => [name, levelsText(pins, side)])),
    lamps: [2, 1, 0].map((i) => SIGNS[pins.level('SEEN', i)] ?? '?').join(''),
  }),
  drive: () => undefined,
  faces: ({ sides, lamps }) => ({
    lamps: { kind: 'rows', rows: [['levels', lamps]] },
    ...Object.fromEntries(
      Object.entries(sides).map(([name, levels]) => [
        name,
        { kind: 'rows', rows: [['levels', levels], ['plugged in', yesNo(/[^.]/.test(levels))]] as Row[] },
      ]),
    ),
  }) as Record<string, { kind: 'rows'; rows: Row[] }>,
};
