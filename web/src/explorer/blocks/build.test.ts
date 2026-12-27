import { expect, it } from 'vitest';
import { tritRoots } from '../layout/netlist';
import { build } from './build';
import { VIEWS } from './index';
import { PARTS } from './testing';

it('does not take over which wires of the real circuit are one: the drawing has wires of its own', () => {
  const real = { ...PARTS['VideoChip']!, aliases: [{ target: [[60, 0, 9] as [number, number, number]], source: [[70, 0, 9] as [number, number, number]] }] };
  const { cell } = build(VIEWS.get('VideoChip')!, real);
  expect([...tritRoots(cell)]).toEqual(Array.from({ length: cell.nets!.reduce((sum, net) => sum + net.width, 0) }, (_, i) => i));
});
