import { expect, it } from 'vitest';
import { pickOf, placeWords, shownPath } from './railTarget';

const nav = { panes: ['screen', 'explorer'], selection: null, circuitPath: '', circuitInside: false } as const;

it('takes the selected part, or the gate that the camera is in', () => {
  expect(pickOf({ ...nav, selection: { kind: 'part', path: 'u1/core/alu' } })).toBe('u1/core/alu');
  expect(pickOf({ ...nav, circuitPath: 'u1/core/x', circuitInside: true })).toBe('u1/core/x');
  expect(pickOf({ ...nav, selection: { kind: 'part', path: 'a' }, circuitPath: 'b', circuitInside: true })).toBe('a');
});

it('picks nothing while the camera only looks at a module, on the board, or without the circuits', () => {
  expect(pickOf({ ...nav, circuitPath: 'u1/core/alu' })).toBeNull();
  expect(pickOf({ ...nav, selection: { kind: 'part', path: '' } })).toBeNull();
  expect(pickOf({ ...nav, selection: { kind: 'address', address: 81 } })).toBeNull();
  expect(pickOf({ ...nav, panes: ['screen'], selection: { kind: 'part', path: 'u1' } })).toBeNull();
});

it('shows the selection until the user goes back to the instruction', () => {
  expect(shownPath({ pick: 'u4', unit: 'u1/core/alu', released: null, follow: false, units: [] })).toEqual({ path: 'u4', mine: true });
  expect(shownPath({ pick: 'u4', unit: 'u1/core/alu', released: 'u4', follow: false, units: [] })).toEqual({ path: 'u1/core/alu', mine: false });
  // Another selection counts again.
  expect(shownPath({ pick: 'u5', unit: 'u1/core/alu', released: 'u4', follow: false, units: [] })).toEqual({ path: 'u5', mine: true });
  expect(shownPath({ pick: null, unit: 'u1/core/alu', released: null, follow: false, units: [] })).toEqual({ path: 'u1/core/alu', mine: false });
  expect(shownPath({ pick: null, unit: null, released: null, follow: false, units: [] })).toEqual({ path: null, mine: false });
});

it('does not take the camera that follows the instruction for a choice of the user', () => {
  expect(shownPath({ pick: 'u1/core/alu', unit: 'u1/core/decode', released: null, follow: true, units: ['u1/core/alu', 'u1/core/decode'] })).toEqual({ path: 'u1/core/decode', mine: false });
  expect(shownPath({ pick: 'u8', unit: 'u1/core/decode', released: null, follow: true, units: ['u1/core/decode'] })).toEqual({ path: 'u8', mine: true });
});

it('says where a part is in few words', () => {
  expect(placeWords('u1/core/decode/control/source1/by_OP0_14')).toBe('Decode, control, source 1');
  expect(placeWords('u1/core/decodeExecute/alu_op/t0')).toBe('Decode to execute, alu op');
  expect(placeWords('u1/dcache/bank0/x')).toBe('Data cache, bank 0');
  expect(placeWords('u15/sender/x')).toBe('U15, sender');
  expect(placeWords('u1/core/commit')).toBe('Processor core');
  expect(placeWords('u8')).toBe('Board');
  // A long way keeps its two ends.
  expect(placeWords('u1/core/execute/multiplier_and_divider/verdict/block1/if_zero/full_adder/x')).toBe('Execute … full adder');
});
