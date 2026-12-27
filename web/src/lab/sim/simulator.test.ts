import { describe, expect, it } from 'vitest';
import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { library } from '../fixtures';
import { raw } from '../fixtures/raw';
import type { Circuit } from '../model/circuit';
import { CELL_NAMES } from '../model/library';
import { Simulator } from './simulator';

const id = (circuit: Circuit, name: string): number => circuit.parts.find((part) => part.name === name)!.id;

function start(circuit: Circuit): { sim: Simulator; set: (name: string, value: number) => void; read: (end: string) => number } {
  const sim = new Simulator(circuit, library);
  sim.settle();
  return {
    sim,
    set: (name, value) => {
      sim.setInput(id(circuit, name), value);
      sim.settle();
    },
    read: (end) => {
      const [name, pin] = end.split('.') as [string, string];
      return sim.level({ part: id(circuit, name), pin });
    },
  };
}

describe('gates', () => {
  it('agree with the tables of the server for every input', () => {
    for (const name of CELL_NAMES) {
      const cell = library.cell(name)!;
      if (cell.kind !== 'gate') {
        continue;
      }
      const inputs = cell.inputs!;
      const circuit = raw(
        { G: name, ...Object.fromEntries(inputs.map((input) => [`in${input}`, 'switch'])) },
        inputs.map((input) => `in${input}.Y > G.${input}`),
      );
      const { set, read } = start(circuit);
      cell.table!.forEach((expected, index) => {
        inputs.forEach((input, i) => set(`in${input}`, (Math.floor(index / 3 ** i) % 3) - 1));
        expect(read('G.Y'), `${name} ${index}`).toBe(expected);
      });
    }
  });

  it('settle through several stages', () => {
    const { set, read } = start(raw({ A: 'switch', N1: 'STI', N2: 'STI', N3: 'STI' }, ['A.Y > N1.A', 'N1.Y > N2.A', 'N2.Y > N3.A']));
    set('A', 1);
    expect(read('N3.Y')).toBe(LEVEL_MINUS);
    set('A', -1);
    expect(read('N3.Y')).toBe(LEVEL_PLUS);
  });
});

describe('wires', () => {
  it('float when nobody drives them, and are read as 0', () => {
    const { read } = start(raw({ G: 'STI', L: 'lamp' }, ['G.Y > L.A']));
    expect(read('G.A')).toBe(LEVEL_FLOATING);
    expect(read('L.A')).toBe(LEVEL_ZERO);
  });

  it('show a conflict when two outputs disagree, and nothing special when they agree', () => {
    const { set, read } = start(raw({ A: 'switch', B: 'switch', L: 'lamp' }, ['A.Y > L.A', 'B.Y > L.A']));
    set('A', 1);
    expect(read('L.A')).toBe(LEVEL_CONFLICT);
    set('B', 1);
    expect(read('L.A')).toBe(LEVEL_PLUS);
  });

  it('run through joints', () => {
    const { set, read } = start(raw({ A: 'switch', j: 'joint', L: 'lamp', M: 'lamp' }, ['A.Y > j.J', 'j.J > L.A', 'j.J > M.A']));
    set('A', -1);
    expect(read('L.A')).toBe(LEVEL_MINUS);
    expect(read('M.A')).toBe(LEVEL_MINUS);
  });

  it('are shared by bus drivers', () => {
    const circuit = raw({ E1: 'toggle', E2: 'toggle', A: 'switch', B: 'switch', D1: 'TBUF', D2: 'TBUF', L: 'lamp' }, [
      'E1.Y > D1.EN',
      'E2.Y > D2.EN',
      'A.Y > D1.A',
      'B.Y > D2.A',
      'D1.Y > L.A',
      'D2.Y > L.A',
    ]);
    const { set, read } = start(circuit);
    expect(read('L.A')).toBe(LEVEL_FLOATING);
    set('A', 1);
    set('B', -1);
    set('E1', 1);
    expect(read('L.A')).toBe(LEVEL_PLUS);
    set('E2', 1);
    expect(read('L.A')).toBe(LEVEL_CONFLICT);
    set('E1', -1);
    expect(read('L.A')).toBe(LEVEL_MINUS);
  });
});

describe('loops', () => {
  it('that never come to rest are reported', () => {
    const { sim } = start(raw({ N: 'NTI', L: 'lamp' }, ['N.Y > N.A', 'N.Y > L.A']));
    expect(sim.unstable.size).toBe(1);
  });

  it('of one standard inverter rest at 0', () => {
    const { sim, read } = start(raw({ N: 'STI' }, ['N.Y > N.A']));
    expect(sim.unstable.size).toBe(0);
    expect(read('N.Y')).toBe(LEVEL_ZERO);
  });

  it('can keep a value: two crossed NAND gates', () => {
    const { sim, set, read } = start(raw({ S: 'toggle', R: 'toggle', P: 'NAND2', Q: 'NAND2' }, ['S.Y > P.A', 'R.Y > Q.B', 'P.Y > Q.A', 'Q.Y > P.B']));
    set('S', -1);
    set('R', 1);
    set('S', 1);
    expect([read('P.Y'), read('Q.Y')]).toEqual([LEVEL_PLUS, LEVEL_MINUS]);
    set('R', -1);
    set('R', 1);
    expect([read('P.Y'), read('Q.Y')]).toEqual([LEVEL_MINUS, LEVEL_PLUS]);
    // Both released at the same moment: the latch falls to one side instead of swinging for ever.
    sim.setInput(1, -1);
    sim.setInput(2, -1);
    sim.settle();
    sim.setInput(1, 1);
    sim.setInput(2, 1);
    sim.settle();
    expect(sim.unstable.size).toBe(0);
    expect(read('P.Y')).not.toBe(read('Q.Y'));
  });
});

describe('flip-flops and the clock', () => {
  it('walk through -, 0, +, 0', () => {
    const { sim, read } = start(raw({ C: 'clock' }, []));
    const seen = [read('C.Y')];
    for (let i = 0; i < 4; i++) {
      sim.step();
      seen.push(read('C.Y'));
    }
    expect(seen).toEqual([LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS, LEVEL_ZERO, LEVEL_MINUS]);
  });

  it('take D when the clock rises to + and hold it', () => {
    const { sim, set, read } = start(raw({ C: 'clock', D: 'switch', F: 'DFF' }, ['C.Y > F.CLK', 'D.Y > F.D']));
    set('D', 1);
    expect(read('F.Q')).toBe(LEVEL_ZERO);
    sim.step();
    expect(read('F.Q')).toBe(LEVEL_ZERO);
    set('D', -1); // The master closed when the clock left -, so this comes too late.
    sim.step();
    expect(read('F.Q')).toBe(LEVEL_PLUS);
    sim.step();
    sim.step();
    expect(read('F.Q')).toBe(LEVEL_PLUS);
    sim.step();
    sim.step();
    expect(read('F.Q')).toBe(LEVEL_MINUS);
  });

  it('shift by exactly one place per cycle', () => {
    const { sim, set, read } = start(
      raw({ C: 'clock', D: 'switch', F: 'DFF', G: 'DFF', H: 'DFF' }, ['C.Y > F.CLK', 'C.Y > G.CLK', 'C.Y > H.CLK', 'D.Y > F.D', 'F.Q > G.D', 'G.Q > H.D']),
    );
    set('D', 1);
    sim.cycle();
    set('D', -1);
    sim.cycle();
    set('D', 0);
    sim.cycle();
    expect([read('F.Q'), read('G.Q'), read('H.Q')]).toEqual([LEVEL_ZERO, LEVEL_MINUS, LEVEL_PLUS]);
  });

  it('obey enable and reset, and reset wins', () => {
    const { sim, set, read } = start(raw({ C: 'clock', D: 'switch', E: 'toggle', R: 'toggle', F: 'DFFERN' }, ['C.Y > F.CLK', 'D.Y > F.D', 'E.Y > F.EN', 'R.Y > F.RST']));
    expect(read('F.Q')).toBe(LEVEL_MINUS);
    set('D', 1);
    sim.cycle();
    expect(read('F.Q')).toBe(LEVEL_MINUS);
    set('E', 1);
    sim.cycle();
    expect(read('F.Q')).toBe(LEVEL_PLUS);
    set('E', -1);
    set('D', 0);
    sim.cycle();
    expect(read('F.Q')).toBe(LEVEL_PLUS);
    set('E', 1);
    set('R', 1);
    sim.cycle();
    expect(read('F.Q')).toBe(LEVEL_MINUS);
  });

  it('keep their trit when the circuit is edited', () => {
    const circuit = raw({ C: 'clock', D: 'switch', F: 'DFF', L: 'lamp' }, ['C.Y > F.CLK', 'D.Y > F.D']);
    const { sim, set } = start(circuit);
    set('D', 1);
    sim.cycle();
    const edited: Circuit = { ...circuit, wires: [...circuit.wires, { id: 77, from: { part: 3, pin: 'Q' }, to: { part: 4, pin: 'A' }, points: [] }] };
    const next = new Simulator(edited, library, sim);
    next.settle();
    expect(next.level({ part: 4, pin: 'A' })).toBe(LEVEL_PLUS);
  });

  it('run clocks of different speed in the right proportion', () => {
    const { sim } = start(raw({ C: ['clock', { hz: 1 }], D: ['clock', { hz: 3 }] }, []));
    let slow = 0;
    let fast = 0;
    sim.run(10, (changed) => {
      slow += changed.has(1) ? 1 : 0;
      fast += changed.has(2) ? 1 : 0;
    });
    expect(slow).toBe(40);
    expect(fast).toBe(120);
  });
});
