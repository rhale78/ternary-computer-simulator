import { LEVEL_MINUS } from '../../net/protocol';
import { decodeFloat } from '../../debugger/model/typed';
import { rowsHigh } from './ports';
import { count } from './text';
import type { Diagram, Pins } from './types';

const REGISTERS = ['COMMAND', 'A', 'B', 'RESULT', 'MANTISSA'];

/** The steps of an order, see MathPhase in src/TernarySim.Machine/Devices/MathState.cs. */
export type MathPhase = 'idle' | 'load' | 'align' | 'shift' | 'look' | 'sum' | 'work' | 'back' | 'pack';
export type MathOrder = 'none' | 'add' | 'subtract' | 'compare' | 'multiply' | 'divide' | 'from whole' | 'to whole' | 'round';
const PHASES: Record<MathPhase, number> = { work: -4, back: -3, pack: -2, look: -1, idle: 0, load: 1, align: 2, shift: 3, sum: 4 };

export interface MathFacts {
  /** False while the switch has the chip out of its socket. */
  there: boolean;
  register: number | null;
  reads: boolean;
  writes: boolean;
  order: MathOrder;
  phase: MathPhase;
  /** Which trit of the factor or the quotient comes next, counted from 1. */
  step: number | null;
  a: number | null;
  b: number | null;
  result: number | null;
  x: number | null;
  y: number | null;
  sum: number | null;
  /** The exponent adder: the exponent of the result, except in the first cycle. */
  exponent: number | null;
  /** How far the exponents of the two numbers are apart. */
  apart: number | null;
  /** What the shifter does: trits to the right, negative to the left. */
  distance: number | null;
  sign: number | null;
  range: number | null;
  byNothing: boolean;
  state: 'works' | 'finished' | 'new';
}

function orderOf(pins: Pins): MathOrder {
  const on = (name: string): boolean => pins.on(`sequencer.${name}`);
  if (on('SUMS')) {
    return on('COMPARES') ? 'compare' : on('TURN_B') ? 'subtract' : 'add';
  }
  return on('TIMES') ? 'multiply' : on('OVER') ? 'divide' : on('FROM') ? 'from whole' : on('CUTS') ? 'to whole' : on('WHOLE') ? 'round' : 'none';
}

/** The phase by what the sequencer tells the other parts. */
function phaseOf(pins: Pins): MathPhase {
  const on = (name: string): boolean => pins.on(`sequencer.${name}`);
  if (!pins.on('busy')) {
    return 'idle';
  }
  if (on('LOAD') || on('PACK') || on('BACK')) {
    return on('LOAD') ? 'load' : on('PACK') ? 'pack' : 'back';
  }
  if (on('DIVIDES') || on('NEXT_STEP')) {
    return 'work';
  }
  if (on('KEEP_ASIDE')) {
    return 'look';
  }
  return on('KEEP_Y') ? 'align' : on('X_FROM') ? 'shift' : 'sum';
}

/** A number as the program means it: a whole one in the orders that change one kind into the other. A float has no more than 6 safe digits. */
const shown = (word: number | null, whole: boolean): string =>
  (word === null ? '?' : whole ? word.toLocaleString('en-US') : decodeFloat(word).toPrecision(6).replace(/\.?0+(?=e|$)/, '')).padStart(14);

/** A second view of U25. Its values are nets of the circuit. */
export const MATH: Diagram<MathFacts> = {
  cell: 'MathChip',
  w: 900,
  h: 600,
  noteAt: 200,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  note: 'The sequencer tells every block what to do. Only the wires that say which step it is are drawn.',
  ports: {
    POWER: ['N', 590], SELECT: ['N', 630], READY: ['N', 670], RW: ['N', 710], RST: ['N', 820], CLK: ['N', 845], DONE: ['W', 580], D: ['S', 12], REG: ['S', 880],
  },
  nets: {
    answer: { width: 18, about: 'The register that the processor reads.' },
    written: { width: 18, about: 'The word from the bus on its way to a register or to the sequencer.' },
    reads: { width: 1, role: 'control', about: 'Plus while the processor reads a register: the chip drives the data bus.' },
    takes: { width: 1, role: 'control', about: 'Plus in the last cycle of a write, unless the chip is at work.' },
    register: { width: 2, role: 'address', about: 'Which register is meant.' },
    a: { width: 18, about: 'The first number.' },
    b: { width: 18, about: 'The second number.' },
    x: { width: 18, about: 'The first number of the adder.' },
    y: { width: 18, about: 'The second number of the adder.' },
    sum: { width: 18, about: 'What the adder gives. X takes it.' },
    number: { width: 18, about: 'What the shifter moves: X, Y or the trits of a quotient.' },
    shifted: { width: 18, about: 'The same number, moved.' },
    distance: { width: 3, role: 'control', about: 'How far apart the two exponents are.' },
    change: { width: 4, about: 'How far the first trit of the result was from its place. The exponent changes by the same number.' },
    exponent: { width: 5, about: 'The exponent of the result. It has one trit more than a float has room for.' },
    phase: { width: 2, role: 'control', about: 'The step of the order that is done in this cycle.' },
    result: { width: 18, about: 'Mantissa and exponent in one word again.' },
    status: { width: 3, role: 'control', about: 'The sign of the result, too large or too small, and divided by nothing.' },
  },
  blocks: {
    bus_driver: {
      title: 'to and from the bus',
      about: 'Drives the data bus while a register is read, and takes the word from the bus when one is written.',
      at: [50, 50, 170, 48],
      pins: { BUS: ['W', 24], ENABLE: ['E', 24], WRITTEN: ['S', 40], ANSWER: ['S', 120] },
      both: ['BUS'],
    },
    port_decoder: {
      title: 'which register',
      about: 'Finds the register from the select line and REG. While the chip is at work it takes nothing. Without POWER it hears nothing at all.',
      at: [560, 50, 230, rowsHigh(2) + 4],
      pins: { POWER: ['N', 30], SELECT: ['N', 70], READY: ['N', 110], RW: ['N', 150], REG: ['E', 24], READS: ['W', 24], REGISTER: ['S', 40], TAKES: ['S', 80] },
    },
    registers: {
      title: 'what a program sees',
      about: 'A program writes A, B and COMMAND, reads STATUS until it is no longer above 0, and then reads RESULT.',
      at: [50, 170, 330, rowsHigh(4) + 8],
      pins: { WRITTEN: ['N', 40], ANSWER: ['N', 120], REGISTER: ['N', 240], TAKES: ['N', 280], STATUS: ['E', 40], RESULT: ['E', 60], A: ['S', 60], B: ['S', 140] },
    },
    sequencer: {
      title: 'sequencer',
      about: 'Remembers the order and goes from step to step. A sum takes 4 cycles, a product 16, a quotient 34.',
      at: [560, 180, 300, rowsHigh(3) + 8],
      pins: { START: ['N', 80], RST: ['N', 260], CLK: ['N', 285], PHASE: ['S', 30], DONE: ['S', 285] },
    },
    exponent: {
      title: 'exponents',
      about: 'Subtracts the exponents, or adds them for a product. In the last step it adds the distance over which the result has moved.',
      at: [420, 330, 140, rowsHigh(2) + 8],
      pins: { B: ['N', 40], A: ['N', 80], EXPONENT: ['E', 40], PHASE: ['E', 60], DISTANCE: ['S', 30], CHANGE: ['S', 70] },
    },
    work: {
      title: 'X and Y',
      about: 'Two registers for the numbers on which the order is working.',
      at: [50, 330, 330, rowsHigh(2) + 8],
      pins: { A: ['N', 60], B: ['N', 140], SUM: ['W', 36], X: ['S', 40], Y: ['S', 120], NUMBER: ['S', 270], SHIFTED: ['S', 310] },
    },
    adder: {
      title: 'adder',
      about: 'Adds Y to X for a sum. A product adds or subtracts the second factor for each trit of the first one, and a quotient takes the divisor off again and again.',
      at: [50, 470, 200, rowsHigh(1) + 4],
      pins: { X: ['N', 40], Y: ['N', 120], SUM: ['W', 25] },
    },
    shifter: {
      title: 'first trit and shifter',
      about: 'Looks for the first trit that is not 0 and moves it to the front. What falls out at the end is less than half of the last trit.',
      at: [300, 470, 230, rowsHigh(2) + 4],
      pins: { NUMBER: ['N', 20], DISTANCE: ['N', 150], CHANGE: ['N', 190], SHIFTED: ['E', 30], PHASE: ['E', 50] },
    },
    packer: {
      title: 'packer',
      about: 'Puts mantissa and exponent together. A number that is too large becomes the largest one, one that is too small becomes 0.',
      at: [610, 470, 210, rowsHigh(3) + 4],
      pins: { EXPONENT: ['N', 30], RESULT: ['N', 160], STATUS: ['N', 190], SHIFTED: ['W', 30], PHASE: ['W', 50] },
    },
  },
  wires: [
    ['D', 'D', 'bus_driver.BUS'],
    ['REG', 'REG', 'port_decoder.REG'],
    ['RW', 'RW', 'port_decoder.RW'],
    ['READY', 'READY', 'port_decoder.READY'],
    ['SELECT', 'SELECT', 'port_decoder.SELECT'],
    ['POWER', 'POWER', 'port_decoder.POWER'],
    ['CLK', 'CLK', 'sequencer.CLK'],
    ['RST', 'RST', 'sequencer.RST'],
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ['written', 'bus_driver.WRITTEN', 'registers.WRITTEN'],
    ['answer', 'registers.ANSWER', 'bus_driver.ANSWER'],
    ['register', 'port_decoder.REGISTER', 138, 'registers.REGISTER'],
    ['takes', 'port_decoder.TAKES', 152, 'registers.TAKES'],
    ['takes', [640, 152], 'sequencer.START'],
    ['a', 'registers.A', 'work.A'],
    ['a', [110, 298], 'exponent.A'],
    ['b', 'registers.B', 'work.B'],
    ['b', [190, 314], 'exponent.B'],
    ['x', 'work.X', 'adder.X'],
    ['y', 'work.Y', 'adder.Y'],
    ['sum', 'adder.SUM', 34, 'work.SUM'],
    ['number', 'work.NUMBER', 'shifter.NUMBER'],
    ['distance', 'exponent.DISTANCE', 'shifter.DISTANCE'],
    ['change', 'shifter.CHANGE', 'exponent.CHANGE'],
    ['shifted', 'shifter.SHIFTED', 'packer.SHIFTED'],
    ['shifted', [560, 500], 440, 'work.SHIFTED'],
    ['exponent', 'exponent.EXPONENT', 'packer.EXPONENT'],
    ['phase', 'sequencer.PHASE', 520, 'packer.PHASE'],
    ['phase', [590, 390], 'exponent.PHASE'],
    ['phase', [590, 520], 'shifter.PHASE'],
    ['result', 'packer.RESULT', 298, 520, 'registers.RESULT'],
    ['status', 'packer.STATUS', 284, 534, 'registers.STATUS'],
    ['DONE', 'sequencer.DONE', 580, 'DONE'],
  ],
  derive(pins) {
    const reads = pins.on('access.READS');
    const writes = pins.on('access.WRITE_A') || pins.on('access.WRITE_B') || pins.on('access.START');
    const there = pins.on('POWER');
    const at = pins.value('REG');
    const step = pins.value('counter.STEP');
    const order = orderOf(pins);
    const phase = phaseOf(pins);
    return {
      there,
      register: there && pins.on('SELECT') && at !== null && at >= 0 ? at : null,
      reads,
      writes,
      order,
      phase,
      step: (phase === 'work' || phase === 'back') && step !== null ? step + (order === 'divide' ? 3 : 1) : null,
      a: pins.value('a'),
      b: pins.value('b'),
      result: pins.value('result_now'),
      x: pins.value('x_now'),
      y: pins.value('y_now'),
      sum: pins.value('sum'),
      exponent: pins.value('exponent.SUM'),
      apart: pins.value('exponent.DISTANCE'),
      distance: pins.value('distance'),
      sign: pins.value('packer.SIGN'),
      range: pins.value('packer.RANGE'),
      byNothing: pins.on('packer.BY_NOTHING'),
      state: pins.on('answer.STATE') ? 'works' : pins.level('answer.STATE') === LEVEL_MINUS ? 'finished' : 'new',
    };
  },
  drive(facts, wires, pins) {
    // Inside the chip yes is + and no is -.
    const plain: [string, string][] = [
      ['a', 'a'], ['b', 'b'], ['x', 'x_now'], ['y', 'y_now'], ['sum', 'sum'], ['number', 'number'], ['shifted', 'shifter'], ['distance', 'exponent.DISTANCE'],
      ['change', 'leader.CHANGE'], ['exponent', 'exponent.SUM'], ['result', 'result_now'], ['register', 'REG'],
    ];
    for (const [wire, net] of plain) {
      wires.value(wire, pins.value(net));
    }
    wires.value('phase', PHASES[facts.phase]);
    wires.value('status', facts.sign === null || facts.range === null ? null : facts.sign + 3 * facts.range + (facts.byNothing ? 9 : 0));
    wires.value('reads', facts.reads ? 1 : -1);
    wires.value('takes', facts.writes ? 1 : -1);
    if (facts.reads) {
      wires.copy('answer', 'D');
    }
    if (facts.writes) {
      wires.copy('written', 'D');
    }
  },
  faces(facts) {
    const { order, phase, range } = facts;
    const whole = order === 'to whole' || order === 'round';
    const moves = facts.distance ?? 0;
    return {
      registers: {
        kind: 'rows',
        rows: [
          ['A', shown(facts.a, order === 'from whole')],
          ['B', shown(facts.b, false)],
          ['RESULT', shown(facts.result, whole || order === 'compare')],
          ['STATUS', (facts.there ? facts.state : 'no chip').padStart(14)],
        ],
        ...(facts.register === null || facts.register > 3 ? {} : { mark: [3, 0, 1, 2][facts.register]! }),
      },
      sequencer: {
        kind: 'rows',
        rows: [
          ['order', order.padStart(12)],
          ['step', phase.padStart(12)],
          ['trit', (facts.step === null ? '-' : String(facts.step)).padStart(12)],
        ],
      },
      exponent: {
        kind: 'rows',
        rows: [
          ['gives', count(facts.exponent, 4)],
          ['apart', count(facts.apart, 4)],
        ],
      },
      work: {
        kind: 'rows',
        rows: [
          ['X', count(facts.x, 14)],
          ['Y', count(facts.y, 14)],
        ],
      },
      adder: { kind: 'rows', rows: [['gives', count(facts.sum, 12)]] },
      shifter: {
        kind: 'rows',
        rows: [
          ['moves', (moves === 0 ? 'nothing' : moves > 0 ? 'right' : 'left').padStart(8)],
          ['trits', String(Math.abs(moves)).padStart(8)],
        ],
      },
      packer: {
        kind: 'rows',
        rows: [
          ['sign', (facts.sign === null ? '?' : ['minus', 'zero', 'plus'][facts.sign + 1]!).padStart(9)],
          ['size', (range === null ? '?' : ['too small', 'fits', 'too large'][range + 1]!).padStart(9)],
          ['by 0', (facts.byNothing ? 'yes' : 'no').padStart(9)],
        ],
      },
      port_decoder: {
        kind: 'rows',
        rows: [
          ['register', (facts.register === null ? 'none' : (REGISTERS[facts.register] ?? 'none')).padStart(10)],
          ['now', (facts.reads ? 'answers' : facts.writes ? 'takes' : facts.register === null ? 'nothing' : 'waits').padStart(10)],
        ],
      },
      bus_driver: { kind: 'driver', on: facts.reads },
    };
  },
};
