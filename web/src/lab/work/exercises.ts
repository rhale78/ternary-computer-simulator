import { withParts, type Sketch, type Sketched } from '../model/draw';
import { BINARY, TERNARY_ONE, TERNARY_TWO } from '../model/library';
import type { Rules, Trit } from './check';
import { fullAdder, halfAdderSketch } from './examples';

export interface Exercise {
  id: string;
  title: string;
  /** What to build, in one or two sentences. */
  task: string;
  /** Shown one after the other when the learner asks. */
  hints: readonly string[];
  /** Shown when it is solved. */
  learned: string;
  rules: Rules;
  /** What lies on the bench at the beginning. */
  start: Sketch;
  /** One right answer, and one that a learner might try and that is wrong. Both are used by the tests. */
  solution: Sketch;
  wrong: Sketch;
}

const round = (value: number): Trit => (value > 1 ? value - 3 : value < -1 ? value + 3 : value) as Trit;
const carry = (value: number): number => Math.round(value / 3);
const without = (sketch: Sketch, wires: readonly string[]): Sketch => ({ parts: sketch.parts, wires: sketch.wires.filter((wire) => !wires.includes(wire)) });

const twoIn: Record<string, Sketched> = { A: ['switch', 0, 0], B: ['switch', 0, 100] };

const inverterStart: Sketch = { parts: { A: ['switch', 0, 40], X: ['lamp', 460, 40] }, wires: [] };
const sumStart: Sketch = { parts: { A: ['switch', 0, 0], B: ['switch', 0, 160], S: ['lamp', 620, 80] }, wires: [] };
const compareStart: Sketch = { parts: { ...twoIn, LESS: ['lamp', 560, 0], EQUAL: ['lamp', 560, 80], GREATER: ['lamp', 560, 160] }, wires: [] };
const numbersStart: Sketch = {
  parts: { A1: ['switch', 0, 0], A0: ['switch', 0, 80], B1: ['switch', 0, 180], B0: ['switch', 0, 260], X: ['lamp', 600, 120] },
  wires: [],
};
const counterStart: Sketch = { parts: { clock: ['clock', 0, 200, { hz: 1 }], X: ['lamp', 480, 40] }, wires: [] };

/** The second carry looks at B instead of the half sum. */
const brokenAdder: Sketch = {
  parts: fullAdder.parts,
  wires: fullAdder.wires.map((wire) => (wire === 'half.Y > carryIn.A' ? 'B.Y > carryIn.A' : wire)),
};

const lowerB: Record<string, Sketched> = {
  minus: ['level', 160, 100, { value: -1 }],
  zero: ['level', 160, 160, { value: 0 }],
  plus: ['level', 160, 220, { value: 1 }],
  down: ['MUX3', 280, 40],
  up: ['MUX3', 280, 200],
  choose: ['MUX3', 460, 60],
};
const sumWires = [
  'B.Y > down.S',
  'plus.Y > down.N',
  'minus.Y > down.Z',
  'zero.Y > down.P',
  'B.Y > up.S',
  'zero.Y > up.N',
  'plus.Y > up.Z',
  'minus.Y > up.P',
  'A.Y > choose.S',
  'down.Y > choose.N',
  'B.Y > choose.Z',
  'up.Y > choose.P',
  'choose.Y > S.A',
];

const compareParts: Record<string, Sketched> = {
  invert: ['STI', 160, 100],
  sign: ['ANY', 280, 60],
  less: ['NTI', 420, 0],
  equal: ['ISZ', 420, 80],
  greater: ['ISP', 420, 160],
};
const compareWires = ['A.Y > sign.A', 'B.Y > invert.A', 'invert.Y > sign.B', 'sign.Y > less.A', 'sign.Y > equal.A', 'sign.Y > greater.A', 'less.Y > LESS.A', 'equal.Y > EQUAL.A', 'greater.Y > GREATER.A'];

const numbersParts: Record<string, Sketched> = {
  invert1: ['STI', 160, 180],
  invert0: ['STI', 160, 260],
  high: ['ANY', 300, 40],
  low: ['ANY', 300, 180],
  first: ['LEAD', 440, 120],
};
const numbersWires = ['B1.Y > invert1.A', 'B0.Y > invert0.A', 'A1.Y > high.A', 'invert1.Y > high.B', 'A0.Y > low.A', 'invert0.Y > low.B', 'high.Y > first.HI', 'low.Y > first.LO', 'first.Y > X.A'];

const counterParts = (value: number): Record<string, Sketched> => ({ one: ['level', 20, 70, { value }], next: ['SUM', 140, 40], store: ['DFF', 280, 40] });
const counterWires = ['one.Y > next.B', 'next.Y > store.D', 'clock.Y > store.CLK', 'store.Q > X.A', 'store.Q > next.A'];

export const EXERCISES: readonly Exercise[] = [
  {
    id: 'half-adder',
    title: 'Add two trits',
    task: 'Build a half adder. S shows the lower trit of A + B, C shows the carry. One plus one is two, and two is written +-, so S is - and C is +.',
    hints: ['Two gates are enough, one for each lamp. Both get A and B.', 'SUM gives the lower trit. For the carry, look for the gate that keeps a value only when both inputs agree.'],
    learned: 'SUM and CONS together add two trits. Every number this computer adds goes through gates like these.',
    rules: { goal: { kind: 'table', inputs: ['A', 'B'], outputs: ['S', 'C'], expected: (a, b) => [round(a + b), carry(a + b)] }, allowed: [...TERNARY_ONE, ...TERNARY_TWO] },
    start: { parts: { A: ['switch', 0, 0], B: ['switch', 0, 100], S: ['lamp', 400, 0], C: ['lamp', 400, 100] }, wires: [] },
    solution: halfAdderSketch,
    wrong: { parts: { ...halfAdderSketch.parts, carry: ['ANY', 200, 100] }, wires: halfAdderSketch.wires },
  },
  {
    id: 'inverter',
    title: 'An inverter from detectors',
    task: 'NTI and PTI only ever give - or +. Combine them so that X is the inverse of A, with 0 staying 0.',
    hints: ['Write down what NTI and PTI give for -, 0 and +. In which case do they differ?', 'You need a gate that gives 0 when its inputs differ and otherwise their common value.'],
    learned: 'The STI in this computer contains an NTI and a PTI. Where they disagree, two transistors connect the output to 0 V.',
    rules: { goal: { kind: 'table', inputs: ['A'], outputs: ['X'], expected: (a) => [-a] }, allowed: ['NTI', 'PTI', 'MIN', 'MAX', 'CONS', 'ANY'] },
    start: inverterStart,
    solution: withParts(inverterStart, { low: ['NTI', 160, 0], high: ['PTI', 160, 80], both: ['CONS', 300, 40] }, ['A.Y > low.A', 'A.Y > high.A', 'low.Y > both.A', 'high.Y > both.B', 'both.Y > X.A']),
    wrong: withParts(inverterStart, { low: ['NTI', 160, 0], high: ['PTI', 160, 80], both: ['MAX', 300, 40] }, ['A.Y > low.A', 'A.Y > high.A', 'low.Y > both.A', 'high.Y > both.B', 'both.Y > X.A']),
  },
  {
    id: 'sum',
    title: 'SUM out of selectors',
    task: 'Build the SUM gate from three-way selectors and constants only. S is A + B without the carry: after + comes - again.',
    hints: ['Let A choose between three answers: B minus one, B itself, and B plus one.', 'B plus one is a selector too: B chooses between the constants 0, + and -.', 'Three MUX3 are enough: one for B minus one, one for B plus one, and one that chooses by A.'],
    learned: 'Any truth table can be built from selectors in this way. The control unit of the CPU is made like that, by a program that finds the shared parts.',
    rules: { goal: { kind: 'table', inputs: ['A', 'B'], outputs: ['S'], expected: (a, b) => [round(a + b)] }, allowed: ['MUX3'] },
    start: sumStart,
    solution: withParts(sumStart, lowerB, sumWires),
    wrong: withParts(sumStart, lowerB, sumWires.map((wire) => (wire === 'down.Y > choose.N' ? 'up.Y > choose.N' : wire === 'up.Y > choose.P' ? 'down.Y > choose.P' : wire))),
  },
  {
    id: 'compare',
    title: 'Less, equal, greater',
    task: 'Compare A with B. Exactly one lamp shows +, the other two show -: LESS when A is below B, EQUAL when they are the same, GREATER when A is above B.',
    hints: ['One trit can hold the whole answer: - for less, 0 for equal, + for greater. That is the sign of A - B.', 'To subtract, invert B and add. ANY gives the sign of a sum.', 'Then a detector for each lamp: NTI finds -, IS ZERO finds 0, IS PLUS finds +.'],
    learned: 'A comparison has three outcomes, and a trit has three levels. The CPU keeps this one trit in its S flag.',
    rules: { goal: { kind: 'table', inputs: ['A', 'B'], outputs: ['LESS', 'EQUAL', 'GREATER'], expected: (a, b) => [a < b ? 1 : -1, a === b ? 1 : -1, a > b ? 1 : -1] }, allowed: null },
    start: compareStart,
    solution: withParts(compareStart, compareParts, compareWires),
    wrong: withParts(
      compareStart,
      Object.fromEntries(Object.entries(compareParts).filter(([name]) => name !== 'invert')),
      ['B.Y > sign.B', ...compareWires.filter((wire) => !wire.includes('invert'))],
    ),
  },
  {
    id: 'compare-numbers',
    title: 'Compare two numbers',
    task: 'A and B now have two trits each; A1 and B1 count three times as much as A0 and B0. X shows - when A is less, 0 when they are equal, + when A is greater.',
    hints: ['Compare the high trits and the low trits separately, as in the exercise before.', 'The high trits decide. Only if they are equal does the low result count. One gate does exactly that.'],
    learned: 'LEAD passes the higher place unless it is 0. A tree of these finds the sign of an 18-trit number in five steps.',
    rules: { goal: { kind: 'table', inputs: ['A1', 'A0', 'B1', 'B0'], outputs: ['X'], expected: (a1, a0, b1, b0) => [Math.sign(3 * a1 + a0 - 3 * b1 - b0)] }, allowed: null },
    start: numbersStart,
    solution: withParts(numbersStart, numbersParts, numbersWires),
    wrong: withParts(numbersStart, { ...numbersParts, first: ['ANY', 440, 120] }, numbersWires.map((wire) => wire.replace('first.HI', 'first.A').replace('first.LO', 'first.B'))),
  },
  {
    id: 'count-down',
    title: 'A counter that steps backwards',
    task: 'With every clock cycle X goes one step down: from + to 0, from 0 to -, and from - back to +.',
    hints: ['A flip-flop holds the present trit. Its input has to be the next one.', 'SUM with a constant changes a trit by one step. The output of the flip-flop goes back to SUM.'],
    learned: 'A register, something that computes the next value, and a clock: that is the plan of every machine that does one thing after another, this CPU included.',
    rules: { goal: { kind: 'sequence', output: 'X', cycles: 6, next: (now) => round(now - 1) }, allowed: null },
    start: counterStart,
    solution: withParts(counterStart, counterParts(-1), counterWires),
    wrong: withParts(counterStart, counterParts(1), counterWires),
  },
  {
    id: 'broken-adder',
    title: 'Find the fault',
    task: 'This full adder has one wrong wire. It should add A, B and IN: S shows the lower trit, OUT the carry. Find the wire and put it right.',
    hints: ['Press Check. It names a case that fails; set the switches to it and follow the levels from left to right.', 'S is always right, so the two SUM gates and their wires are fine. Only the carry goes wrong.', 'The second CONS should compare IN with the sum of A and B, not with B alone.'],
    learned: 'Testers of chips work the same way: find an input that fails, then follow the signals to the first wrong one.',
    rules: { goal: { kind: 'table', inputs: ['A', 'B', 'IN'], outputs: ['S', 'OUT'], expected: (a, b, c) => [(a + b + c) - 3 * carry(a + b + c), carry(a + b + c)] }, allowed: null },
    start: brokenAdder,
    solution: fullAdder,
    wrong: without(brokenAdder, ['B.Y > carryIn.A']),
  },
];

export const exerciseOf = (id: string | undefined): Exercise | undefined => EXERCISES.find((exercise) => exercise.id === id);

/** Exercises are ternary, so their palette leaves the binary gates out. */
export const isBinary = (type: string): boolean => BINARY.includes(type);
