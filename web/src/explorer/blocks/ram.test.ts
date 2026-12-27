import { describe, expect, it } from 'vitest';
import { RAM, UPPER_RAM } from './ram';
import { dice, PARTS, pinsOf, wiresOf } from './testing';

const cell = PARTS['RamBank']!;
const large = PARTS['UpperRamBank']!;

describe('the inside of a RAM bank', () => {
  it('shows the line, the tryte in it and the address that the pins ask for', () => {
    const next = dice();
    for (let i = 0; i < 500; i++) {
      const row = next(-265720, 265720);
      const bank = next(4, 6);
      const facts = RAM.derive(pinsOf(cell, { ROW: row, SELECT: 1, READ: 1, WRITE: 0, D: 0, Q: 5 }), null, `u${bank}`);
      expect(facts.row! * 729 + facts.column!).toBe(row);
      expect(Math.abs(facts.row!)).toBeLessThanOrEqual(364);
      expect(Math.abs(facts.column!)).toBeLessThanOrEqual(364);
      expect(facts.address).toBe(3 * row + bank - 5);
    }
  });

  it('knows the three times as many lines of the upper RAM and its addresses', () => {
    const next = dice(3);
    for (let i = 0; i < 500; i++) {
      const row = next(-797161, 797161);
      const bank = next(20, 22);
      const facts = UPPER_RAM.derive(pinsOf(large, { ROW: row, SELECT: 1, READ: 0, WRITE: 1, D: 7, Q: null }), null, `u${bank}`);
      expect(facts.row! * 729 + facts.column!).toBe(row);
      expect(Math.abs(facts.row!)).toBeLessThanOrEqual(1093);
      expect(facts.address).toBe(4782969 + 3 * row + bank - 21);
      expect(facts.tryte).toBe(7);
    }
    const last = UPPER_RAM.derive(pinsOf(large, { ROW: 797161, SELECT: 1, READ: 1, WRITE: 0, D: 0, Q: 0 }), null, 'u22');
    expect(last.address).toBe(7174453);
    const { row } = UPPER_RAM.faces(last)['cells'] as { row: number };
    expect(row).toBeGreaterThan(0.99);
    expect(row).toBeLessThan(1);
  });

  it('drives its output exactly when the chip does, and with the same tryte', () => {
    const next = dice(7);
    for (const select of [-1, 0, 1]) {
      for (const read of [-1, 0, 1]) {
        for (const write of [-1, 0, 1]) {
          const tryte = next(-9841, 9841);
          const given = next(-9841, 9841);
          // What the behaviour of the chip does with these pins.
          const q = select > 0 && read > 0 ? tryte : null;
          const pins = pinsOf(cell, { ROW: next(-265720, 265720), SELECT: select, READ: read, WRITE: write, D: given, Q: q });
          const facts = RAM.derive(pins, null, 'u5');
          const wires = wiresOf(RAM, cell, pins, facts);
          expect(facts.reads).toBe(q !== null);
          expect(facts.writes).toBe(write > 0 && select > 0);
          expect(wires.value('from_cells')).toBe(q);
          expect(wires.value('sensed')).toBe(q);
          expect(wires.on('drive')).toBe(q !== null);
          expect(wires.value('to_cells')).toBe(facts.writes ? given : null);
          expect(facts.tryte).toBe(facts.writes ? given : q);
        }
      }
    }
  });

  it('leaves the lines dark while the chip is not selected, and says nothing about an address that is not there', () => {
    const idle = RAM.derive(pinsOf(cell, { ROW: 40, SELECT: 0, READ: 1, WRITE: 0, D: 0, Q: null }), null, 'u4');
    expect(RAM.faces(idle)['cells']).toMatchObject({ row: null, column: null, way: null });
    const lost = RAM.derive(pinsOf(cell, { ROW: null, SELECT: 1, READ: 1, WRITE: 0, D: 0, Q: null }), null, 'u4');
    expect(RAM.faces(lost)['cells']).toMatchObject({ row: null, column: null });
    expect(lost.address).toBeNull();
  });
});
