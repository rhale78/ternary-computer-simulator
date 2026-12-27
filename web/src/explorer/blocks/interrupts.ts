import { LEVEL_MINUS } from '../../net/protocol';
import { rowsHigh } from './ports';
import { count } from './text';
import type { Diagram, Pins } from './types';

/** Who is at which line of U9 and of U24, by the wiring of the board (docs/spec/02-machine.md). */
const FIRST = ['timer', 'keyboard', 'disk', 'mouse', 'host', 'serial', 'network', 'counters', 'pins'];
const SECOND = ['alarm', 'mover', 'math', 'free', 'free', 'free', 'free', 'free', 'free'];
const LINES = FIRST.length;
const REGISTERS = ['PENDING', 'ENABLE', 'CURRENT'];

export interface InterruptFacts {
  /** This is U24, the chip behind the other one. */
  second: boolean;
  /** For each line: a request is latched. */
  waits: boolean[];
  enabled: boolean[];
  active: boolean[];
  /** The most urgent line of this chip, counted from 0 in the chip, or null while none is active. */
  wins: number | null;
  /** The chip behind this one asks, and no line of this chip is before it. */
  passes: boolean;
  /** The two trits that the priority encoder gives, also when they mean nothing. */
  line: number | null;
  /** The vector of the chip's own line. */
  vector: number | null;
  /** 0 to 2 while one of the registers is read or written. */
  register: number | null;
  reads: boolean;
  writes: boolean;
}

const each = <T>(what: (line: number) => T): T[] => FIRST.map((_, line) => what(line));

function registerOf(pins: Pins, way: 'READ' | 'WRITE'): number | null {
  const at = REGISTERS.findIndex((_, i) => pins.on(`access.${way}${i}`));
  return at < 0 ? null : at;
}

/** A second view of U9 and U24. Its values are nets of the circuit. */
export const INTERRUPTS: Diagram<InterruptFacts> = {
  cell: 'InterruptController',
  w: 900,
  h: 560,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  note: '',
  ports: {
    IRQ: ['N', 80], VEC: ['N', 170], D: ['N', 385], REG: ['N', 570], RW: ['N', 604], READY: ['N', 638], SELECT: ['N', 672], CLK: ['N', 800], RST: ['N', 840],
    LINE: ['S', 450], IRQ_IN: ['W', 70], VEC_IN: ['W', 90], SECOND: ['W', 196],
  },
  nets: {
    any: { width: 1, role: 'control', about: 'Plus when a line of this chip is active.' },
    own_vector: { width: 4, about: 'The vector number of the first active line of this chip.' },
    active: { width: 9, role: 'control', about: 'One trit for each line: plus when its request waits and the line is enabled.' },
    line: { width: 2, role: 'control', about: 'The number of the first active line, counted from -4 to 4. It means nothing while IRQ is not plus.' },
    answer: { width: 9, about: 'What the chosen register gives while the processor reads one.' },
    written: { width: 9, about: 'The tryte from the bus on its way to the latches or the switches.' },
    reads: { width: 1, role: 'control', about: 'Plus while the processor reads a register: the chip drives the data bus.' },
    takes: { width: 1, role: 'control', about: 'Plus in the last cycle of a write: the latches or the switches take over the tryte.' },
    register: { width: 2, role: 'address', about: 'Which register is meant.' },
  },
  blocks: {
    vector_encoder: {
      title: 'number of the vector',
      about: 'Makes the vector number from the line: -10 less the line. The second chip counts its lines from 9, so its vectors begin at -19. A program can also read the line itself in CURRENT.',
      at: [120, 163, 150, rowsHigh(2) + 4],
      pins: { VECTOR: ['N', 50], SECOND: ['W', 33], LINE: ['S', 50], CURRENT: ['E', 33] },
    },
    own_or_behind: {
      title: 'own or behind',
      about: 'Two chips stand in a row. A line of this one goes first; only when none is active does the chip pass on what the one behind it says. Behind U24 is nothing.',
      at: [60, 50, 200, rowsHigh(1) + 4],
      pins: { IRQ: ['N', 20], VEC: ['N', 110], IRQ_IN: ['W', 20], VEC_IN: ['W', 40], ANY: ['S', 20], VECTOR: ['S', 110] },
    },
    priority_encoder: {
      title: 'the first of nine',
      about: 'Looks for the lowest line that is active. That one is the most urgent.',
      at: [60, 300, 190, rowsHigh(2) + 4],
      pins: { ANY: ['N', 20], LINE: ['N', 110], ACTIVE: ['E', 33] },
    },
    bus_driver: {
      title: 'to and from the bus',
      about: 'Drives the data bus while a register is read, and takes the tryte from the bus when one is written.',
      at: [300, 60, 170, 48],
      pins: { BUS: ['N', 85], ENABLE: ['E', 24], ANSWER: ['S', 30], WRITTEN: ['S', 110] },
      both: ['BUS'],
    },
    port_decoder: {
      title: 'which register',
      about: 'Finds the register from the select line and the two trits of REG. A write counts only in the cycle in which READY is plus.',
      at: [540, 60, 230, rowsHigh(2) + 4],
      pins: { REG: ['N', 30], RW: ['N', 64], READY: ['N', 98], SELECT: ['N', 132], READS: ['W', 24], TAKES: ['S', 20], REGISTER: ['S', 50] },
    },
    latches_and_switches: {
      title: 'nine lines',
      about: 'Each line has a latch that remembers a request until a program acknowledges it, and a switch that lets the request through or holds it back.',
      at: [310, 230, 320, rowsHigh(9) + 8],
      pins: { ANSWER: ['N', 20], WRITTEN: ['N', 100], TAKES: ['N', 250], REGISTER: ['N', 280], ACTIVE: ['W', 103], CLK: ['E', 60], RST: ['E', 90], LINE: ['S', 140] },
    },
  },
  wires: [
    ['D', 'D', 'bus_driver.BUS'],
    ['REG', 'REG', 'port_decoder.REG'],
    ['RW', 'RW', 'port_decoder.RW'],
    ['READY', 'READY', 'port_decoder.READY'],
    ['SELECT', 'SELECT', 'port_decoder.SELECT'],
    ['CLK', 'CLK', 290, 'latches_and_switches.CLK'],
    ['RST', 'RST', 320, 'latches_and_switches.RST'],
    ['LINE', 'LINE', 'latches_and_switches.LINE'],
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ['takes', 'port_decoder.TAKES', 'latches_and_switches.TAKES'],
    ['register', 'port_decoder.REGISTER', 'latches_and_switches.REGISTER'],
    ['answer', 'latches_and_switches.ANSWER', 'bus_driver.ANSWER'],
    ['answer', 'vector_encoder.CURRENT', [330, 196]],
    ['written', 'bus_driver.WRITTEN', 'latches_and_switches.WRITTEN'],
    ['active', 'latches_and_switches.ACTIVE', 'priority_encoder.ACTIVE'],
    ['line', 'priority_encoder.LINE', 'vector_encoder.LINE'],
    ['any', 'priority_encoder.ANY', 'own_or_behind.ANY'],
    ['own_vector', 'vector_encoder.VECTOR', 'own_or_behind.VECTOR'],
    ['IRQ_IN', 'IRQ_IN', 'own_or_behind.IRQ_IN'],
    ['VEC_IN', 'VEC_IN', 'own_or_behind.VEC_IN'],
    ['SECOND', 'SECOND', 'vector_encoder.SECOND'],
    ['IRQ', 'own_or_behind.IRQ', 'IRQ'],
    ['VEC', 'own_or_behind.VEC', 'VEC'],
  ],
  derive(pins) {
    const [read, written] = [registerOf(pins, 'READ'), registerOf(pins, 'WRITE')];
    const line = pins.value('priority.LINE');
    const second = pins.on('SECOND');
    const active = each((i) => pins.on(`line${i}.ACTIVE`));
    const wins = active.includes(true) && line !== null ? line + 4 : null;
    return {
      second,
      waits: each((i) => pins.on(`line${i}.PENDING`)),
      enabled: each((i) => pins.on(`line${i}.ENABLED`)),
      active,
      wins,
      passes: wins === null && pins.on('IRQ_IN'),
      line,
      vector: wins === null ? null : pins.value('VEC'),
      register: read ?? written ?? (pins.on('SELECT') && pins.level('RW') === LEVEL_MINUS ? registerNamed(pins.value('REG')) : null),
      reads: read !== null,
      writes: written !== null,
    };
  },
  drive(facts, wires) {
    // Inside the chip yes is + and no is -.
    wires.value('active', facts.active.reduce((sum, on, i) => sum + (on ? 1 : -1) * 3 ** i, 0));
    wires.value('line', facts.line);
    wires.value('any', facts.wins === null ? -1 : 1);
    wires.value('own_vector', facts.vector);
    wires.value('reads', facts.reads ? 1 : -1);
    wires.value('takes', facts.writes ? 1 : -1);
    wires.copy('register', 'REG');
    if (facts.reads) {
      wires.copy('answer', 'D');
    }
    if (facts.writes) {
      wires.copy('written', 'D');
    }
  },
  faces(facts) {
    const { second, wins, passes, register, reads, writes } = facts;
    const devices = second ? SECOND : FIRST;
    const from = second ? LINES : 0;
    const winner = wins === null ? 'none' : `${from + wins} ${devices[wins]!}`;
    return {
      latches_and_switches: {
        kind: 'rows',
        rows: devices.map((name, i) => [`${from + i} ${name}`, `${facts.waits[i] ? 'waits' : '     '}  ${facts.enabled[i] ? 'enabled' : 'off    '}`]),
        ...(wins === null ? {} : { mark: wins }),
      },
      priority_encoder: {
        kind: 'rows',
        rows: [
          ['any', wins === null ? ' no' : 'yes'],
          ['first', winner.padStart(10)],
        ],
      },
      own_or_behind: { kind: 'rows', rows: [['tells', (wins !== null ? 'own' : passes ? 'behind' : 'nothing').padStart(8)]] },
      vector_encoder: {
        kind: 'rows',
        rows: [
          ['vector', wins === null ? '   -' : count(facts.vector, 4)],
          ['CURRENT', count(wins === null ? -1 : from + wins, 4)],
        ],
      },
      port_decoder: {
        kind: 'rows',
        rows: [
          ['register', (register === null ? 'none' : `${(second ? 126 : 9) + register} ${REGISTERS[register]!}`).padStart(10)],
          ['now', (reads ? 'answers' : writes ? 'takes' : register === null ? 'nothing' : 'waits').padStart(10)],
        ],
      },
      bus_driver: { kind: 'driver', on: reads },
    };
  },
};

const registerNamed = (value: number | null): number | null => (value !== null && value >= 0 && value <= 2 ? value : null);
