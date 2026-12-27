import { expect, it } from 'vitest';
import { library } from '../fixtures';
import { draw } from '../model/draw';
import { fullAdder } from './examples';
import { readShelf, Shelf, unique, type ShelfStore } from './shelf';

class Memory implements ShelfStore {
  value: unknown = null;
  async get(): Promise<unknown> {
    return structuredClone(this.value);
  }
  async put(value: unknown): Promise<void> {
    this.value = structuredClone(value);
  }
}

const circuit = draw(library, fullAdder);

it('keeps circuits by name and remembers solved exercises', async () => {
  const store = new Memory();
  const shelf = new Shelf(store);
  await shelf.keep({ name: 'Adder', circuit }, null);
  await shelf.solve('half-adder');
  await shelf.solve('half-adder');
  const again = await new Shelf(store).load();
  expect(again.circuits.map((entry) => entry.name)).toEqual(['Adder']);
  expect(again.solved).toEqual(['half-adder']);
});

it('renames and removes, and does not lose what another window saved', async () => {
  const store = new Memory();
  const [one, two] = [new Shelf(store), new Shelf(store)];
  await one.keep({ name: 'First', circuit }, null);
  await two.keep({ name: 'Second', circuit }, null);
  await one.keep({ name: 'Renamed', circuit }, 'First');
  expect((await two.load()).circuits.map((entry) => entry.name).sort()).toEqual(['Renamed', 'Second']);
  await two.remove('Renamed');
  expect((await one.load()).circuits.map((entry) => entry.name)).toEqual(['Second']);
});

it('copes with nonsense in the store', () => {
  expect(readShelf('x')).toEqual({ circuits: [], solved: [], open: null });
  expect(readShelf({ circuits: [3, { name: 'A' }], solved: [1, 'a'] })).toEqual({ circuits: [], solved: ['a'], open: null });
  expect(readShelf({ open: { saved: 3 } }).open).toBeNull();
});

it('knows what lay on the bench last, so that a reload can bring it back', async () => {
  const shelf = new Shelf(new Memory());
  const open = async (): Promise<unknown> => (await shelf.load()).open;
  expect(await open()).toBeNull();
  await shelf.mark({ example: 'bus' });
  expect(await open()).toEqual({ example: 'bus' });
  await shelf.keep({ name: 'Mine', circuit }, null);
  expect(await open()).toEqual({ saved: 'Mine' });
  await shelf.solve('half-adder');
  expect(await open()).toEqual({ saved: 'Mine' });
  await shelf.remove('Mine');
  expect(await open()).toBeNull();
  await shelf.mark(null);
  expect(await open()).toBeNull();
});

it('finds names that are not taken', () => {
  expect(unique('Adder', ['Adder', 'Adder 2'])).toBe('Adder 3');
  expect(unique('Adder 2', ['Adder', 'Adder 2'])).toBe('Adder 3');
  expect(unique('New', ['Adder'])).toBe('New');
});
