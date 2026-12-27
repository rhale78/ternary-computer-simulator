import { describe, expect, it } from 'vitest';
import { SUM, gate } from '../layout/fixtures';
import type { CellDto } from '../../net/protocol';
import { neighbour } from '../scene/neighbour';
import { placeLink, readPlace } from './link';
import { parseMarkdown } from './markdown';
import { paceOf } from './pace';
import { matches, truthTable } from './table';

describe('arrow keys', () => {
  //  0 1
  //  2   3
  const boxes = [
    { x: 0, y: 0, w: 10, h: 10 },
    { x: 20, y: 1, w: 10, h: 10 },
    { x: 0, y: 20, w: 10, h: 10 },
    { x: 45, y: 22, w: 10, h: 10 },
  ];

  it('go to the nearest part in that direction', () => {
    expect(neighbour(boxes, 0, 1, 0)).toBe(1);
    expect(neighbour(boxes, 0, 0, 1)).toBe(2);
    expect(neighbour(boxes, 1, 0, 1)).toBe(2);
    expect(neighbour(boxes, 3, -1, 0)).toBe(2);
  });

  it('stay where nothing follows', () => {
    expect(neighbour(boxes, 0, -1, 0)).toBe(-1);
    expect(neighbour(boxes, 0, 0, -1)).toBe(-1);
  });
});

describe('link to a place', () => {
  it('survives a round trip and keeps the rest of the address', () => {
    const link = placeLink('http://localhost:5210/?x=1#computer/code,explorer', 'u1/core/alu', true);
    const url = new URL(link);
    expect(url.hash).toBe('#computer/code,explorer');
    expect(url.searchParams.get('x')).toBe('1');
    expect(readPlace(url.search)).toEqual({ path: 'u1/core/alu', inside: true });
  });

  it('opens the explorer when it was not in the panes', () => {
    expect(new URL(placeLink('http://localhost/#files/files', 'u1', false)).hash).toBe('#computer/explorer');
  });

  it('is absent in an ordinary address', () => {
    expect(readPlace('')).toBeNull();
    expect(readPlace('?x=1')).toBeNull();
  });
});

describe('Markdown of the cell descriptions', () => {
  it('reads paragraphs, emphasis and code', () => {
    expect(parseMarkdown('One *two* **three**\nfour `A+B`.\n\nNext.')).toEqual([
      {
        kind: 'text',
        spans: [
          { text: 'One ' },
          { text: 'two', style: 'em' },
          { text: ' ' },
          { text: 'three', style: 'strong' },
          { text: ' four ' },
          { text: 'A+B', style: 'code' },
          { text: '.' },
        ],
      },
      { kind: 'text', spans: [{ text: 'Next.' }] },
    ]);
  });

  it('reads lists and tables, and keeps minus signs', () => {
    expect(parseMarkdown('- a\n- b\n\n| S | Y |\n|---|---|\n| - | 0 |')).toEqual([
      { kind: 'list', items: [[{ text: 'a' }], [{ text: 'b' }]] },
      { kind: 'table', head: [[{ text: 'S' }], [{ text: 'Y' }]], rows: [[[{ text: '-' }], [{ text: '0' }]]] },
    ]);
    expect(parseMarkdown('-5 V and +5 V')).toEqual([{ kind: 'text', spans: [{ text: '-5 V and +5 V' }] }]);
  });
});

describe('truth table', () => {
  it('lists all inputs, the first one counting fastest', () => {
    const { inputs, rows } = truthTable({ ...SUM, table: [2, 0, 1, 0, 1, 2, 1, 2, 0] });
    expect(inputs).toEqual(['A', 'B']);
    expect(rows).toHaveLength(9);
    expect(rows[1]).toEqual({ inputs: [1, 0], output: 0 });
    expect(rows.findIndex((row) => matches(row, [2, 1]))).toBe(5);
  });

  it('leaves out levels that a two-valued input never has', () => {
    const cell: CellDto = { ...gate('AND2', 'and', ['A', 'B'], ['A', 'B']), table: [0, 0, 0, 0, 0, 0, 0, 0, 2] };
    expect(truthTable(cell).rows.map((row) => row.inputs)).toEqual([[0, 0], [2, 0], [0, 2], [2, 2]]);
  });

  it('shortens a selector to the input it passes', () => {
    const table: number[] = [];
    for (let i = 0; i < 81; i++) {
      const [s, n, z, p] = [i % 3, Math.floor(i / 3) % 3, Math.floor(i / 9) % 3, Math.floor(i / 27)];
      table.push([n, z, p][s]!);
    }
    const { rows } = truthTable({ ...gate('MUX3', 'mux3', ['S', 'N', 'Z', 'P']), table });
    expect(rows).toEqual([
      { inputs: [0, null, null, null], output: 'N' },
      { inputs: [1, null, null, null], output: 'Z' },
      { inputs: [2, null, null, null], output: 'P' },
    ]);
    expect(rows.findIndex((row) => matches(row, [2, 0, 1, 1]))).toBe(2);
  });

  it('matches nothing while an input floats', () => {
    expect(matches({ inputs: [3 as number, 0], output: 0 }, [3, 0])).toBe(false);
  });
});

describe('pace of the electrons', () => {
  it('is slow enough to follow while standing or stepping, and calm at speed', () => {
    expect(paceOf(false, 0, 0)).toBe(1);
    expect(paceOf(true, 1, 1)).toBe(1);
    expect(paceOf(true, 0, 2_000_000)).toBe(0);
    const middle = paceOf(true, 20, 20);
    expect(middle).toBeGreaterThan(0);
    expect(middle).toBeLessThan(1);
  });
});
