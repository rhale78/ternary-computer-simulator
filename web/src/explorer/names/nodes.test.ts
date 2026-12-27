import { describe, expect, it } from 'vitest';
import type { TransistorDto } from '../../net/protocol';
import dff from '../scene/dff.fixture.json';
import sti from '../scene/sti.fixture.json';
import { wholeDesign } from './design';
import { nameNodes } from './nodes';

const unnamed = (drawing: TransistorDto): string[] => {
  const named = new Set([...drawing.labels.map((label) => label.node), ...nameNodes(drawing).map((name) => name.node)]);
  return drawing.nodes.filter((node) => !named.has(node.id) && drawing.wires.some((wire) => wire.node === node.id)).map((node) => `${drawing.cell}: ${node.name}`);
};

describe('names of the wires between transistors', () => {
  it('leaves none out', () => {
    expect([dff, sti].flatMap((drawing) => unnamed(drawing as unknown as TransistorDto))).toEqual([]);
  });

  it.runIf(import.meta.env['VITE_TERN_DESIGN'])('leaves none out in the whole design', async () => {
    const { transistors } = await wholeDesign(import.meta.env['VITE_TERN_DESIGN'] as string);
    expect(transistors.size).toBeGreaterThan(20);
    expect([...transistors.values()].flatMap(unnamed)).toEqual([]);
  }, 60_000);
});
