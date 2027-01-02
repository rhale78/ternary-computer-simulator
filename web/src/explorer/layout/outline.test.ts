import { expect, it } from 'vitest';
import { PARTS } from '../blocks/testing';
import { familyOf, padOf } from './outline';

/** Where boardLayout puts the legs of these chips, in order. */
const LEGS: Record<string, Record<string, string>> = {
  RamChip: { W: 'ROW D Q SELECT READ WRITE' },
  UpperRamChip: { E: 'ROW D Q SELECT READ WRITE' },
  RomChip: { W: 'ROW0 ROW1 ROW2 Q0 Q1 Q2 SELECT READ' },
  VideoChip: { W: 'ROW0 ROW1 ROW2 BANK_D Q0 Q1 Q2 BANK_SELECT READ WRITE', E: 'RED GREEN BLUE SYNC', S: 'SELECT REG READY D RW RST SLOT CLK' },
};

it.each(Object.keys(LEGS))('ties the pads of %s to the side of their legs, so that no bond wire crosses the die', (name) => {
  const cell = PARTS[name]!;
  const expected = Object.entries(LEGS[name]!).flatMap(([side, ports]) => ports.split(' ').map((port, at) => [port, { side, at }]));
  expect(Object.fromEntries(cell.ports.map(({ name: port }) => [port, padOf(port, cell)]))).toEqual(Object.fromEntries(expected));
});

it('takes a design for the same, whichever options it was built with', () => {
  expect(['CoreFast', 'TERN1Small', 'TERN1FastSmallEveryGate', 'TERN1EveryGate'].map(familyOf)).toEqual(['Core', 'TERN1', 'TERN1', 'TERN1']);
  expect(['CoreGuard', 'CoreFastGuard', 'T18Guard', 'TERN1FastSmallGuardEveryGate', 'PageGuard'].map(familyOf)).toEqual(['Core', 'Core', 'T18', 'TERN1', 'PageGuard']);
});
