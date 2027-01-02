import { describe, expect, it } from 'vitest';
import type { Trit } from '../../net/protocol';
import { library } from '../fixtures';
import { draw, type Sketch } from '../model/draw';
import { addPart } from '../model/edit';
import { readFile, writeFile } from '../model/file';
import { callPart, callParts } from '../sim/problems';
import { pieceOf, truthTable } from '../sim/table';
import { Bench } from './bench';
import { EXAMPLES } from './examples';
import { Plug, type Outputs } from './plug';

const adder: Sketch = {
  parts: { a: ['frompin', 0, 0, { value: 0 }], b: ['frompin', 0, 80, { value: 1 }], sum: ['SUM', 200, 0], carry: ['CONS', 200, 100], s: ['topin', 340, 0, { value: 9 }], c: ['topin', 340, 100, { value: 10 }] },
  wires: ['a.Y > sum.A', 'b.Y > sum.B', 'a.Y > carry.A', 'b.Y > carry.B', 'sum.Y > s.A', 'carry.Y > c.A'],
};

/** What the computer has on its pins, pin 0 first, and at OUT of its counters. */
const outputs = (pins: Trit[], counters: Trit[] = [0, 0, 0], outside: (Trit | null)[] = []): Outputs => {
  const bank = (from: number): { levels: number } => ({ levels: pins.slice(from, from + 9).reduce((sum: number, trit, i) => sum + trit * 3 ** i, 0) });
  return { pins: { banks: [bank(0), bank(9)], outside }, counters: { list: counters.map((out) => ({ out })) } };
};

function plugged(sketch: Sketch, clock = (): number => 0): { bench: Bench; plug: Plug; sent: string[] } {
  const bench = new Bench(library);
  bench.open({ name: 'Test', circuit: draw(library, sketch) });
  const sent: string[] = [];
  const plug = new Plug(bench, (contact, level) => sent.push(`${contact}:${level}`), clock);
  return { bench, plug, sent };
}

describe('a circuit at the pins of the computer', () => {
  it('answers what a program puts on the pins', () => {
    const { plug, sent } = plugged(adder);
    // Before the computer has shown its pins, nobody knows the answers.
    expect(sent.splice(0)).toEqual([]);
    plug.read(outputs([0, 0]));
    expect(sent.splice(0)).toEqual(['9:0', '10:0']);
    plug.read(outputs([1, 1]));
    expect(sent.splice(0)).toEqual(['9:-1', '10:1']);
    plug.read(outputs([1, 1]));
    expect(sent.splice(0)).toEqual([]);
    plug.read(outputs([1, -1]));
    expect(sent.splice(0)).toEqual(['9:0', '10:0']);
  });

  it('takes its wires off at the end, and one whose part is gone or has moved to another pin', () => {
    const { bench, plug, sent } = plugged(adder);
    plug.read(outputs([1, 0]));
    sent.length = 0;
    const [s, c] = bench.circuit.parts.filter((part) => part.type === 'topin');
    bench.alter(s!.id, { value: 12 });
    expect(sent.splice(0)).toEqual(['9:null', '12:1']);
    bench.select([c!.id]);
    bench.remove();
    expect(sent.splice(0)).toEqual(['10:null']);
    plug.close();
    expect(sent.splice(0)).toEqual(['12:null']);
    bench.setRunning(false);
    expect(sent).toEqual([]);
  });

  it('reads a pin again when a part has got another one, and the counters', () => {
    const { bench, plug, sent } = plugged(adder);
    plug.read(outputs([1, 0, -1], [0, 0, 1]));
    sent.length = 0;
    const a = bench.circuit.parts.find((part) => part.type === 'frompin')!;
    bench.alter(a.id, { value: 2 });
    expect(sent.splice(0)).toEqual(['9:-1']);
    bench.alter(a.id, { value: 20 });
    expect(sent.splice(0)).toEqual(['9:1']);
  });

  it('puts nothing on a pin while its wire floats, or while two parts want something else', () => {
    const { bench, plug, sent } = plugged({ parts: { x: ['level', 0, 0, { value: 1 }], y: ['level', 0, 80, { value: -1 }], p: ['topin', 200, 0, { value: 9 }], q: ['topin', 200, 80, { value: 9 }], r: ['topin', 200, 160, { value: 11 }] }, wires: ['x.Y > p.A', 'y.Y > q.A'] });
    plug.read(outputs([]));
    expect(sent.splice(0)).toEqual([]);
    bench.alter(bench.circuit.parts[1]!.id, { value: 1 });
    expect(sent.splice(0)).toEqual(['9:1']);
  });

  it('puts a wire back that somebody else has taken off, but not one that somebody holds at another level', () => {
    let now = 0;
    const { plug, sent } = plugged(adder, () => now);
    const off: (Trit | null)[] = new Array<Trit | null>(21).fill(null);
    plug.read(outputs([1, 1], undefined, off));
    expect(sent.splice(0)).toEqual(['9:-1', '10:1']);
    now = 100;
    plug.mend();
    expect(sent.splice(0), 'perhaps still on their way').toEqual([]);
    now = 1000;
    plug.mend();
    expect(sent.splice(0)).toEqual(['9:-1', '10:1']);
    plug.read(outputs([1, 1], undefined, off.map((_, i) => (i === 9 ? 1 : i === 10 ? 1 : null))));
    now = 2000;
    plug.mend();
    expect(sent.splice(0)).toEqual([]);
    plug.again();
    expect(sent.splice(0), 'after a new connection').toEqual(['9:-1', '10:1']);
  });

  it('does not count what comes from outside as a change that is worth saving', () => {
    const { bench, plug } = plugged(adder);
    const { changes } = bench;
    plug.read(outputs([1, 1]));
    expect(bench.changes).toBe(changes);
    expect(bench.packed()).toBe(bench.circuit);
  });

  it('gives each new part a pin of its own, and keeps the pin in the file', () => {
    let circuit = draw(library, adder);
    circuit = addPart(circuit, library, { type: 'frompin', x: 0, y: 200 });
    circuit = addPart(circuit, library, { type: 'topin', x: 340, y: 200 });
    expect(circuit.parts.slice(-2).map((part) => part.value)).toEqual([2, 11]);
    const { file } = readFile(JSON.parse(writeFile({ name: 'x', circuit })) as unknown, library);
    expect(file.circuit.parts.slice(-2).map((part) => part.value)).toEqual([2, 11]);
    expect(readFile({ format: 'ternarysim circuit', circuit: { parts: [{ id: 1, type: 'topin', value: 99 }], wires: [] } }, library).file.circuit.parts[0]!.value).toBe(20);
  });

  it('gives a copy of an answer a pin of its own', () => {
    const { bench } = plugged(adder);
    bench.select(bench.circuit.parts.filter((part) => part.value === 9 || part.value === 1).map((part) => part.id));
    bench.duplicate();
    expect(bench.circuit.parts.filter((part) => part.type === 'topin').map((part) => part.value)).toEqual([9, 10, 11]);
    expect(bench.circuit.parts.filter((part) => part.type === 'frompin').map((part) => part.value)).toEqual([0, 1, 1]);
  });

  it('has a truth table with the pins as inputs and outputs', () => {
    const { bench } = plugged(adder);
    const table = truthTable(pieceOf(bench.circuit, library, new Set()), library, bench.sim);
    expect(typeof table === 'string' ? table : [table.rows.length, ...[...table.inputs, ...table.outputs].map(({ label }) => label)]).toEqual([9, 'A0', 'A1', 'B0', 'B1']);
  });

  it('calls the parts by their pins', () => {
    const { bench } = plugged({ parts: { a: ['frompin', 0, 0, { value: 0 }], b: ['frompin', 0, 80, { value: 19 }] }, wires: [] });
    expect(bench.circuit.parts.map((part) => callPart(part))).toEqual(['the pin A0', 'the counter 0']);
    expect(callParts(bench.circuit.parts)).toBe('the pin A0 and the counter 0');
  });

  it('has an example that fits the program TRUTH: A0 and A1 in, B0 and B1 out', () => {
    const example = EXAMPLES.find(({ id }) => id === 'pins')!;
    expect(Object.values(example.sketch.parts).filter(([type]) => type.endsWith('pin')).map(([type, , , more]) => `${type} ${more?.value}`)).toEqual(['frompin 0', 'frompin 1', 'topin 9', 'topin 10']);
  });
});
