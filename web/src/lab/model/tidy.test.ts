import ELK from 'elkjs/lib/elk.bundled.js';
import { expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { fullAdder } from '../work/examples';
import { JOINT, type Circuit } from './circuit';
import { draw } from './draw';
import { moveParts } from './edit';
import { boxOf, overlaps } from './geometry';
import { Netlist } from './nets';
import { tidyUp } from './tidy';

const nets = (circuit: Circuit): string[] =>
  new Netlist(circuit, library).nets
    .map((net) => net.pins.filter(({ end }) => end.pin !== 'J').map(({ end }) => `${end.part}.${end.pin}`).sort().join(' '))
    .filter((text) => text !== '')
    .sort();

it('puts a messy circuit in order from left to right without changing it', async () => {
  let circuit = draw(library, fullAdder);
  const before = nets(circuit);
  circuit.parts.forEach((part, i) => {
    circuit = part.type === JOINT ? circuit : moveParts(circuit, library, new Set([part.id]), ((i * 7) % 5) * 60 - 120, ((i * 3) % 7) * 50 - 150);
  });
  const tidy = await tidyUp(circuit, library, new ELK());
  expect(complaints(tidy, library)).toEqual([]);
  expect(nets(tidy)).toEqual(before);
  const boxes = tidy.parts.filter((part) => part.type !== JOINT).map((part) => boxOf(library, part));
  boxes.forEach((a, i) => boxes.slice(i + 1).forEach((b) => expect(overlaps(a, b)).toBe(false)));
  const at = (name: string): number => tidy.parts.find((part) => part.name === name)!.x;
  expect([at('B'), at('IN')]).toEqual([at('A'), at('A')]);
  expect(at('OUT')).toBe(at('S'));
  expect(Math.max(...tidy.parts.map((part) => part.x))).toBe(at('S'));
});
