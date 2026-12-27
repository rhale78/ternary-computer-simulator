import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { raw } from '../fixtures/raw';
import { callParts, findProblems } from './problems';
import { Simulator } from './simulator';
import { pieceOf, presentRow, tableText, truthTable, type TruthTable } from './table';

const table = (result: TruthTable | string): TruthTable => {
  expect(typeof result).toBe('object');
  return result as TruthTable;
};

describe('truth tables', () => {
  const half = raw({ A: 'switch', B: 'switch', S: 'SUM', K: 'CONS', X: 'lamp', Y: 'lamp' }, ['A.Y > S.A', 'B.Y > S.B', 'A.Y > K.A', 'B.Y > K.B', 'S.Y > X.A', 'K.Y > Y.A']);

  it('list every input of the whole circuit, the last input fastest', () => {
    const result = table(truthTable(pieceOf(half, library, new Set()), library));
    expect(result.rows).toHaveLength(9);
    expect(tableText(result, 'Half adder').split('\n').slice(0, 7)).toEqual(['Half adder', '', 'A  B | X  Y', '-----+-----', '-  - | +  -', '-  0 | -  0', '-  + | 0  0']);
    expect(result.note).toBeNull();
  });

  it('are made for a selected part with the names of what is connected', () => {
    const result = table(truthTable(pieceOf(half, library, new Set([4])), library));
    expect(result.inputs.map((column) => column.label)).toEqual(['A', 'B']);
    expect(result.outputs.map((column) => column.label)).toEqual(['Y']);
    expect(result.rows.map((row) => row[2])).toEqual(library.cell('CONS')!.table);
  });

  it('are made for the whole circuit when only a lamp or a switch is selected, as after placing one', () => {
    for (const selection of [[5], [1], [1, 5]]) {
      const result = table(truthTable(pieceOf(half, library, new Set(selection)), library));
      expect([...result.inputs, ...result.outputs].map((column) => column.label)).toEqual(['A', 'B', 'X', 'Y']);
    }
  });

  it('mark the present row', () => {
    const sim = new Simulator(half, library);
    sim.setInput(1, 1);
    sim.setInput(2, -1);
    sim.settle();
    for (const selection of [new Set<number>(), new Set([3])]) {
      const piece = pieceOf(half, library, selection);
      expect(presentRow(table(truthTable(piece, library, sim)), piece, sim)).toBe(6);
    }
  });

  it('use only - and + for two-way switches', () => {
    const result = table(truthTable(pieceOf(raw({ A: 'toggle', B: 'toggle', G: 'NAND2', X: 'lamp' }, ['A.Y > G.A', 'B.Y > G.B', 'G.Y > X.A']), library, new Set()), library));
    expect(result.rows.map((row) => row[2])).toEqual([2, 2, 2, 0]);
  });

  it('say why there is none', () => {
    expect(truthTable(pieceOf(raw({ A: 'switch' }, []), library, new Set()), library)).toContain('nothing to read');
    const many = raw({ A: 'number', B: 'number', X: 'lamp' }, ['A.T0 > X.A']);
    expect(truthTable(pieceOf(many, library, new Set()), library)).toContain('729 rows');
  });

  it('warn about circuits that remember', () => {
    const latch = raw({ D: 'switch', W: 'toggle', M: 'MUX2', X: 'lamp' }, ['W.Y > M.S', 'D.Y > M.B', 'M.Y > M.A', 'M.Y > X.A']);
    expect(table(truthTable(pieceOf(latch, library, new Set()), library)).note).toContain('remembers');
  });

  it('say when some inputs never let the circuit rest', () => {
    // With E at + the loop inverts itself, with E at - it stands still.
    const ring = raw({ E: 'toggle', N: 'NAND2', X: 'lamp' }, ['E.Y > N.A', 'N.Y > N.B', 'N.Y > X.A']);
    expect(table(truthTable(pieceOf(ring, library, new Set()), library)).note).toContain('never comes to rest');
  });
});

describe('problems', () => {
  const kinds = (circuit: ReturnType<typeof raw>): string[] => {
    const sim = new Simulator(circuit, library);
    sim.settle();
    return findProblems(sim).map((problem) => problem.kind);
  };

  it('name wires without a driver, but not pins that were never connected', () => {
    expect(kinds(raw({ G: 'SUM', X: 'lamp' }, ['G.Y > X.A']))).toEqual([]);
    expect(kinds(raw({ G: 'SUM', H: 'SUM' }, ['G.A > H.A']))).toEqual(['floating']);
  });

  it('call several parts of one kind by their number', () => {
    const { parts } = raw({ A: 'switch', G: 'SUM', H: 'SUM', D: 'TBUF', E: 'TBUF', F: 'DFF' }, []);
    const plain = parts.map((part) => (part.type === 'switch' ? part : { ...part, name: '' }));
    expect(callParts(plain)).toBe('A, two SUM gates, two drivers and the flip-flop');
  });

  it('name the outputs that fight', () => {
    const sim = new Simulator(raw({ A: ['switch', { value: 1 }], B: ['switch', { value: -1 }], X: 'lamp' }, ['A.Y > X.A', 'B.Y > X.A']), library);
    sim.settle();
    const [problem] = findProblems(sim);
    expect(problem!.kind).toBe('conflict');
    expect(problem!.text).toContain('A and B');
  });

  it('blame the first binary gate that gets 0, not those behind it', () => {
    expect(kinds(raw({ A: 'switch', G: 'INV', H: 'INV', X: 'lamp' }, ['A.Y > G.A', 'G.Y > H.A', 'H.Y > X.A']))).toEqual(['binary']);
  });

  it('see a loop that swings and a bus that nobody uses', () => {
    expect(kinds(raw({ N: 'NTI' }, ['N.Y > N.A']))).toEqual(['unstable']);
    expect(kinds(raw({ E: 'toggle', A: 'switch', D: 'TBUF', X: 'lamp' }, ['E.Y > D.EN', 'A.Y > D.A', 'D.Y > X.A']))).toEqual(['released']);
  });

  it('see a binary gate at a bus that nobody drives', () => {
    expect(kinds(raw({ E: 'toggle', A: 'switch', D: 'TBUF', G: 'INV', X: 'lamp' }, ['E.Y > D.EN', 'A.Y > D.A', 'D.Y > G.A', 'G.Y > X.A']))).toEqual(['released', 'binary']);
  });

  it('see a forgotten input of a binary gate that is in use, and leave a gate alone that has just been placed', () => {
    expect(kinds(raw({ G: 'AND2' }, []))).toEqual([]);
    expect(kinds(raw({ A: 'toggle', G: 'AND2' }, ['A.Y > G.A']))).toEqual([]);
    expect(kinds(raw({ A: 'toggle', G: 'AND2', X: 'lamp' }, ['A.Y > G.A', 'G.Y > X.A']))).toEqual(['binary']);
  });

  it('count the outputs that fight', () => {
    const level = (value: number): [string, { value: number }] => ['switch', { value }];
    const sim = new Simulator(raw({ A: level(1), B: level(-1), C: level(0), X: 'lamp' }, ['A.Y > X.A', 'B.Y > X.A', 'C.Y > X.A']), library);
    sim.settle();
    expect(findProblems(sim)[0]).toMatchObject({ title: 'Three outputs fight here' });
  });
});
