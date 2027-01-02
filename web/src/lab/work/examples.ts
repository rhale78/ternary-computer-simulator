import { type Sketch, type Sketched } from '../model/draw';

export interface Example {
  id: string;
  title: string;
  /** What it is and what to try. */
  about: string;
  sketch: Sketch;
}

const halfAdder: Sketch = {
  parts: {
    A: ['switch', 0, 0, { value: 1 }],
    B: ['switch', 0, 80, { value: 1 }],
    sum: ['SUM', 200, 0],
    carry: ['CONS', 200, 100],
    S: ['lamp', 340, 0],
    C: ['lamp', 340, 100],
  },
  wires: ['A.Y > sum.A', 'B.Y > sum.B', 'A.Y > carry.A', 'B.Y > carry.B', 'sum.Y > S.A', 'carry.Y > C.A'],
};

/** Five gates that add three trits, with their top left corner at x, y. */
function adderGates(id: string, x: number, y: number): Record<string, Sketched> {
  return {
    [`half${id}`]: ['SUM', x, y],
    [`carry${id}`]: ['CONS', x, y + 80],
    [`sum${id}`]: ['SUM', x + 140, y],
    [`carryIn${id}`]: ['CONS', x + 140, y + 80],
    [`any${id}`]: ['ANY', x + 260, y + 90],
  };
}

const adderWires = (id: string, a: string, b: string, carry: string): string[] => [
  `${a} > half${id}.A`,
  `${b} > half${id}.B`,
  `${a} > carry${id}.A`,
  `${b} > carry${id}.B`,
  `half${id}.Y > sum${id}.A`,
  `${carry} > sum${id}.B`,
  `half${id}.Y > carryIn${id}.A`,
  `${carry} > carryIn${id}.B`,
  `carryIn${id}.Y > any${id}.A`,
  `carry${id}.Y > any${id}.B`,
];

export const fullAdder: Sketch = {
  parts: {
    A: ['switch', 0, 0, { value: 1 }],
    B: ['switch', 0, 80, { value: 1 }],
    IN: ['switch', 0, 220, { value: 0 }],
    ...adderGates('', 180, 0),
    S: ['lamp', 540, 0],
    OUT: ['lamp', 540, 90],
  },
  wires: [...adderWires('', 'A.Y', 'B.Y', 'IN.Y'), 'sum.Y > S.A', 'any.Y > OUT.A'],
};

const ripple: Sketch = {
  parts: {
    A: ['number', 0, 0, { value: 5 }],
    B: ['number', 0, 140, { value: 7 }],
    zero: ['level', 60, 300, { value: 0 }],
    ...adderGates('0', 220, 0),
    ...adderGates('1', 380, 240),
    ...adderGates('2', 540, 480),
    S: ['decimal', 940, 100, { width: 4 }],
  },
  wires: [
    ...adderWires('0', 'A.T0', 'B.T0', 'zero.Y'),
    ...adderWires('1', 'A.T1', 'B.T1', 'any0.Y'),
    ...adderWires('2', 'A.T2', 'B.T2', 'any1.Y'),
    'sum0.Y > S.T0',
    'sum1.Y > S.T1',
    'sum2.Y > S.T2',
    'any2.Y > S.T3',
  ],
};

const selector: Sketch = {
  parts: {
    S: ['switch', 0, 0, { value: 0 }],
    N: ['switch', 0, 100, { value: -1 }],
    Z: ['switch', 0, 200, { value: 1 }],
    P: ['switch', 0, 300, { value: 0 }],
    isMinus: ['NTI', 160, 60],
    isZero: ['ISZ', 160, 160],
    isPlus: ['ISP', 160, 260],
    passN: ['MIN', 300, 70],
    passZ: ['MIN', 300, 170],
    passP: ['MIN', 300, 270],
    either: ['MAX', 430, 110],
    all: ['MAX', 550, 190],
    X: ['lamp', 680, 190],
  },
  wires: [
    'S.Y > isMinus.A',
    'S.Y > isZero.A',
    'S.Y > isPlus.A',
    'isMinus.Y > passN.A',
    'N.Y > passN.B',
    'isZero.Y > passZ.A',
    'Z.Y > passZ.B',
    'isPlus.Y > passP.A',
    'P.Y > passP.B',
    'passN.Y > either.A',
    'passZ.Y > either.B',
    'either.Y > all.A',
    'passP.Y > all.B',
    'all.Y > X.A',
  ],
};

const consensus: Sketch = {
  parts: {
    A: ['switch', 0, 0, { value: 1 }],
    B: ['switch', 0, 100, { value: 1 }],
    lower: ['MIN', 180, 0],
    higher: ['MAX', 180, 100],
    zero: ['level', 200, 190, { value: 0 }],
    most: ['MIN', 310, 110],
    both: ['MAX', 430, 50],
    X: ['lamp', 550, 50],
    direct: ['CONS', 180, 270],
    Y: ['lamp', 550, 270],
  },
  wires: [
    'A.Y > lower.A',
    'B.Y > lower.B',
    'A.Y > higher.A',
    'B.Y > higher.B',
    'higher.Y > most.A',
    'zero.Y > most.B',
    'lower.Y > both.A',
    'most.Y > both.B',
    'both.Y > X.A',
    'A.Y > direct.A',
    'B.Y > direct.B',
    'direct.Y > Y.A',
  ],
};

const memory: Sketch = {
  parts: {
    WRITE: ['toggle', 0, 0, { value: 1 }],
    DATA: ['switch', 0, 100, { value: 1 }],
    keep: ['MUX2', 200, 60],
    X: ['lamp', 360, 70],
  },
  wires: ['WRITE.Y > keep.S', 'DATA.Y > keep.B', 'keep.Y > X.A', 'keep.Y > keep.A'],
};

const cycle: Sketch = {
  parts: {
    clock: ['clock', 0, 180, { hz: 1 }],
    one: ['level', 40, 70, { value: 1 }],
    next: ['SUM', 140, 40],
    store: ['DFF', 260, 40],
    X: ['lamp', 420, 40],
    CLOCK: ['probe', 420, 180],
    COUNT: ['probe', 420, 120],
  },
  wires: ['one.Y > next.B', 'next.Y > store.D', 'clock.Y > store.CLK', 'store.Q > X.A', 'store.Q > next.A', 'clock.Y > CLOCK.A', 'store.Q > COUNT.A'],
};

const counter: Sketch = {
  parts: {
    one: ['level', 0, 60, { value: 1 }],
    sum0: ['SUM', 120, 0],
    carry0: ['CONS', 120, 100],
    store0: ['DFFRZ', 240, 0],
    sum1: ['SUM', 420, 0],
    carry1: ['CONS', 420, 100],
    store1: ['DFFRZ', 540, 0],
    sum2: ['SUM', 720, 0],
    store2: ['DFFRZ', 840, 0],
    N: ['decimal', 1020, -20],
    clock: ['clock', 0, 220, { hz: 2 }],
    RESET: ['button', 30, 300],
  },
  wires: [
    'one.Y > sum0.B',
    'one.Y > carry0.B',
    'sum0.Y > store0.D',
    'store0.Q > sum0.A',
    'store0.Q > carry0.A',
    'carry0.Y > sum1.B',
    'carry0.Y > carry1.B',
    'sum1.Y > store1.D',
    'store1.Q > sum1.A',
    'store1.Q > carry1.A',
    'carry1.Y > sum2.B',
    'sum2.Y > store2.D',
    'store2.Q > sum2.A',
    'clock.Y > store0.CLK',
    'clock.Y > store1.CLK',
    'clock.Y > store2.CLK',
    'RESET.Y > store0.RST',
    'RESET.Y > store1.RST',
    'RESET.Y > store2.RST',
    'store0.Q > N.T0',
    'store1.Q > N.T1',
    'store2.Q > N.T2',
  ],
};

const shift: Sketch = {
  parts: {
    IN: ['switch', 0, 0, { value: 1 }],
    clock: ['clock', 0, 140, { hz: 1 }],
    first: ['DFF', 160, 0],
    second: ['DFF', 320, 0],
    third: ['DFF', 480, 0],
    fourth: ['DFF', 640, 0],
    X: ['lamp', 260, -100],
    Y: ['lamp', 420, -100],
    Z: ['lamp', 580, -100],
    W: ['lamp', 780, 0],
  },
  wires: [
    'IN.Y > first.D',
    'first.Q > second.D',
    'second.Q > third.D',
    'third.Q > fourth.D',
    'fourth.Q > W.A',
    'first.Q > X.A',
    'second.Q > Y.A',
    'third.Q > Z.A',
    'clock.Y > first.CLK',
    'clock.Y > second.CLK',
    'clock.Y > third.CLK',
    'clock.Y > fourth.CLK',
  ],
};

const twoAdders: Sketch = {
  parts: {
    ...fullAdder.parts,
    ternary: ['text', 0, -60, { name: 'Ternary: three trits, -3 to 3' }],
    binary: ['text', 0, 320, { name: 'Binary: three bits, 0 to 3' }],
    P: ['toggle', 20, 380, { value: 1 }],
    Q: ['toggle', 20, 460, { value: 1 }],
    CIN: ['toggle', 20, 600, { value: -1 }],
    halfB: ['XOR2', 180, 380],
    carryB: ['AND2', 180, 460],
    sumB: ['XOR2', 320, 380],
    carryInB: ['AND2', 320, 460],
    anyB: ['OR2', 440, 470],
    SUM: ['lamp', 540, 380],
    CARRY: ['lamp', 540, 470],
  },
  wires: [...fullAdder.wires, ...adderWires('B', 'P.Y', 'Q.Y', 'CIN.Y'), 'sumB.Y > SUM.A', 'anyB.Y > CARRY.A'],
};

const bus: Sketch = {
  parts: {
    ONE: ['toggle', 200, 0, { value: 1 }],
    A: ['switch', 0, 60, { value: 1 }],
    first: ['TBUF', 300, 60],
    TWO: ['toggle', 200, 140, { value: -1 }],
    B: ['switch', 0, 200, { value: 0 }],
    second: ['TBUF', 300, 200],
    THREE: ['toggle', 200, 280, { value: -1 }],
    C: ['switch', 0, 340, { value: -1 }],
    third: ['TBUF', 300, 340],
    X: ['lamp', 480, 200],
  },
  wires: [
    'ONE.Y > first.EN',
    'A.Y > first.A',
    'TWO.Y > second.EN',
    'B.Y > second.A',
    'THREE.Y > third.EN',
    'C.Y > third.A',
    'second.Y > X.A',
    'first.Y > X.A',
    'third.Y > X.A',
  ],
};

/** The half adder at the pins of the computer. */
const pins: Sketch = {
  parts: {
    a: ['frompin', 0, 0, { value: 0, name: 'A' }],
    b: ['frompin', 0, 80, { value: 1, name: 'B' }],
    sum: ['SUM', 200, 0],
    carry: ['CONS', 200, 100],
    s: ['topin', 340, 0, { value: 9, name: 'S' }],
    c: ['topin', 340, 100, { value: 10, name: 'C' }],
  },
  wires: ['a.Y > sum.A', 'b.Y > sum.B', 'a.Y > carry.A', 'b.Y > carry.B', 'sum.Y > s.A', 'carry.Y > c.A'],
};

export const EXAMPLES: readonly Example[] = [
  { id: 'half-adder', title: 'Half adder', about: 'Adds two trits. S is the result, C is carried to the next place. Set both switches to +: 1 + 1 = 2 is written as +-, because 3 - 1 = 2.', sketch: halfAdder },
  { id: 'full-adder', title: 'Full adder', about: 'Adds three trits: two digits and the carry from the place below. The two carries are never opposite, so ANY can join them.', sketch: fullAdder },
  { id: 'ripple', title: '3-trit ripple adder', about: 'Three full adders in a row. The carry runs from the lowest trit to the highest. Change A or B with a click on + or - and watch the display. Negative numbers need nothing extra.', sketch: ripple },
  { id: 'selector', title: 'Selector from simple gates', about: 'What MUX3 does, built from detectors. Exactly one detector gives +, so only its MIN lets its input through. The others give -, which MAX ignores.', sketch: selector },
  { id: 'consensus', title: 'Consensus from MIN and MAX', about: 'Keeps the common value of A and B and gives 0 when they differ. The upper lamp shows the built version, the lower one the finished CONS gate. They always agree.', sketch: consensus },
  { id: 'memory', title: 'A trit memory', about: 'A selector that listens to itself. While WRITE is + the lamp follows DATA. Set WRITE to -, then move DATA: the trit goes round in the loop and stays.', sketch: memory },
  { id: 'cycle', title: 'Counter through -, 0, +', about: 'The flip-flop holds the count, SUM adds one, and the clock says when. After + it starts again at -. Pause it to go step by step.', sketch: cycle },
  { id: 'counter', title: '3-trit counter', about: 'Counts from -13 to 13. A place moves on when the places below it carry. Hold RESET through one clock cycle to go back to 0.', sketch: counter },
  { id: 'shift', title: 'Shift register', about: 'Every clock cycle moves all trits one place to the right. All flip-flops take their input at the same moment, so no trit runs through two of them at once.', sketch: shift },
  { id: 'two-adders', title: 'Ternary and binary full adder', about: 'The same plan twice. SUM matches XOR, CONS matches AND and ANY matches OR. The ternary one tells 7 sums apart, the binary one 4.', sketch: twoAdders },
  { id: 'bus', title: 'A bus with three drivers', about: 'Three senders share one wire. Switch on one driver at a time. With none the wire floats, and with two of different opinion they fight.', sketch: bus },
  { id: 'pins', title: 'Half adder at the computer', about: 'The same half adder, but a program works it. Open the screen beside the lab and type \\SAMPLES\\TRUTH 2 2: the program puts all nine pairs of trits on A0 and A1, reads B0 and B1, and prints the truth table. Change a gate and start it again. The lab must stay open meanwhile.', sketch: pins },
];

export const halfAdderSketch = halfAdder;
