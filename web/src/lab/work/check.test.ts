import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { draw, withParts, type Sketch, type Sketched } from '../model/draw';
import { check, type Verdict } from './check';
import { EXERCISES, type Exercise } from './exercises';

const exercise = (id: string): Exercise => EXERCISES.find((other) => other.id === id)!;
const tried = (id: string, parts: Record<string, Sketched>, wires: readonly string[], start: Sketch = exercise(id).start): Verdict =>
  check(draw(library, withParts(start, parts, wires)), library, exercise(id).rules);

/** Answers that a learner might find and that are not the stored ones. */
describe('a second way to solve', () => {
  it('the half adder: the carry out of MIN, MAX and a constant', () => {
    const verdict = tried(
      'half-adder',
      { sum: ['SUM', 200, 0], low: ['MIN', 160, 200], high: ['MAX', 160, 300], zero: ['level', 160, 400, { value: 0 }], most: ['MIN', 280, 300], carry: ['MAX', 380, 200] },
      ['A.Y > sum.A', 'B.Y > sum.B', 'sum.Y > S.A', 'A.Y > low.A', 'B.Y > low.B', 'A.Y > high.A', 'B.Y > high.B', 'high.Y > most.A', 'zero.Y > most.B', 'low.Y > carry.A', 'most.Y > carry.B', 'carry.Y > C.A'],
    );
    expect(verdict).toMatchObject({ passed: true });
  });

  it('the inverter: with ANY', () => {
    expect(tried('inverter', { low: ['NTI', 160, 0], high: ['PTI', 160, 80], both: ['ANY', 300, 40] }, ['A.Y > low.A', 'A.Y > high.A', 'low.Y > both.A', 'high.Y > both.B', 'both.Y > X.A'])).toMatchObject({ passed: true });
  });

  it('SUM: four selectors, B chooses last', () => {
    const levels: Record<string, Sketched> = { minus: ['level', 160, 100, { value: -1 }], zero: ['level', 160, 160, { value: 0 }], plus: ['level', 160, 220, { value: 1 }] };
    const parts: Record<string, Sketched> = { ...levels, down: ['MUX3', 280, 0], same: ['MUX3', 280, 160], up: ['MUX3', 280, 320], last: ['MUX3', 460, 160] };
    const wires = [
      ...['down', 'same', 'up'].map((name) => `A.Y > ${name}.S`),
      ...['plus.Y > down.N', 'minus.Y > down.Z', 'zero.Y > down.P'],
      ...['minus.Y > same.N', 'zero.Y > same.Z', 'plus.Y > same.P'],
      ...['zero.Y > up.N', 'plus.Y > up.Z', 'minus.Y > up.P'],
      ...['B.Y > last.S', 'down.Y > last.N', 'same.Y > last.Z', 'up.Y > last.P', 'last.Y > S.A'],
    ];
    expect(tried('sum', parts, wires)).toMatchObject({ passed: true });
  });

  it('SUM: three-way switches in place of constants', () => {
    const { solution } = exercise('sum');
    const switches = Object.fromEntries(Object.entries(solution.parts).map(([name, part]) => [name, part[0] === 'level' ? (['switch', part[1], part[2], part[3]] as const) : part]));
    expect(check(draw(library, { ...solution, parts: switches }), library, exercise('sum').rules)).toMatchObject({ passed: true });
  });

  it('the comparison: detectors on both inputs', () => {
    const parts: Record<string, Sketched> = {
      turn: ['STI', 160, 300],
      total: ['SUM', 260, 300],
      same: ['ISZ', 360, 300],
      sign: ['ANY', 260, 400],
      greater: ['ISP', 360, 400],
      either: ['MAX', 440, 300],
      less: ['STI', 560, 340],
    };
    const wires = ['B.Y > turn.A', 'A.Y > total.A', 'turn.Y > total.B', 'total.Y > same.A', 'same.Y > EQUAL.A', 'A.Y > sign.A', 'turn.Y > sign.B', 'sign.Y > greater.A', 'greater.Y > GREATER.A', 'same.Y > either.A', 'greater.Y > either.B', 'either.Y > less.A', 'less.Y > LESS.A'];
    expect(tried('compare', parts, wires)).toMatchObject({ passed: true });
  });

  it('two numbers: a selector in place of LEAD', () => {
    const { start } = exercise('compare-numbers');
    const parts: Record<string, Sketched> = { t1: ['STI', 160, 180], t0: ['STI', 160, 260], high: ['ANY', 300, 40], low: ['ANY', 300, 180], first: ['MUX3', 440, 120], minus: ['level', 300, 300, { value: -1 }], plus: ['level', 300, 360, { value: 1 }] };
    const wires = ['B1.Y > t1.A', 'B0.Y > t0.A', 'A1.Y > high.A', 't1.Y > high.B', 'A0.Y > low.A', 't0.Y > low.B', 'high.Y > first.S', 'minus.Y > first.N', 'low.Y > first.Z', 'plus.Y > first.P', 'first.Y > X.A'];
    expect(tried('compare-numbers', parts, wires, start)).toMatchObject({ passed: true });
  });

  it('the counter: a selector, a flip-flop with enable, switches in place of constants', () => {
    const parts: Record<string, Sketched> = {
      next: ['MUX3', 200, 40],
      store: ['DFFERZ', 320, 40],
      ON: ['toggle', 200, 300, { value: 1 }],
      CLEAR: ['button', 200, 400],
      P: ['switch', 0, 0, { value: 1 }],
      M: ['switch', 0, 60, { value: -1 }],
      Z: ['switch', 0, 120, { value: 0 }],
    };
    const wires = ['store.Q > next.S', 'P.Y > next.N', 'M.Y > next.Z', 'Z.Y > next.P', 'next.Y > store.D', 'clock.Y > store.CLK', 'ON.Y > store.EN', 'CLEAR.Y > store.RST', 'store.Q > X.A'];
    expect(tried('count-down', parts, wires)).toMatchObject({ passed: true });
  });

  it('the counter: the clock turned round, and the lamp before the flip-flop', () => {
    const parts: Record<string, Sketched> = { one: ['level', 20, 70, { value: -1 }], next: ['SUM', 140, 40], store: ['DFF', 280, 40], turn: ['STI', 140, 200] };
    expect(tried('count-down', parts, ['one.Y > next.B', 'next.Y > store.D', 'clock.Y > turn.A', 'turn.Y > store.CLK', 'next.Y > X.A', 'store.Q > next.A'])).toMatchObject({ passed: true });
  });

  it('the broken adder: the carry of the sum taken from the other half', () => {
    const { solution } = exercise('broken-adder');
    const wires = solution.wires.map((wire) => (wire === 'any.Y > OUT.A' ? 'joined.Y > OUT.A' : wire));
    // The two carries are never opposite, so SUM joins them as well as ANY does.
    const sketch: Sketch = { parts: { ...solution.parts, joined: ['SUM', 440, 200] }, wires: [...wires, 'carryIn.Y > joined.A', 'carry.Y > joined.B'] };
    expect(check(draw(library, sketch), library, exercise('broken-adder').rules)).toMatchObject({ passed: true });
  });
});

describe('a check', () => {
  const { solution, rules, start } = exercise('inverter');

  it('says what is missing when the lamp was replaced by something without its pin', () => {
    const sketch: Sketch = { parts: { A: start.parts['A']!, low: ['NTI', 160, 0], X: ['trits', 460, 40] }, wires: ['A.Y > low.A', 'low.Y > X.T0'] };
    expect(check(draw(library, sketch), library, rules)).toEqual({ passed: false, text: 'The check looks for a lamp called X, but there is none.' });
  });

  it('is not misled by a gate that carries the name of a lamp or a switch', () => {
    const parts: Record<string, Sketched> = { first: ['NTI', 0, 300, { name: 'A' }], second: ['PTI', 0, 400, { name: 'X' }], ...solution.parts };
    expect(check(draw(library, { parts, wires: solution.wires }), library, rules)).toMatchObject({ passed: true });
  });

  it('asks for clear names when two lamps are called the same', () => {
    const parts: Record<string, Sketched> = { ...solution.parts, other: ['lamp', 460, 300, { name: 'X' }] };
    expect(check(draw(library, { parts, wires: solution.wires }), library, rules)).toEqual({ passed: false, text: 'Two lamps are called X. Rename or delete the one that does not belong to the answer.' });
  });

  it('names the number display that a learner put in place of a switch', () => {
    const sketch: Sketch = { parts: { A: ['number', 0, 0], X: start.parts['X']! }, wires: ['A.T0 > X.A'] };
    expect(check(draw(library, sketch), library, rules)).toEqual({ passed: false, text: 'The check looks for a three-way switch called A, but there is none.' });
  });

  it('describes the faulty end of a cycle and not the good one', () => {
    const sketch: Sketch = {
      parts: { ...exercise('count-down').start.parts, on: ['STI', 100, 100], value: ['level', 100, 0, { value: 1 }], bus: ['TBUF', 240, 40] },
      wires: ['clock.Y > bus.EN', 'value.Y > bus.A', 'bus.Y > X.A', 'clock.Y > on.A'],
    };
    expect(check(draw(library, sketch), library, exercise('count-down').rules).text).toBe('Before the first clock cycle, X gets no level.');
  });
});
