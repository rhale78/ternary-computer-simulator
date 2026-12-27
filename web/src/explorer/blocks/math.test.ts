import { describe, expect, it } from 'vitest';
import { encodeFloat } from '../../debugger/model/typed';
import { MATH, type MathOrder, type MathPhase } from './math';
import { PARTS, pinsOf, wiresOf, type Levels } from './testing';

const cell = PARTS['MathChip']!;
const float = (value: number): number => encodeFloat(value)!;

const ORDERS: Record<MathOrder, string[]> = {
  none: [],
  add: ['SUMS'],
  subtract: ['SUMS', 'TURN_B'],
  compare: ['SUMS', 'TURN_B', 'COMPARES'],
  multiply: ['TIMES'],
  divide: ['OVER'],
  'from whole': ['FROM'],
  'to whole': ['WHOLE', 'CUTS'],
  round: ['WHOLE'],
};
/** What the sequencer of MathChip.cs says in each step. X_FROM is - in the step load. */
const STEPS: Record<MathPhase, Levels> = {
  idle: {},
  load: { LOAD: 1, X_FROM: -1, KEEP_Y: 1 },
  align: { KEEP_Y: 1 },
  shift: { X_FROM: 1 },
  look: { KEEP_ASIDE: 1 },
  sum: {},
  work: { NEXT_STEP: 1 },
  back: { BACK: 1, NEXT_STEP: 1 },
  pack: { PACK: 1 },
};

/** The nets as MathChip.cs wires them. Inside the chip yes is + and no is -. */
function chip(order: MathOrder, phase: MathPhase, extra: Levels = {}): Levels {
  const quiet = ['SUMS', 'TURN_B', 'COMPARES', 'TIMES', 'OVER', 'WHOLE', 'CUTS', 'FROM', 'LOAD', 'BACK', 'PACK', 'DIVIDES', 'KEEP_Y', 'KEEP_ASIDE', 'NEXT_STEP'];
  const steps: Levels = order === 'divide' && phase === 'work' ? { DIVIDES: 1, KEEP_Y: 1, KEEP_ASIDE: 1 } : STEPS[phase];
  const says = { ...Object.fromEntries([...quiet.map((name) => [name, -1]), ...ORDERS[order].map((name) => [name, 1])]), X_FROM: 0, ...steps };
  return {
    ...Object.fromEntries(Object.entries(says).map(([name, level]) => [`sequencer.${name}`, level])),
    POWER: 1, SELECT: -1, REG: -1, RW: 1, READY: 1, DONE: -1, busy: phase === 'idle' ? -1 : 1,
    'access.READS': -1, 'access.WRITE_A': -1, 'access.WRITE_B': -1, 'access.START': -1, 'answer.STATE': phase === 'idle' ? -1 : 1,
    a: 0, b: 0, x_now: 0, y_now: 0, result_now: 0, number: 0, sum: 0, distance: 0, shifter: 0, 'leader.CHANGE': 0, 'exponent.SUM': 0, 'exponent.DISTANCE': 0, 'counter.STEP': 0,
    'packer.SIGN': 0, 'packer.RANGE': 0, 'packer.BY_NOTHING': -1,
    ...extra,
  };
}

const seen = (levels: Levels) => {
  const pins = pinsOf(cell, levels);
  const facts = MATH.derive(pins, null, 'u25');
  return { facts, faces: MATH.faces(facts), wires: wiresOf(MATH, cell, pins, facts) };
};

describe('the block view of the math chip', () => {
  it('knows every order and every step from the wires of the sequencer', () => {
    for (const order of Object.keys(ORDERS) as MathOrder[]) {
      for (const phase of Object.keys(STEPS) as MathPhase[]) {
        expect(seen(chip(order, phase)).facts).toMatchObject({ order, phase });
      }
    }
  });

  it('counts the trits of a product and of a quotient from 1', () => {
    expect(seen(chip('multiply', 'work', { 'counter.STEP': 0 })).facts.step).toBe(1);
    expect(seen(chip('multiply', 'work', { 'counter.STEP': 13 })).facts.step).toBe(14);
    expect(seen(chip('divide', 'work', { 'counter.STEP': -2 })).facts.step).toBe(1);
    expect(seen(chip('divide', 'back', { 'counter.STEP': 13 })).facts.step).toBe(16);
    expect(seen(chip('add', 'sum', { 'counter.STEP': 5 })).facts.step).toBeNull();
  });

  it('shows floats as the program means them, and whole numbers where the order has them', () => {
    const rows = (levels: Levels): unknown => seen(levels).faces['registers'];
    expect(rows(chip('divide', 'idle', { a: float(1), b: float(-8), result_now: float(-0.125) }))).toMatchObject({
      rows: [['A', '             1'], ['B', '            -8'], ['RESULT', '        -0.125'], ['STATUS', '      finished']],
    });
    expect(rows(chip('from whole', 'load', { a: 1234567 }))).toMatchObject({ rows: expect.arrayContaining([['A', '     1,234,567'], ['STATUS', '         works']]) });
    expect(rows(chip('round', 'idle', { a: float(41.75), result_now: 42 }))).toMatchObject({ rows: expect.arrayContaining([['A', '         41.75'], ['RESULT', '            42']]) });
    expect(rows(chip('none', 'idle', { 'answer.STATE': 0 }))).toMatchObject({ rows: expect.arrayContaining([['STATUS', '           new']]) });
  });

  it('says which register is read or written, and shows the word on the bus', () => {
    const read = seen(chip('add', 'idle', { SELECT: 1, REG: 2, D: 99, 'access.READS': 1 }));
    expect(read.facts).toMatchObject({ register: 2, reads: true, writes: false });
    expect(read.faces['port_decoder']).toMatchObject({ rows: [['register', '         B'], ['now', '   answers']] });
    expect(read.wires.value('answer')).toBe(99);
    expect(read.wires.value('written')).toBeNull();
    const write = seen(chip('add', 'idle', { SELECT: 1, REG: 1, RW: -1, D: 77, 'access.WRITE_A': 1 }));
    expect(write.facts).toMatchObject({ register: 1, reads: false, writes: true });
    expect(write.wires.value('written')).toBe(77);
    expect(write.wires.value('answer')).toBeNull();
  });

  it('is an empty socket without power', () => {
    const { facts, faces } = seen(chip('none', 'idle', { POWER: -1, SELECT: 1, REG: 0, D: 0 }));
    expect(facts).toMatchObject({ there: false, register: null, reads: false });
    expect(faces['registers']).toMatchObject({ rows: expect.arrayContaining([['STATUS', '       no chip']]) });
  });

  it('keeps the width of every value', () => {
    const widths = (levels: Levels): number[] => Object.values(seen(levels).faces).flatMap((face) => (face.kind === 'rows' ? face.rows.map(([, value]) => value.length) : []));
    const big = { a: 193710244, b: -193710244, result_now: -193710244, x_now: -193710244, y_now: 193710244, sum: -193710244 };
    const quiet = widths(chip('none', 'idle'));
    expect(widths(chip('to whole', 'shift', { ...big, distance: -13, 'exponent.SUM': -121, 'exponent.DISTANCE': -13 }))).toEqual(quiet);
    expect(widths(chip('divide', 'back', { ...big, 'counter.STEP': 13, 'packer.RANGE': -1, 'packer.SIGN': -1, 'packer.BY_NOTHING': 1 }))).toEqual(quiet);
    expect(widths({})).toEqual(quiet);
  });
});
