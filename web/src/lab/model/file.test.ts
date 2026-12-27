import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { fullAdder } from '../work/examples';
import { draw } from './draw';
import { readFile, writeFile } from './file';

const adder = draw(library, fullAdder);

describe('circuit files', () => {
  it('come back as they were written', () => {
    const { file, dropped } = readFile(JSON.parse(writeFile({ name: 'Adder', circuit: adder })), library);
    expect(file.name).toBe('Adder');
    expect(file.circuit).toEqual(adder);
    expect(dropped).toBe(0);
  });

  it('are refused in words when they are something else', () => {
    expect(() => readFile({ hello: 1 }, library)).toThrow('not a circuit');
    expect(() => readFile(null, library)).toThrow('not a circuit');
  });

  it('leave out what this program does not know and mend the rest', () => {
    const plain = JSON.parse(writeFile({ name: 'Adder', circuit: adder })) as { circuit: { parts: { type: string; x: number }[]; wires: unknown[] } };
    plain.circuit.parts[3]!.type = 'WARP';
    plain.circuit.parts[0]!.x += 3;
    plain.circuit.wires.push({ id: 9999, from: { part: 1, pin: 'NO' }, to: { part: 2, pin: 'Y' }, points: 'x' });
    const { file, dropped } = readFile(plain, library);
    expect(dropped).toBe(1);
    expect(complaints(file.circuit, library)).toEqual([]);
  });

  it('stay within the board and within what a part can be set to', () => {
    const part = (id: number, type: string, more: object): object => ({ id, type, x: 0, y: 0, ...more });
    const parts = [part(1, 'switch', { x: 1e300, value: 9 }), part(2, 'lamp', { y: -1e12 }), part(3, 'number', { value: 9 }), part(4, 'level', { value: -7 }), part(5, 'toggle', { value: 0 })];
    const wires = [{ id: 6, from: { part: 1, pin: 'Y' }, to: { part: 2, pin: 'A' }, points: [] }];
    const { file } = readFile({ format: 'ternarysim circuit', version: 1, name: 'Far', circuit: { parts, wires, next: 7 } }, library);
    expect(file.circuit.parts.map((p) => p.value)).toEqual([1, undefined, 9, -1, -1]);
    expect(file.circuit.parts.every((p) => Math.abs(p.x) <= 10_000 && Math.abs(p.y) <= 10_000)).toBe(true);
    expect(complaints(file.circuit, library)).toEqual([]);
  });

  it('give new parts numbers that are free, whatever the file says', () => {
    const { file } = readFile({ format: 'ternarysim circuit', name: 'x', circuit: { parts: [{ id: 41, type: 'switch', x: 0, y: 0 }], wires: [], next: 2.5 } }, library);
    expect(file.circuit.next).toBe(42);
  });
});
