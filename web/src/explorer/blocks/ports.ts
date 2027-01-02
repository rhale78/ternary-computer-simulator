import { toTrits } from '../../design/number';
import type { DevicesBlock } from '../../net/protocol';
import { LEVEL_MINUS } from '../../net/protocol';
import { count, wordText } from './text';
import type { BlockPlan, Diagram, Face, NetPlan, Pins, Row, WirePlan, Writer } from './types';

/** What the data bus and the select lines ask of a chip with ports. The function of PortBehavior in ChipBehaviors.cs. */
export interface PortFacts {
  /** The port that the chip is asked for, or null while it is not selected. */
  port: number | null;
  /** Drives the data bus. */
  reads: boolean;
  /** The cycle in which the answer is taken from the registers. Before it the chip drives 0. */
  answers: boolean;
  /** Takes the word on the bus at the next clock edge. */
  writes: boolean;
  /** Levels of output pins that a block shows as a switch. */
  on: Record<string, boolean>;
  devices: DevicesBlock | null;
}

type Selects = readonly (readonly [pin: string, base: number])[];

export function portFacts(pins: Pins, selects: Selects, devices: DevicesBlock | null, outputs: readonly string[]): PortFacts {
  const chosen = selects.find(([pin]) => pins.on(pin));
  const register = pins.value('REG');
  const port = chosen && register !== null ? chosen[1] + register : null;
  const reads = chosen !== undefined && pins.on('RW');
  return {
    port,
    reads,
    answers: reads && pins.on('READY'),
    writes: chosen !== undefined && pins.level('RW') === LEVEL_MINUS && pins.on('READY'),
    on: Object.fromEntries(outputs.map((name) => [name, pins.on(name)])),
    devices,
  };
}

// -- The part that all of them share ----------------------------------------------------------------------------------

const [LEFT, WIDE] = [270, 220];
const [WRITTEN, ANSWER] = [80, 150];
/** Clock and reset come up from below to the last block of registers. */
const [CLOCK, RESET] = [430, 460];
/** Height of a block with so many rows. */
export const rowsHigh = (rows: number): number => 28 + 18.5 * rows;

interface Registers {
  name: string;
  title: string;
  about: string;
  base: number;
  /** Distance from the base port, name, and what a program would read there. */
  list: (readonly [register: number, name: string, value: (devices: DevicesBlock) => string])[];
  /** False when no register of the block can be written. */
  writes?: boolean;
  /** Pins towards the blocks on the right, by distance from the top. */
  pins?: Record<string, number>;
}

interface PortChip {
  cell: string;
  /** Width, when the usual one is not enough. */
  w?: number;
  note: string;
  selects: Selects;
  registers: Registers[];
  outputs: string[];
  ports: Diagram['ports'];
  nets?: Record<string, NetPlan>;
  blocks: Record<string, BlockPlan>;
  wires: WirePlan[];
  drive?(facts: PortFacts, devices: DevicesBlock, wires: Writer): void;
  faces(facts: PortFacts, devices: DevicesBlock | null): Record<string, Face>;
}

const NOW = (facts: PortFacts): string => (facts.port === null ? 'nothing' : facts.writes ? 'takes a word' : facts.answers ? 'answers' : facts.reads ? 'will answer' : 'waits');

function portChip(chip: PortChip): Diagram<PortFacts> {
  const { registers, selects } = chip;
  let top = 155;
  const tops = registers.map(({ list }) => {
    const y = top;
    top += rowsHigh(list.length) + 10;
    return y;
  });
  const last = registers.length - 1;
  const writers = registers.map((_, i) => i).filter((i) => registers[i]!.writes !== false);
  const lastWriter = writers.at(-1)!;
  const labels = registers.map(({ base, list }) => list.map(([register, name]) => `${base + register} ${name}`));
  const outside = 506 + 14 * registers.length + 8;
  const wires: WirePlan[] = [
    ['D', 'D', 'bus_driver.BUS'],
    ['REG', 'REG', 'port_decoder.REG'],
    ['RW', 'RW', 'port_decoder.RW'],
    ['READY', 'READY', 'port_decoder.READY'],
    ...selects.map(([pin]): WirePlan => [pin, pin, `port_decoder.${pin}`]),
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ['answer', `${registers[last]!.name}.OUT`, ANSWER, 'bus_driver.ANSWER'],
    ['written', 'bus_driver.WRITTEN', `${registers[lastWriter]!.name}.IN`],
    ['takes', 'port_decoder.TAKES', outside, `${registers[lastWriter]!.name}.TAKE`],
    ...registers.map(({ name }, i): WirePlan => [`register_${i}`, `port_decoder.REGISTER_${i}`, 506 + 14 * i, `${name}.REGISTER`]),
    ...registers.slice(0, last).map(({ name }, i): WirePlan => ['answer', `${name}.OUT`, [ANSWER, tops[i]! + 24]]),
    ...writers.slice(0, -1).flatMap((i): WirePlan[] => [
      ['written', [WRITTEN, tops[i]! + 44], `${registers[i]!.name}.IN`],
      ['takes', [outside, tops[i]! + 28], `${registers[i]!.name}.TAKE`],
    ]),
    ['CLK', 'CLK', `${registers[last]!.name}.CLK`],
    ['RST', 'RST', `${registers[last]!.name}.RST`],
    ...chip.wires,
  ];
  const blocks: Record<string, BlockPlan> = {
    bus_driver: {
      title: 'to and from the bus',
      about: 'Drives the data bus while the chip is read, and takes the word from the bus when it is written.',
      at: [30, 60, 170, 48],
      pins: { BUS: ['N', 85], ENABLE: ['E', 24], WRITTEN: ['S', WRITTEN - 30], ANSWER: ['S', ANSWER - 30] },
      both: ['BUS'],
    },
    port_decoder: {
      title: 'which register',
      about: 'Finds the register from the select line and the two trits of REG, and tells it to answer or to take a word when READY is plus.',
      at: [LEFT, 60, WIDE, 76],
      pins: {
        REG: ['N', 30],
        RW: ['N', 64],
        READY: ['N', 98],
        ...Object.fromEntries(selects.map(([pin], i) => [pin, ['N', 132 + 34 * i] as const])),
        READS: ['W', 24],
        TAKES: ['E', 14],
        ...Object.fromEntries(registers.map((_, i) => [`REGISTER_${i}`, ['E', 28 + 14 * (last - i)] as const])),
      } as BlockPlan['pins'],
    },
    ...Object.fromEntries(
      registers.map(({ name, title, about, list, writes, pins }, i): [string, BlockPlan] => [
        name,
        {
          title,
          about,
          at: [LEFT, tops[i]!, WIDE, rowsHigh(list.length)],
          pins: {
            REGISTER: ['E', 14],
            OUT: ['W', 24],
            ...(writes === false ? {} : { IN: ['W', 44], TAKE: ['E', 28] }),
            ...Object.fromEntries(Object.entries(pins ?? {}).map(([pin, y]) => [pin, ['E', y] as const])),
            ...(i === last ? { CLK: ['S', CLOCK - LEFT], RST: ['S', RESET - LEFT] } : {}),
          } as BlockPlan['pins'],
        },
      ]),
    ),
    ...chip.blocks,
  };
  return {
    cell: chip.cell,
    w: chip.w ?? 900,
    h: 643,
    source: 'The same circuit as blocks. The values are worked out from its pins and registers.',
    note: chip.note,
    ports: {
      D: ['N', 115],
      REG: ['N', LEFT + 30],
      RW: ['N', LEFT + 64],
      READY: ['N', LEFT + 98],
      ...Object.fromEntries(selects.map(([pin], i) => [pin, ['N', LEFT + 132 + 34 * i] as const])),
      CLK: ['S', CLOCK],
      RST: ['S', RESET],
      ...chip.ports,
    } as Diagram['ports'] & object,
    nets: {
      reads: { width: 1, role: 'control', about: 'Plus while the processor reads a port of this chip: the chip drives the data bus.' },
      takes: { width: 1, role: 'control', about: 'Plus in the last cycle of a write: the register takes the word at the next clock edge.' },
      answer: { width: 18, about: 'The word that the chosen register gives. It is 0 until READY is plus.' },
      written: { width: 18, about: 'The word from the bus on its way into the chosen register.' },
      ...Object.fromEntries(registers.map((_, i) => [`register_${i}`, { width: 2, role: 'address' as const, about: 'Which register of the block is meant. Nobody drives it while the block is not.' }])),
      ...chip.nets,
    },
    blocks,
    wires,
    derive: (pins, devices) => portFacts(pins, selects, devices, chip.outputs),
    drive(facts, levels) {
      levels.flag('reads', facts.reads);
      levels.flag('takes', facts.writes);
      if (facts.reads) {
        levels.copy('answer', 'D');
      }
      if (facts.writes) {
        levels.copy('written', 'D');
      }
      registers.forEach(({ base }, i) => {
        if (facts.port !== null && Math.abs(facts.port - base) <= 4) {
          levels.copy(`register_${i}`, 'REG');
        }
      });
      if (facts.devices) {
        chip.drive?.(facts, facts.devices, levels);
      }
    },
    faces(facts) {
      const { devices, port } = facts;
      const blockFaces = registers.map(({ name, base, list }, i): [string, Face] => {
        const mark = list.findIndex(([register]) => port === base + register);
        return [name, { kind: 'rows', rows: list.map(([, , value], row): Row => [labels[i]![row]!, devices ? value(devices) : '?']), ...(mark < 0 ? {} : { mark }) }];
      });
      const at = registers.findIndex(({ base }) => port !== null && Math.abs(port - base) <= 4);
      const named = at < 0 ? undefined : labels[at]![registers[at]!.list.findIndex(([register]) => port === registers[at]!.base + register)];
      return {
        port_decoder: { kind: 'rows', rows: [['port', port === null ? 'none' : (named ?? `${port} unused`)], ['now', NOW(facts)]] },
        bus_driver: { kind: 'driver', on: facts.reads },
        ...Object.fromEntries(blockFaces),
        ...chip.faces(facts, devices),
      };
    },
  };
}

const known = <T>(value: T | undefined, show: (value: T) => string): string => (value === undefined ? '?' : show(value));

// -- U12, the disk controller -------------------------------------------------------------------------------------------

const SECTOR = 729;
const BUSY = 1;
const STATUS: Record<number, string> = { 0: 'ready', 1: 'busy', [-1]: 'bad request', [-2]: 'no disk' };

const busyWith = ({ disk }: DevicesBlock, command: number): boolean => disk.status === BUSY && disk.command === command;

/** What the wires of the HOLD chain say about the chip. They tell nothing about the one cycle in which the drivers change. */
function busState(on: Record<string, boolean>, busy: boolean): string {
  if (on['HLDA_IN'] && !on['HLDA_OUT']) {
    return 'has the bus';
  }
  if (on['HOLD_IN']) {
    return 'lets others go first';
  }
  return on['HOLD_OUT'] ? 'asks for the bus' : busy ? 'waits its turn' : 'rests';
}

// 2026-12-26: until then all trytes moved in the last cycle, past the wires of the board.
export const DISK = portChip({
  cell: 'DiskController',
  w: 920,
  note: 'The checks of an order and the counters for burst and pause are not drawn.',
  selects: [['SELECT', 54]],
  outputs: ['IRQ', 'DROP', 'ACTIVE', 'HOLD_IN', 'HOLD_OUT', 'HLDA_IN', 'HLDA_OUT', 'LENT', 'HALTED'],
  ports: {
    DROP: ['N', 14],
    ACTIVE: ['N', 850],
    IRQ: ['S', 115],
    ...Object.fromEntries(['A', 'SIZE', 'HOLD_IN', 'HOLD_OUT', 'HLDA_IN', 'HLDA_OUT', 'LENT', 'HALTED'].map((pin, i) => [pin, ['S', 604 + 36 * i] as const])),
  },
  registers: [
    {
      name: 'registers',
      title: 'what a program asks for',
      about: 'A program writes these registers before a transfer. While the disk is busy, sector, address and count go on with the work.',
      base: 54,
      list: [
        [-1, 'size', ({ disk }) => wordText(disk.totalSectors)],
        [0, 'command', ({ disk }) => wordText(disk.command)],
        [1, 'sector', ({ disk }) => wordText(disk.sector)],
        [2, 'address', ({ disk }) => wordText(disk.address)],
        [3, 'count', ({ disk }) => wordText(disk.count)],
        [4, 'status', ({ disk }) => STATUS[disk.status] ?? wordText(disk.status)],
      ],
      pins: { COUNT: 60, SECTOR: 76, ADDRESS: 92 },
    },
  ],
  nets: {
    sector: { width: 18, about: 'The sector that is moving now.' },
    address: { width: 18, role: 'address', about: 'Where in the main memory the next three trytes go or come from. In a copy on the disk, the sector that is written next.' },
    sectors: { width: 18, about: 'How many sectors are left, the one that is moving included.' },
    from_disk: { width: 1, role: 'control', about: 'Plus while the disk is read: the trytes go from the drive into the main memory.' },
    to_disk: { width: 1, role: 'control', about: 'Plus while the disk is written: the trytes go from the main memory to the drive.' },
    over: { width: 1, role: 'control', about: 'Plus in the last cycle of a transfer, and when an order is refused.' },
  },
  blocks: {
    transfer_counter: {
      title: 'counts the trytes',
      about: 'After 81 cycles to prepare, a sector goes in nine bursts of 27 moves. After each one the processor has the bus for 81 cycles, unless it sleeps. A copy on the disk does not need the bus.',
      at: [590, 60, 280, rowsHigh(3) + 18],
      pins: { SECTORS: ['W', 30], OVER: ['W', 60], ACTIVE: ['N', 260] },
    },
    disk_drive: {
      title: 'one sector of 729 trytes',
      about: 'The disk with a buffer for one sector. The buffer gives or takes three trytes in each bus transaction.',
      at: [590, 220, 280, rowsHigh(2)],
      pins: { SECTOR: ['W', 40], OUT: ['S', 100], IN: ['S', 180] },
    },
    bus_master: {
      title: 'borrows the bus',
      about: 'Asks with HOLD and gets the answer with HLDA. Then it drives address, direction and size itself, like the processor does.',
      at: [590, 380, 280, rowsHigh(2) + 24],
      pins: {
        ADDRESS: ['W', 40], IN: ['N', 100], OUT: ['N', 180], RW: ['E', 24], DATA: ['E', 54],
        ...Object.fromEntries(['A', 'SIZE', 'HOLD_IN', 'HOLD_OUT', 'HLDA_IN', 'HLDA_OUT', 'LENT', 'HALTED'].map((pin, i) => [pin, ['S', 14 + 36 * i] as const])),
      },
      both: ['RW', 'DATA'],
    },
    finish: {
      title: 'interrupt, old copies',
      about: 'Pulses the interrupt line when a transfer is over. DROP is plus whenever the main memory changes: the caches then drop their copies of these trytes.',
      at: [30, 470, 220, 48],
      pins: { OVER: ['E', 30], IRQ: ['S', 85], DROP: ['W', 24] },
    },
  },
  wires: [
    ['sectors', 'registers.COUNT', 546, 'transfer_counter.SECTORS'],
    ['sector', 'registers.SECTOR', 574, 'disk_drive.SECTOR'],
    ['address', 'registers.ADDRESS', 560, 'bus_master.ADDRESS'],
    ['from_disk', 'disk_drive.OUT', 'bus_master.IN'],
    ['to_disk', 'bus_master.OUT', 'disk_drive.IN'],
    ['over', 'transfer_counter.OVER', 582, 'finish.OVER'],
    ['D', [115, 26], 900, 'bus_master.DATA'],
    ['RW', [334, 40], 884, 'bus_master.RW'],
    ['IRQ', 'finish.IRQ', 'IRQ'],
    ['DROP', 'finish.DROP', 14, 'DROP'],
    ['ACTIVE', 'transfer_counter.ACTIVE', 'ACTIVE'],
    ...['A', 'SIZE', 'HOLD_OUT', 'HLDA_OUT'].map((pin): WirePlan => [pin, `bus_master.${pin}`, pin]),
    ...['HOLD_IN', 'HLDA_IN', 'LENT', 'HALTED'].map((pin): WirePlan => [pin, pin, `bus_master.${pin}`]),
  ],
  drive(facts, devices, wires) {
    const { disk } = devices;
    wires.value('sector', disk.sector);
    wires.value('address', disk.address);
    wires.value('sectors', disk.count);
    wires.flag('from_disk', busyWith(devices, 1));
    wires.flag('to_disk', busyWith(devices, 2));
    wires.flag('over', facts.on['IRQ']!);
  },
  faces({ on }, devices) {
    const disk = devices?.disk;
    const busy = disk?.status === BUSY;
    const left = busy ? disk.trytesLeft : 0;
    return {
      disk_drive: { kind: 'rows', rows: [['sector', known(disk, (d) => wordText(d.sector))], ['last sector', known(disk, (d) => (d.count > 0 ? wordText(d.sector + d.count - 1) : 'none'))]] },
      bus_master: { kind: 'rows', rows: [['now', !devices ? '?' : busyWith(devices, 3) ? 'does not need the bus' : busState(on, busy)], ['processor', on['HALTED'] ? 'sleeps' : on['LENT'] ? 'has lent the bus' : 'has the bus']] },
      transfer_counter: {
        kind: 'rows',
        rows: [
          ['now', known(devices ?? undefined, (d) => (busyWith(d, 1) ? 'reads the disk' : busyWith(d, 2) ? 'writes the disk' : busyWith(d, 3) ? 'copies on the disk' : 'rests'))],
          ['trytes left', known(disk, () => wordText(left))],
          ['sectors left', known(disk, (d) => (busy ? wordText(d.count) : wordText(0)))],
        ],
        share: left > 0 ? (SECTOR - 1 - ((left - 1) % SECTOR)) / SECTOR : 0,
      },
      finish: { kind: 'driver', on: on['IRQ']! || on['DROP']! },
    };
  },
});

// -- U11, keyboard and mouse --------------------------------------------------------------------------------------------

const TRYTE = 19683;
const RELEASED = 6561;
const PLACES = [[2187, 'alt'], [729, 'ctrl'], [243, 'shift']] as const;

/** Takes an event word apart: low tryte the character, high tryte key + 243 shift + 729 ctrl + 2187 alt + 6561 released. */
function eventOf(word: number): { character: string; key: string; held: string; released: boolean } {
  const character = word - TRYTE * Math.round(word / TRYTE);
  let rest = Math.round((word - character) / TRYTE);
  const take = (weight: number): boolean => {
    const has = rest > weight / 2;
    rest -= has ? weight : 0;
    return has;
  };
  const released = take(RELEASED);
  const held = PLACES.filter(([weight]) => take(weight)).map(([, name]) => name).reverse();
  return { character: character > 32 ? String.fromCodePoint(character) : character === 32 ? 'space' : 'none', key: String(rest), held: held.length > 0 ? held.join(' ') : 'nothing', released };
}

const HELD = [[1, 'shift'], [3, 'ctrl'], [9, 'alt']] as const;
const BUTTONS = [[1, 'left'], [3, 'right'], [9, 'middle']] as const;
/** The names of the trits that are plus. */
const namesOf = (value: number, places: readonly (readonly [number, string])[], none: string): string =>
  places.filter(([weight]) => Math.round(value / weight) % 3 !== 0).map(([, name]) => name).join(' ') || none;

/** Registers whose reading changes the device. */
const CLEARS = [27, 39, 40];

export const INPUT = portChip({
  cell: 'InputController',
  note: 'The keys and the mouse themselves are a part without gates. One event comes in at each clock edge.',
  selects: [['SEL_KEYBOARD', 27], ['SEL_MOUSE', 36]],
  outputs: ['IRQ_KEYBOARD', 'IRQ_MOUSE'],
  ports: { IRQ_KEYBOARD: ['S', 655], IRQ_MOUSE: ['S', 805] },
  registers: [
    {
      name: 'keyboard_registers',
      title: 'queue of key events',
      about: 'Key presses and releases wait here in a queue until a program reads them.',
      base: 27,
      writes: false,
      list: [
        [0, 'data', ({ keyboard }) => wordText(keyboard.next)],
        [1, 'status', ({ keyboard }) => wordText(keyboard.waiting)],
        [2, 'mods', ({ keyboard }) => namesOf(keyboard.modifiers, HELD, 'nothing')],
      ],
      pins: { EVENT: 44, WAITING: 60 },
    },
    {
      name: 'mouse_registers',
      title: 'place and counters',
      about: 'Where the mouse is, and what has happened since a program looked last.',
      base: 36,
      list: [
        [-2, 'py', ({ mouse }) => wordText(mouse.y)],
        [-1, 'px', ({ mouse }) => wordText(mouse.x)],
        [0, 'column', ({ mouse }) => wordText(mouse.column)],
        [1, 'row', ({ mouse }) => wordText(mouse.row)],
        [2, 'buttons', ({ mouse }) => namesOf(mouse.buttons, BUTTONS, 'none')],
        [3, 'wheel', ({ mouse }) => wordText(mouse.wheel)],
        [4, 'events', ({ mouse }) => wordText(mouse.events)],
      ],
      pins: { EVENTS: 60 },
    },
  ],
  nets: {
    event: { width: 18, about: 'The oldest event in the queue. Reading DATA takes it out.' },
    waiting: { width: 9, about: 'How many key events wait.' },
    events: { width: 9, about: 'How often the mouse moved or was clicked since a program read this.' },
  },
  blocks: {
    next_event: {
      title: 'the oldest event',
      about: 'What the oldest event in the queue says: the character, the key, and the keys that were held with it.',
      at: [590, 60, 280, rowsHigh(4)],
      pins: { WORD: ['W', 40] },
    },
    read_clears: {
      title: 'what a read changes',
      about: 'These three registers change when a program reads them. All others can be read as often as one likes.',
      at: [590, 200, 280, rowsHigh(3)],
      pins: {},
    },
    keyboard_request: {
      title: 'keys wait',
      about: 'Holds the interrupt line of the keyboard at plus as long as events wait.',
      at: [590, 330, 130, 48],
      pins: { WAITING: ['W', 24], IRQ: ['S', 65] },
    },
    mouse_request: {
      title: 'mouse moved',
      about: 'Holds the interrupt line of the mouse at plus until a program has read EVENTS.',
      at: [740, 330, 130, 48],
      pins: { EVENTS: ['S', 30], IRQ: ['S', 65] },
    },
  },
  wires: [
    ['event', 'keyboard_registers.EVENT', 560, 'next_event.WORD'],
    ['waiting', 'keyboard_registers.WAITING', 574, 'keyboard_request.WAITING'],
    ['events', 'mouse_registers.EVENTS', 560, 440, 'mouse_request.EVENTS'],
    ['IRQ_KEYBOARD', 'keyboard_request.IRQ', 'IRQ_KEYBOARD'],
    ['IRQ_MOUSE', 'mouse_request.IRQ', 'IRQ_MOUSE'],
  ],
  drive(_facts, { keyboard, mouse }, wires) {
    wires.value('event', keyboard.next);
    wires.value('waiting', keyboard.waiting);
    wires.value('events', mouse.events);
  },
  faces({ answers, port, on }, devices) {
    const event = devices && devices.keyboard.waiting > 0 ? eventOf(devices.keyboard.next) : null;
    const mark = answers ? CLEARS.indexOf(port!) : -1;
    return {
      next_event: {
        kind: 'rows',
        rows: [
          ['character', event?.character ?? 'none'],
          ['key', event?.key ?? 'none'],
          ['with', event?.held ?? 'nothing'],
          ['was', event ? (event.released ? 'released' : 'pressed') : 'nothing'],
        ],
      },
      read_clears: { kind: 'rows', rows: [['27 data', 'takes the event out'], ['39 wheel', 'back to 0'], ['40 events', 'back to 0']], ...(mark < 0 ? {} : { mark }) },
      keyboard_request: { kind: 'driver', on: on['IRQ_KEYBOARD']! },
      mouse_request: { kind: 'driver', on: on['IRQ_MOUSE']! },
    };
  },
});

// -- U14, sound and power -----------------------------------------------------------------------------------------------

const WAVES: Record<string, string> = { '-1': 'square', '0': 'triangle', '1': 'noise' };
const POWER = ['stays on', 'off was asked for', 'reset was asked for'];

const SIDES: Record<string, string> = { '-1': 'left', '0': 'both', '1': 'right' };

/** The steps of the volume that are still to come, the next one first. */
function stepsOf(envelope: number | undefined): string {
  const steps = toTrits(envelope ?? 0, 18).slice(2).reverse().map((trit) => (trit > 0 ? '+' : trit < 0 ? '-' : '0')).join('').replace(/0+$/, '');
  return envelope === undefined ? '?' : steps || 'none';
}

const voiceOf = ({ sound }: DevicesBlock): DevicesBlock['sound']['voices'][number] | undefined => sound.voices[sound.voice + 1];

export const SYSTEM = portChip({
  cell: 'SystemPort',
  note: 'You hear the sound that your browser makes from these registers. The pins LEFT and RIGHT have the sound that the gates make.',
  selects: [['SEL_SOUND', 81], ['SEL_SYSTEM', 99]],
  outputs: [],
  ports: { LEFT: ['S', 700], RIGHT: ['S', 760] },
  registers: [
    {
      name: 'sound_registers',
      title: 'one voice at a time',
      about: 'VOICE chooses one of three voices. The other five registers belong to that voice.',
      base: 81,
      list: [
        [-1, 'envelope', (devices) => stepsOf(voiceOf(devices)?.envelope)],
        [0, 'voice', ({ sound }) => wordText(sound.voice)],
        [1, 'frequency', (devices) => wordText(voiceOf(devices)?.frequency ?? null)],
        [2, 'volume', (devices) => wordText(voiceOf(devices)?.volume ?? null)],
        [3, 'wave', (devices) => WAVES[String(voiceOf(devices)?.wave)] ?? '?'],
        [4, 'side', (devices) => SIDES[String(voiceOf(devices)?.side)] ?? '?'],
      ],
      pins: { FREQUENCY: 60 },
    },
    {
      name: 'system_registers',
      title: 'power, random numbers, messages',
      about: 'Registers for the machine as a whole.',
      base: 99,
      list: [
        [-2, 'secret', () => 'never shown'],
        [-1, 'event', () => 'write only'],
        [0, 'debug', () => 'write only'],
        [1, 'post', ({ system }) => wordText(system.postCode)],
        [2, 'random', () => 'new each time'],
        [3, 'power', () => 'write only'],
        [4, 'clock kHz', ({ system }) => wordText(system.clockKilohertz)],
      ],
      pins: { RANDOM: 60, POWER: 76 },
    },
  ],
  nets: {
    frequency: { width: 18, about: 'Hertz of the chosen voice. 0 is silence.' },
    sound: { width: 1, about: 'The voices of the left side together, as plus, 0 and minus in a quick change. Their average is the sound. The right side has a wire like this one.' },
    random: { width: 18, about: 'The random word that was handed out last.' },
    power: { width: 2, role: 'control', about: '1 switches the machine off, 2 starts it again.' },
  },
  blocks: {
    three_voices: {
      title: 'frequency, volume, wave',
      about: 'Three oscillators of gates sound at the same time. In each a number goes round, and the faster it goes, the higher is the tone.',
      at: [590, 60, 280, rowsHigh(3)],
      pins: { FREQUENCY: ['W', 50], SOUND: ['E', 40] },
    },
    speaker_amplifier: {
      title: 'to the speakers',
      about: 'Leads the sound out of the chip, on one wire for each side. Nothing is connected to them, because your browser plays the sound.',
      at: [640, 570, 180, 44],
      pins: { SOUND: ['E', 22], LEFT: ['S', 60], RIGHT: ['S', 120] },
    },
    random_source: {
      title: 'the last word',
      about: 'Gives another random word at every read. It comes from the real computer, because gates cannot make true chance.',
      at: [590, 250, 270, rowsHigh(1)],
      pins: { WORD: ['W', 24] },
    },
    power_switch: {
      title: 'off and reset',
      about: 'Switches the machine off or starts it again when a program asks for it.',
      at: [590, 380, 270, rowsHigh(1)],
      pins: { POWER: ['W', 24] },
    },
  },
  wires: [
    ['frequency', 'sound_registers.FREQUENCY', 574, 'three_voices.FREQUENCY'],
    ['sound', 'three_voices.SOUND', 884, 'speaker_amplifier.SOUND'],
    ['random', 'random_source.WORD', 558, 'system_registers.RANDOM'],
    ['power', 'system_registers.POWER', 582, 'power_switch.POWER'],
    ['LEFT', 'speaker_amplifier.LEFT', 'LEFT'],
    ['RIGHT', 'speaker_amplifier.RIGHT', 'RIGHT'],
  ],
  drive(_facts, devices, wires) {
    wires.value('frequency', voiceOf(devices)?.frequency ?? null);
    wires.copy('sound', 'LEFT');
    wires.value('random', devices.system.random);
    wires.value('power', devices.system.power);
  },
  faces: (_facts, devices) => ({
    three_voices: {
      kind: 'rows',
      rows: [-1, 0, 1].map((voice): Row => {
        const state = devices?.sound.voices[voice + 1];
        return [`voice ${voice}`, state ? `${count(state.frequency, 6)} Hz ${count(state.volume, 2)} ${WAVES[String(state.wave)]!.padEnd(8)}` : '?'];
      }),
      ...(devices ? { mark: devices.sound.voice + 1 } : {}),
    },
    random_source: { kind: 'rows', rows: [['last word', known(devices?.system, (s) => wordText(s.random))]] },
    power_switch: { kind: 'rows', rows: [['now', known(devices?.system, (s) => POWER[s.power] ?? '?')]] },
  }),
});
