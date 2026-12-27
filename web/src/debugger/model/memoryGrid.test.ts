import { describe, expect, it } from 'vitest';
import { mostPerTryte, PACKINGS } from '../../text/packed';
import { ADDRESS_CHARS, addressAt, CELL, changedCells, characterOf, GRID, gridRows, markChanges, parseCell, rowOfAddress, startsValue, stringAt, textCell, widthFor, windowFor } from './memoryGrid';

describe('the memory grid', () => {
  it('covers every address once, region by region, with a heading for each', () => {
    const grid = GRID(9);
    expect(gridRows(grid)).toBe(grid.parts.reduce((sum, part) => sum + part.rows + 1, 0));
    expect(addressAt(grid, 0)).toEqual({ part: grid.parts[0], address: null });
    for (const address of [-1_604_164, -1_584_482, -797_161, 0, 4, 5, -5, 797_161, 1_505_750, 1_682_896, 2_391_485, 7_174_453]) {
      const row = rowOfAddress(grid, address);
      const start = addressAt(grid, row).address as number;
      expect(address - start).toBeGreaterThanOrEqual(0);
      expect(address - start).toBeLessThan(9);
      expect(start).toBe(Math.floor(address / 9) * 9);
    }
  });

  it('goes to the nearest region for addresses where nothing is connected', () => {
    const grid = GRID(9);
    expect(addressAt(grid, rowOfAddress(grid, 900_000)).address).toBe(Math.floor(797_161 / 9) * 9);
    expect(addressAt(grid, rowOfAddress(grid, -90_000_000)).address).toBe(Math.floor(-1_604_164 / 9) * 9);
  });

  it('asks the server for what is in view, never for more than it gives', () => {
    const grid = GRID(27);
    const row = rowOfAddress(grid, 0);
    expect(windowFor(grid, row, row + 9)).toEqual({ address: 0, count: 270 });
    expect(windowFor(grid, 0, 1)).toEqual({ address: Math.floor(-1_604_164 / 27) * 27, count: 27 });
    expect(windowFor(grid, row, row + 5000).count).toBe(6561);
  });
});

it('marks what differs from the picture before', () => {
  const old = { address: 10, trytes: Int16Array.of(1, 2, 3, 4) };
  expect([...changedCells(old, { address: 12, trytes: Int16Array.of(3, 5, 6) })]).toEqual([13]);
  expect(changedCells(null, old).size).toBe(0);
});

it('shows printable characters and dots for the rest', () => {
  expect([0xe4, 0x3b1, 0x1ca1, 0xf17, 0x2260, 0x25b2].map(characterOf).join('')).toBe('äα··≠▲');
  expect([65, 0, -5, 7, 0x2550, 32].map(characterOf).join('')).toBe('A···═ ');
});

describe('typing into a cell', () => {
  it('reads what the notation shows', () => {
    expect(parseCell('+0', 'trits')).toBe(3);
    expect(parseCell('+-', 'trits')).toBe(2);
    expect(parseCell('10', 'trits')).toBe(3);
    expect(parseCell('00A', 'base27')).toBe(parseCell('0z00A', 'base27'));
    expect(parseCell('10', 'base27')).toBe(parseCell('0z10', 'base27'));
    expect(parseCell('10', 'decimal')).toBe(10);
    expect(parseCell('-12', 'decimal')).toBe(-12);
  });
  it('takes literals with a prefix and characters in every notation', () => {
    for (const format of ['decimal', 'trits', 'base27'] as const) {
      expect(parseCell('0t+0', format)).toBe(3);
      expect(parseCell("'A'", format)).toBe(65);
    }
    expect(parseCell('25', 'trits')).toBe(25);
    expect(parseCell('what', 'decimal')).toBeNull();
  });
  it('begins with a key that can stand first', () => {
    expect(startsValue('A', 'base27')).toBe(true);
    expect(startsValue('A', 'decimal')).toBe(false);
    expect(startsValue('T', 'trits')).toBe(true);
    expect(startsValue('-', 'trits')).toBe(true);
    expect(startsValue('Enter', 'base27')).toBe(false);
  });
});

it('fits as many whole cells and characters as there is room for', () => {
  for (const chars of [38, 45, 60, 90, 130]) {
    for (const format of ['decimal', 'trits', 'base27'] as const) {
      const width = widthFor(chars, CELL[format]);
      expect(ADDRESS_CHARS + width * CELL[format] + 2 + width).toBeLessThanOrEqual(chars);
    }
  }
  expect(widthFor(10, CELL.trits)).toBe(1);
  for (const packing of PACKINGS) {
    const cell = textCell(packing);
    expect(cell).toBeGreaterThan(mostPerTryte(packing));
    const width = widthFor(90, cell, mostPerTryte(packing));
    expect(ADDRESS_CHARS + width * (cell + mostPerTryte(packing)) + 2).toBeLessThanOrEqual(90);
  }
});

it('keeps the marks of one moment together and drops them at the next', () => {
  const picture = (cycle: number, ...trytes: number[]) => ({ address: 10, trytes: Int16Array.from(trytes), cycle });
  const first = markChanges(null, picture(5, 1, 2, 3));
  const step = markChanges(first, picture(6, 1, 9, 3));
  expect([...step.changed]).toEqual([11]);
  expect([...markChanges(step, picture(6, 1, 9, 3)).changed]).toEqual([11]);
  expect([...markChanges(step, picture(6, 7, 9, 3)).changed]).toEqual([11, 10]);
  expect([...markChanges(step, picture(7, 1, 9, 3)).changed]).toEqual([]);
});

describe('the text at the marked place', () => {
  const memory = { address: 100, trytes: Int16Array.from([72, 105, 0, 7000, 72, 105]) };

  it('is read to its end', () => {
    expect(stringAt(memory, 100, 'unicode')).toEqual({ text: 'Hi', length: 3, state: 'ends' });
    expect(stringAt(memory, 102, 'unicode')).toEqual({ text: '', length: 1, state: 'ends' });
  });

  it('may go on where nothing is shown, or stop at something without meaning', () => {
    expect(stringAt(memory, 104, 'unicode')).toEqual({ text: 'Hi', length: 2, state: 'goes on' });
    expect(stringAt(memory, 100, 'digits')).toEqual({ text: '00710104', length: 3, state: 'ends' });
    expect(stringAt(memory, 103, 'base64')).toEqual({ text: '', length: 0, state: 'breaks off' });
    // Two trytes of a group of three are left.
    expect(stringAt({ address: 0, trytes: Int16Array.from([1, 1, 1, 1, 1]) }, 0, 'base64dense')).toMatchObject({ text: 'AAAAAAA', state: 'goes on' });
    expect(stringAt(memory, 99, 'unicode')).toBeNull();
  });
});
