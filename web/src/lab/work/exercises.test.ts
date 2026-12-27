import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { draw } from '../model/draw';
import { boundsOf } from '../model/geometry';
import { findProblems } from '../sim/problems';
import { Simulator } from '../sim/simulator';
import { pieceOf, truthTable } from '../sim/table';
import { check } from './check';
import { EXAMPLES } from './examples';
import { EXERCISES } from './exercises';

describe('exercises', () => {
  for (const exercise of EXERCISES) {
    describe(exercise.title, () => {
      it('accepts the stored solution', () => {
        expect(check(draw(library, exercise.solution), library, exercise.rules)).toMatchObject({ passed: true });
      });
      it('refuses the wrong answer and the empty bench, with a reason', () => {
        for (const sketch of [exercise.wrong, exercise.start]) {
          const verdict = check(draw(library, sketch), library, exercise.rules);
          expect(verdict.passed).toBe(false);
          expect(verdict.text.length).toBeGreaterThan(20);
        }
      });
    });
  }

  it('says which case fails and what was expected', () => {
    const { wrong, rules } = EXERCISES[0]!;
    expect(check(draw(library, wrong), library, rules)).toEqual({ passed: false, text: 'With A at - and B at 0, C shows -. It should show 0.', inputs: { A: -1, B: 0 } });
    const counter = EXERCISES.find((exercise) => exercise.id === 'count-down')!;
    expect(check(draw(library, counter.wrong), library, counter.rules).text).toBe('In clock cycle 1, X went from 0 to +. After 0 it should show -.');
  });

  it('refuses parts that would make it too easy', () => {
    const inverter = EXERCISES.find((exercise) => exercise.id === 'inverter')!;
    const cheat = draw(library, { parts: { ...inverter.start.parts, easy: ['STI', 200, 40] }, wires: ['A.Y > easy.A', 'easy.Y > X.A'] });
    expect(check(cheat, library, inverter.rules).text).toContain('not among the parts');
  });
});

describe('examples', () => {
  for (const example of EXAMPLES) {
    it(`${example.title} is drawn properly and has no fault`, () => {
      const circuit = draw(library, example.sketch);
      expect(complaints(circuit, library)).toEqual([]);
      expect(boundsOf(library, circuit)).not.toBeNull();
      const sim = new Simulator(circuit, library);
      sim.settle();
      expect(findProblems(sim).filter((problem) => problem.weight === 'fault')).toEqual([]);
    });
  }

  const open = (id: string): { sim: Simulator; part: (name: string) => number } => {
    const circuit = draw(library, EXAMPLES.find((example) => example.id === id)!.sketch);
    const sim = new Simulator(circuit, library);
    sim.settle();
    return { sim, part: (name) => circuit.parts.find((p) => p.name === name)!.id };
  };
  const shown = (sim: Simulator, id: number): number | null => sim.number(sim.circuit.parts.find((part) => part.id === id)!);

  it('the ripple adder adds', () => {
    const { sim, part } = open('ripple');
    for (let a = -13; a <= 13; a += 2) {
      for (let b = -13; b <= 13; b++) {
        sim.setInput(part('A'), a);
        sim.setInput(part('B'), b);
        sim.settle();
        expect(shown(sim, part('S'))).toBe(a + b);
      }
    }
  });

  it('the counter counts and starts again at -13', () => {
    const { sim, part } = open('counter');
    const seen: (number | null)[] = [];
    for (let i = 0; i < 30; i++) {
      sim.cycle();
      seen.push(shown(sim, part('N')));
    }
    expect(seen.slice(0, 16)).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, -13, -12, -11]);
  });

  it('the memory keeps its trit', () => {
    const { sim, part } = open('memory');
    sim.setInput(part('WRITE'), -1);
    sim.settle();
    sim.setInput(part('DATA'), -1);
    sim.settle();
    expect(sim.level({ part: part('X'), pin: 'A' })).toBe(2);
  });

  it('selector and consensus equal the finished gates', () => {
    const { sim, part } = open('consensus');
    for (const a of [-1, 0, 1]) {
      for (const b of [-1, 0, 1]) {
        sim.setInput(part('A'), a);
        sim.setInput(part('B'), b);
        sim.settle();
        expect(sim.level({ part: part('X'), pin: 'A' })).toBe(sim.level({ part: part('Y'), pin: 'A' }));
      }
    }
    const circuit = draw(library, EXAMPLES.find((example) => example.id === 'selector')!.sketch);
    const table = truthTable(pieceOf(circuit, library, new Set()), library);
    expect(typeof table).toBe('object');
    for (const row of typeof table === 'object' ? table.rows : []) {
      expect(row[4]).toBe(row[1 + row[0]!]);
    }
  });
});
