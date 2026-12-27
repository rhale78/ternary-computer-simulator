import { readFileSync } from 'node:fs';
import type { recorded } from './mock.mjs';

interface Instance {
  cell: string;
  connections: Record<string, [number, number, number][]>;
}

/** The recorded board with the recorded inside of the processor. The five parts in there are boxes with the ports that are connected. */
export function circuit(film: ReturnType<typeof recorded>): Map<string, object> {
  const { board, parts } = JSON.parse(readFileSync(new URL('../src/explorer/layout/board.fixture.json', import.meta.url), 'utf8'));
  // The recorded processor may be the one with the fast adder; the board of this test calls it T18 all the same.
  const { nets, instances } = film.cells.T18 ?? film.cells.T18Fast;
  const cpu = { ...parts.T18, nets, instances };
  const inside = (cpu.instances as Instance[]).map(({ cell, connections }) => ({
    name: cell,
    title: cell,
    summary: '',
    doc: '',
    kind: 'macro',
    totals: { gates: 0, flops: 0, transistors: 0 },
    ports: Object.entries(connections).map(([name, runs]) => ({ name, direction: 'in', width: runs.reduce((sum, run) => sum + run[2], 0), role: 'data', binary: false })),
  }));
  return new Map([{ ...board, name: film.design.top }, ...Object.values(parts), cpu, ...inside].map((cell) => [cell.name, { summary: '', doc: '', totals: { gates: 0, flops: 0, transistors: 0 }, ...cell }]));
}
