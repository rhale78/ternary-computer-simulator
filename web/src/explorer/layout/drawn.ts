import type { CellDto } from '../../net/protocol';
import type { Core } from './arrange';
import { familyOf } from './outline';
import type { Outline } from './types';

/**
 * The drawing of the delivered processor core, made by `node tools/core-drawing.mjs`. That takes its time to find ways
 * with few crossings, and the page does not have to wait for it. For any other core this gives null.
 */
export async function drawnAhead(cell: CellDto, outlines: ReadonlyMap<string, Outline>): Promise<Core | null> {
  if (familyOf(cell.name) !== 'Core') {
    return null;
  }
  const { default: shelf } = await import('./core.drawing.json');
  return shelf.key === keyOf(cell, outlines) ? (shelf.core as unknown as Core) : null;
}

/** Stands for everything that a drawing of a module depends on: what is connected where, and the boxes of the parts. */
export function keyOf(cell: CellDto, outlines: ReadonlyMap<string, Outline>): string {
  const round = (v: number): number => Math.round(v * 100) / 100;
  const boxes = [...outlines]
    .sort(([a], [b]) => (a < b ? -1 : 1))
    .map(([name, { w, h, pins }]) => [name, round(w), round(h), pins.map((p) => [p.port, p.side, p.width, round(p.x), round(p.y)])]);
  const text = JSON.stringify([
    cell.ports.map((p) => [p.name, p.direction, p.width]),
    cell.portNets,
    cell.nets?.map((n) => [n.name, n.width, n.offset]),
    cell.instances?.map((i) => [i.name, i.cell, i.connections]),
    boxes,
  ]);
  let [a, b] = [0xdeadbeef, 0x41c6ce57];
  for (let i = 0; i < text.length; i++) {
    a = Math.imul(a ^ text.charCodeAt(i), 2654435761);
    b = Math.imul(b ^ text.charCodeAt(i), 1597334677);
  }
  return (a >>> 0).toString(16).padStart(8, '0') + (b >>> 0).toString(16).padStart(8, '0');
}
