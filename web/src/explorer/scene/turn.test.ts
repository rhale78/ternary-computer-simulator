import { expect, it } from 'vitest';
import { REGISTER_OUTLINE, PARTS } from '../blocks/testing';
import { Kit } from './library';

it('shows a real circuit as blocks and goes back to the same circuit', () => {
  const circuit = new Kit({ ...PARTS['RegisterFile']!, instances: [] }, REGISTER_OUTLINE);
  expect([circuit.hasViews, circuit.blocks]).toEqual([true, null]);
  const blocks = circuit.otherView;
  expect(blocks.blocks).not.toBeNull();
  expect(blocks.cell.instances!.map((part) => part.name)).toContain('nine_registers');
  expect(blocks.otherView).toBe(circuit);
  expect(circuit.otherView).toBe(blocks);
  // What has blocks only has nothing to change to.
  expect(new Kit(PARTS['RamBank']!, REGISTER_OUTLINE).hasViews).toBe(false);
});

it('gives the blocks of a chip on the board the legs of its circuit', () => {
  const circuit = new Kit(PARTS['InterruptController']!, REGISTER_OUTLINE);
  circuit.legs = () => [0, 0];
  expect(circuit.otherView.legs).toBe(circuit.legs);
});
