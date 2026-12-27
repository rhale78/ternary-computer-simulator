import { describe, expect, it } from 'vitest';
import type { Breakpoint, CodeLine, SourceDto } from '../../net/protocol';
import { buildAssembly, buildSource, hasSource, jumpsOf, rowAt, stopsOf } from './listing';

const code = (address: number, text: string, line: number | null, extra: Partial<CodeLine> = {}): CodeLine => ({
  address,
  trytes: [1, 2],
  text,
  label: null,
  file: 'a.c',
  line,
  target: null,
  ...extra,
});

// for (init 10..13; test 20; step 16) body 14
const loop: CodeLine[] = [
  code(10, 'MOV X, 0', 2, { label: 'main' }),
  code(12, 'JMP main+10', 2, { target: 20 }),
  code(14, 'ADD A, X', 3, { label: 'main.L1' }),
  code(16, 'ADD X, 1', 2),
  code(18, 'NOP', 2),
  code(20, 'CMP X, 9', 2),
  code(22, 'JLT main+4', 2, { target: 14 }),
  code(24, 'CALL print', 4, { target: 900 }),
];
const source: SourceDto = {
  file: 'a.c',
  text: 'int main()\nfor (;;)\n  a += x;\nprint();\n',
  lines: [
    { line: 2, addresses: [10, 16] },
    { line: 3, addresses: [14] },
    { line: 4, addresses: [24] },
  ],
};

describe('C with its assembly', () => {
  const listing = buildSource(source, loop);

  it('puts every instruction under the line it came from', () => {
    expect(listing.rows.map((row) => (row.kind === 'source' ? `line ${row.line}` : row.kind === 'code' ? row.code.address : row.kind))).toEqual([
      'line 1',
      'line 2',
      10,
      12,
      16,
      18,
      20,
      22,
      'line 3',
      14,
      'line 4',
      24,
    ]);
  });

  it('marks where the code of one line continues somewhere else', () => {
    const apart = listing.rows.filter((row) => row.kind === 'code' && row.apart).map((row) => row.kind === 'code' && row.code.address);
    expect(apart).toEqual([16]);
  });

  it('knows the first address of a line, for breakpoints', () => {
    const line = listing.rows.find((row) => row.kind === 'source' && row.line === 2);
    expect(line).toMatchObject({ address: 10 });
    expect(listing.rows[0]).toMatchObject({ kind: 'source', address: null });
  });

  it('finds the row of an address, also in the middle of an instruction', () => {
    expect(rowAt(listing, 16)).toBe(4);
    expect(rowAt(listing, 17)).toBe(4);
    expect(rowAt(listing, 9)).toBe(-1);
    expect(rowAt(listing, 400)).toBe(-1);
  });
});

describe('C alone', () => {
  it('finds the line an address belongs to', () => {
    const listing = buildSource(source, loop, false);
    expect(listing.rows).toHaveLength(4);
    expect(rowAt(listing, 14)).toBe(2);
    expect(rowAt(listing, 20)).toBe(1);
  });
});

describe('assembly alone', () => {
  it('shows labels as lines of their own and folds empty memory', () => {
    const empty = Array.from({ length: 20 }, (_, i) => code(26 + i, '.tryte 0', null, { trytes: [0], file: null }));
    const listing = buildAssembly([...loop, ...empty, code(46, 'RET', null)]);
    expect(listing.rows.map((row) => row.kind).join(' ')).toBe(
      'label code code label code code code code code code empty code',
    );
    expect(listing.rows.find((row) => row.kind === 'empty')).toMatchObject({ address: 26, count: 20 });
    expect(rowAt(listing, 30)).toBe(10);
  });
});

describe('jumps', () => {
  it('connects rows of the same listing and leaves calls out', () => {
    const listing = buildSource(source, loop);
    expect(jumpsOf(listing)).toEqual([
      { from: 3, to: 6 },
      { from: 7, to: 9 },
    ]);
  });
});

describe('breakpoints on paper', () => {
  const stop = (address: number): Breakpoint => ({ id: address, enabled: true, kind: 'code', address, length: 1, condition: '', file: null, line: null, hits: 0, error: null });
  it('stand beside their line of C even when they are in the middle of it', () => {
    const listing = buildSource(source, loop, false);
    expect([...stopsOf(listing, [stop(18), stop(24)])].map(([row, item]) => [row, item.address])).toEqual([[1, 18], [3, 24]]);
  });
  it('stand beside the instruction, and beside the line too when they are at its start', () => {
    const listing = buildSource(source, loop);
    const rows = (address: number): unknown[] => [...stopsOf(listing, [stop(address)]).keys()].map((row) => listing.rows[row]).map((row) => (row.kind === 'source' ? `line ${row.line}` : row.kind === 'code' && row.code.address));
    expect(rows(10)).toEqual([10, 'line 2']);
    expect(rows(18)).toEqual([18]);
  });
  it('are left out when they stop at something else or lie elsewhere', () => {
    expect(stopsOf(buildAssembly(loop), [{ ...stop(10), kind: 'write' }, stop(5000)]).size).toBe(0);
  });
});

it('knows whether an instruction has a source that would be better to show', () => {
  const listing = buildAssembly([code(10, 'NOP', 1), code(12, 'NOP', null, { file: null }), code(14, 'NOP', 3, { file: 'crt0.asm' })]);
  expect([10, 12, 14, 99].map((address) => hasSource(listing, address, 'both'))).toEqual(['a.c', null, null, null]);
  expect([10, 12, 14].map((address) => hasSource(listing, address, 'c'))).toEqual(['a.c', null, 'crt0.asm']);
  expect(hasSource(listing, 10, 'asm')).toBeNull();
});
