import { describe, expect, it } from 'vitest';
import { REGISTERS } from './registers';
import { dice, PARTS, pinsOf, type Levels } from './testing';

const cell = PARTS['RegisterFile']!;
const NAMES = ['sp', 'fp', 'y', 'x', 'a', 'b', 'c', 'd', 'e'];

describe('the block view of the register file', () => {
  it('lights the lines that the circuit opens, and passes on what the circuit reads', () => {
    const next = dice(77);
    for (let round = 0; round < 400; round++) {
      const values = NAMES.map(() => next(-193710244, 193710244));
      const [we1, we2] = [next(-1, 1), next(-1, 1)];
      const [wa1, wa2, ra1, ra2] = [next(-4, 4), next(-4, 4), next(-4, 4), next(-4, 4)];
      const [wd1, wd2] = [next(-193710244, 193710244), next(-193710244, 193710244)];
      // The nets as RegisterFile.cs wires them: two decoders, nine registers, two read ports in which port 1 comes last.
      const lines = (on: number, address: number): number => (on > 0 ? 1 : 0) * 3 ** (address + 4);
      const read = (address: number): number => (we1 > 0 && wa1 === address ? wd1 : we2 > 0 && wa2 === address ? wd2 : values[address + 4]!);
      const levels: Levels = {
        WE1: we1, WA1: wa1, WD1: wd1, WE2: we2, WA2: wa2, WD2: wd2, RA1: ra1, RA2: ra2,
        decode1: lines(we1, wa1), decode2: lines(we2, wa2), RD1: read(ra1), RD2: read(ra2),
        ...Object.fromEntries(NAMES.map((name, i) => [name, values[i]!])),
      };
      const facts = REGISTERS.derive(pinsOf(cell, levels), null, 'registers');
      expect(facts.values).toEqual(values);
      expect(facts.written).toEqual(NAMES.map((_, i) => (we1 > 0 && wa1 === i - 4 ? 1 : we2 > 0 && wa2 === i - 4 ? 2 : 0)));
      for (const [i, [address, out]] of [[ra1, read(ra1)], [ra2, read(ra2)]].entries()) {
        const { row, stored, from } = facts.reads[i]!;
        expect(row).toBe(address! + 4);
        expect(stored).toBe(values[address! + 4]);
        expect(from === 1 ? wd1 : from === 2 ? wd2 : stored).toBe(out);
      }
    }
  });
});
