import { expect, it } from 'vitest';
import type { CellDto, InstanceDto } from '../net/protocol';
import { locate } from './gateProbe';

const part = (name: string, cell: string, kind: InstanceDto['kind']): InstanceDto => ({ name, cell, kind, title: cell, connections: {} });
const cells: Record<string, InstanceDto[]> = {
  board: [part('r1', 'resistor', 'passive'), part('u4', 'ram', 'macro'), part('u1', 'cpu', 'module'), part('u9', 'keys', 'module')],
  cpu: [part('core', 'core', 'module')],
  core: [part('decode', 'decoder', 'module'), part('alu', 'alu', 'module'), part('store', 'store', 'module')],
  decoder: [part('control', 'table', 'module'), part('reg', 'flop', 'flop')],
  table: [part('by_OP0_14', 'MUX3', 'gate'), part('by_OP0_17', 'MUX3', 'gate')],
  alu: [part('shifter', 'shifter', 'module'), part('adder', 'adder18', 'module')],
  adder18: [part('fa1', 'fulladder', 'module'), part('fa0', 'fulladder', 'module')],
  fulladder: [part('carry', 'CARRY3', 'gate'), part('sum', 'SUM3', 'gate')],
  // The way to a gate may end at a block that is simulated as a whole.
  store: [part('execute_first', 'memories', 'module'), part('later', 'flops', 'module')],
  memories: [part('sram', 'sram', 'macro')],
  flops: [part('t0', 'DFFE', 'flop'), part('t1', 'DFFE', 'flop')],
  keys: [part('chip', 'keyboard', 'macro')],
};
const load = (name: string) => Promise.resolve({ name, instances: cells[name] } as CellDto);
const findGate = async (top: string, unit: string, from = load) => (await locate(top, unit, from))?.probe ?? null;

it('goes down from the unit to the sum gate of the lowest trit', async () => {
  expect(await findGate('board', 'u1/core/alu', load)).toMatchObject({ path: 'u1/core/alu/adder/fa0/sum', label: 'sum', cell: 'SUM3', title: 'SUM3', kind: 'gate' });
  expect((await findGate('board', '', load))?.path).toBe('u1/core/alu/adder/fa0/sum');
});

it('walks past the buffers that only pass a signal on', async () => {
  const buffered: Record<string, InstanceDto[]> = { ...cells, alu: [part('reset_buffer', 'BUF', 'gate'), part('load_amplifiers', 'BUFx8', 'module'), ...cells.alu!] };
  expect((await findGate('board', 'u1/core/alu', (name) => Promise.resolve({ name, instances: buffered[name] } as CellDto)))?.path).toBe('u1/core/alu/adder/fa0/sum');
});

it('takes a flip-flop where there is no gate, and turns back from a block without an inside', async () => {
  expect(await findGate('board', 'u1/core/store', load)).toMatchObject({ path: 'u1/core/store/later/t0', kind: 'flop' });
});

it('gives up politely', async () => {
  expect(await findGate('board', 'u9', load)).toBeNull();
  expect(await findGate('board', 'u77', load)).toBeNull();
});

it('takes exactly the gate that was selected, with its name and its place', async () => {
  const target = await locate('board', 'u1/core/decode/control/by_OP0_14', load);
  expect(target).toMatchObject({
    path: 'u1/core/decode/control/by_OP0_14',
    label: 'by OP0 14',
    kind: 'gate',
    probe: { path: 'u1/core/decode/control/by_OP0_14', label: 'by OP0 14', place: 'Decode, control' },
    holder: { path: 'u1/core/decode/control', label: 'control', title: 'table' },
  });
  expect((await locate('board', 'u1/core/decode/control/by_OP0_17', load))?.probe?.label).toBe('by OP0 17');
  expect((await locate('board', 'u1/core/decode/reg', load))?.probe).toMatchObject({ kind: 'flop', place: 'Decode' });
});

it('names a selected module and the most telling gate in it', async () => {
  expect(await locate('board', 'u1/core/alu', load)).toMatchObject({ label: 'alu', kind: 'module', holder: { path: 'u1/core/alu' }, probe: { label: 'sum', place: 'ALU, adder, full adder 0' } });
});

it('says why there is no gate', async () => {
  expect(await locate('board', 'u4', load)).toMatchObject({ label: 'U4', kind: 'macro', probe: null, why: 'Simulated as a whole block, without gates' });
  expect(await locate('board', 'u4/row_decoder', load)).toMatchObject({ path: 'u4/row_decoder', label: 'row decoder', kind: 'macro', probe: null, why: 'A block of a diagram, without gates' });
  expect(await locate('board', 'r1', load)).toMatchObject({ probe: null, why: 'A part of the board, without gates' });
  expect(await locate('board', 'u9', load)).toMatchObject({ kind: 'module', probe: null, why: 'Nothing in it is made of gates' });
  expect(await locate('board', 'u1/core/gone', load)).toBeNull();
});

it('shows the memory cell itself when somebody chooses it', async () => {
  const chip: Record<string, InstanceDto[]> = { board: [part('u4', 'RamChip', 'module')], RamChip: [part('cells', 'RamArray', 'macro'), part('one_cell', 'MEMCELL', 'macro')] };
  const from = (name: string) => Promise.resolve({ name, instances: chip[name] } as CellDto);
  expect(await findGate('board', 'u4/one_cell', from)).toMatchObject({ path: 'u4/one_cell', cell: 'MEMCELL' });
  expect(await findGate('board', 'u4/cells', from)).toBeNull();
});
