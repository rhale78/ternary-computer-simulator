import { describe, expect, it } from 'vitest';
import { fitName, fitTitle, inTwo, pinRows, freeRow, rowBeside, spacedRows } from './labels';
import type { Pin } from './types';

const pin = (port: string, side: Pin['side'], x: number): Pin => ({ port, side, x, y: 0, width: 1 });

describe('names of pins along the top and the bottom', () => {
  it('move to another row where they would touch', () => {
    const pins = [pin('RW', 'N', 10), pin('SEL_KEYBOARD', 'N', 20), pin('SEL_MOUSE', 'N', 30), pin('EN', 'N', 100)];
    expect(pinRows(pins)).toEqual([0, 1, 2, 0]);
  });

  it('work in any order and per side', () => {
    const pins = [pin('SEL_MOUSE', 'N', 30), pin('IRQ', 'S', 30), pin('SEL_KEYBOARD', 'N', 20)];
    expect(pinRows(pins)).toEqual([1, 0, 0]);
  });

  it('stay in one row at the left and right, where there is a line for each', () => {
    expect(pinRows([pin('A', 'W', 0), pin('LONG_NAME', 'W', 0)])).toEqual([0, 0]);
  });
});

describe('the name in a box', () => {
  it('breaks between words, and at the hump of a joined name', () => {
    expect(inTwo('return point')).toEqual(['return', 'point']);
    expect(inTwo('decodeExecute')).toEqual(['decode', 'Execute']);
    expect(inTwo('interrupt lines to core')).toEqual(['interrupt', 'lines to core']);
    expect(inTwo('registers')).toBeNull();
    expect(inTwo('R12')).toBeNull();
  });

  it('stays on one line while that can be read', () => {
    expect(fitName('execute', 120, 80, 16)).toEqual({ lines: ['execute'], size: 16 });
  });

  it('goes on two lines instead of getting tiny', () => {
    const { lines, size } = fitName('decodeExecute', 44, 80, 13)!;
    expect(lines).toEqual(['decode', 'Execute']);
    expect(size).toBeGreaterThan(10);
    expect(size * 0.52 * 'Execute'.length).toBeLessThanOrEqual(45);
  });

  it('is shortened when it does not fit at all, and left out of a very small box', () => {
    expect(fitName('registers', 34, 40, 13)).toEqual({ lines: ['regist\u2026'], size: 8 });
    expect(fitName('registers', 12, 40, 13)).toBeNull();
    expect(fitName('memoryWriteback', 60, 12, 13)).toBeNull();
  });
});

describe('the title on a chip', () => {
  it('is as large as the body allows, on as many lines as that takes', () => {
    const bank = fitTitle('RAM bank, 531,441 trytes', 86, 50, 20)!;
    expect(bank.lines).toEqual(['RAM bank,', '531,441 trytes']);
    expect(bank.size).toBeGreaterThan(10);
    expect(fitTitle('T18 processor', 600, 600, 20)).toEqual({ lines: ['T18 processor'], size: 20 });
    expect(fitTitle('Clock, sound and system port', 66, 46, 20)!.lines).toHaveLength(3);
  });

  it('never leaves the body and grows evenly with it', () => {
    let before = 0;
    for (let w = 40; w < 400; w += 2) {
      const { lines, size } = fitTitle('Clock, reset and port select', w, w * 0.8, 20)!;
      expect(Math.max(...lines.map((l) => l.length)) * size * 0.52).toBeLessThanOrEqual(w + 1e-6);
      expect((lines.length + 0.85) * size * 1.15).toBeLessThanOrEqual(w * 0.8 + 1e-6);
      expect(size).toBeGreaterThanOrEqual(before - 1e-6);
      expect(size - before).toBeLessThan(before === 0 ? 20 : 2);
      before = size;
    }
  });
});

describe('the inside of a closed box', () => {
  it('moves the name of a selector off the wire that is connected through', () => {
    // A block 20 high in a box of 60: free when the wire runs near the top, otherwise on the larger side of it.
    expect(rowBeside(60, 20, 8, 3)).toBe(30);
    expect(rowBeside(60, 20, 28, 3)).toBeGreaterThanOrEqual(28 + 3 + 10);
    expect(rowBeside(60, 20, 34, 3)).toBeLessThanOrEqual(34 - 3 - 10);
    expect(rowBeside(24, 20, 12, 3)).toBe(12);
  });

  it('finds the largest free height for a name between the numbers', () => {
    expect(freeRow(100, [20, 80])).toBe(50);
    expect(freeRow(100, [20, 30])).toBe(65);
    expect(freeRow(100, [])).toBe(50);
  });

  it('shows only numbers that do not touch each other, the widest first', () => {
    expect(spacedRows([{ y: 10, width: 4 }, { y: 16, width: 18 }, { y: 40, width: 4 }], 12)).toEqual([1, 2]);
    expect(spacedRows([{ y: 10, width: 4 }, { y: 22, width: 4 }], 12)).toEqual([0, 1]);
  });
});
