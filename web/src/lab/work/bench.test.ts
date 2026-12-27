import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { EMPTY, type Circuit } from '../model/circuit';
import { draw } from '../model/draw';
import { addPart, connect } from '../model/edit';
import { Bench } from './bench';
import { EXAMPLES, fullAdder } from './examples';

const id = (bench: Bench, name: string): number => bench.circuit.parts.find((part) => part.name === name)!.id;
const lamp = (bench: Bench, name: string): number => bench.sim.level({ part: id(bench, name), pin: 'A' });

const shown = (bench: Bench): number | null => bench.sim.number(bench.circuit.parts.find((part) => part.name === 'N')!);

function opened(circuit: Circuit = draw(library, fullAdder)): Bench {
  const bench = new Bench(library);
  bench.open({ name: 'Test', circuit });
  return bench;
}

describe('the bench', () => {
  it('undoes and redoes every kind of change', () => {
    const bench = opened();
    const versions = [bench.circuit];
    const acts: (() => void)[] = [
      () => bench.push(20, 30),
      () => bench.turn('turn'),
      () => bench.turn('mirror'),
      () => bench.duplicate(),
      () => bench.remove(),
      () => bench.alter(id(bench, 'S'), { name: 'RESULT' }),
    ];
    bench.select([bench.circuit.parts.find((part) => part.type === 'SUM')!.id]);
    for (const act of acts) {
      act();
      expect(bench.circuit).not.toBe(versions.at(-1));
      expect(complaints(bench.circuit, library)).toEqual([]);
      versions.push(bench.circuit);
    }
    for (const version of versions.slice(0, -1).reverse()) {
      bench.undo();
      expect(bench.circuit).toEqual(version);
    }
    for (const version of versions.slice(1)) {
      bench.redo();
      expect(bench.circuit).toEqual(version);
    }
  });

  it('takes several small pushes as one step', () => {
    const bench = opened();
    const before = bench.circuit;
    bench.select([id(bench, 'A')]);
    bench.push(10, 0);
    bench.push(10, 0);
    bench.push(0, 10);
    bench.undo();
    expect(bench.circuit).toEqual(before);
  });

  it('keeps the switches as they stand while the circuit changes', () => {
    const bench = opened();
    bench.setInputs({ A: 1, B: 1, IN: 0 });
    expect([lamp(bench, 'S'), lamp(bench, 'OUT')]).toEqual([0, 2]);
    bench.select([id(bench, 'S')]);
    bench.push(20, 0);
    expect([lamp(bench, 'S'), lamp(bench, 'OUT')]).toEqual([0, 2]);
    expect(bench.packed().parts.find((part) => part.name === 'A')!.value).toBe(1);
  });

  it('keeps what flip-flops hold while a part is added', () => {
    const bench = opened(draw(library, EXAMPLES.find((example) => example.id === 'counter')!.sketch));
    const start = shown(bench);
    bench.cycle();
    bench.cycle();
    const count = shown(bench);
    expect(count).toBe(start! + 2);
    bench.edit(addPart(bench.circuit, library, { type: 'SUM', x: 0, y: 600 }));
    expect(shown(bench)).toBe(count);
  });

  it('works from the first wire on', () => {
    const bench = opened(EMPTY);
    bench.edit(addPart(bench.circuit, library, { type: 'switch', x: 0, y: 0 }));
    bench.edit(addPart(bench.circuit, library, { type: 'lamp', x: 200, y: 0 }));
    bench.edit(connect(bench.circuit, library, { kind: 'pin', end: { part: id(bench, 'A'), pin: 'Y' } }, { kind: 'pin', end: { part: id(bench, 'X'), pin: 'A' } }));
    expect(lamp(bench, 'X')).toBe(1);
    bench.setInput(id(bench, 'A'), 1);
    expect(lamp(bench, 'X')).toBe(2);
    expect(bench.live.get(bench.circuit.wires[0]!.id)).toMatchObject({ level: 2, rose: 1 });
  });

  it('does not count a shown preview as a change', () => {
    const bench = opened();
    const { changes } = bench;
    bench.show(EMPTY);
    bench.show(null);
    expect([bench.changes, bench.history.past.length]).toEqual([changes, 0]);
  });

  it('takes pushes before and after another choice as two steps', () => {
    const bench = opened();
    bench.select([id(bench, 'A')]);
    bench.push(0, 10);
    const between = bench.circuit;
    bench.select([id(bench, 'B')]);
    bench.select([id(bench, 'A')]);
    bench.push(0, 10);
    bench.undo();
    expect(bench.circuit).toEqual(between);
  });

  it('sets switches by their place, also when two carry the same name or none', () => {
    const bench = opened(EMPTY);
    for (const y of [0, 100, 200]) {
      bench.edit(addPart(bench.circuit, library, { type: 'switch', x: 0, y, name: y === 200 ? 'A' : '' }));
    }
    const [one, two, three] = bench.circuit.parts.map((part) => part.id) as [number, number, number];
    bench.setInputs(new Map([[one, 1], [two, -1], [three, 1]]));
    expect([one, two, three].map((part) => bench.sim.input(part))).toEqual([1, -1, 1]);
  });
});
