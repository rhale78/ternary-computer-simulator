import { describe, expect, it } from 'vitest';
import { HOST, HOST_FOLDER } from './host';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';

const cell = PARTS['HostBridge']!;
const devices = { ...DEVICES, host: { requestAddress: 5, lastOperation: 'read', lastResult: 81 } };

/** The nets as HostChip.cs wires them. Inside the chip yes is + and no is -. */
function chip(select: number, reg: number, rw: number, ready: number, bus: number, request: number): Levels {
  const yes = (on: boolean): number => (on ? 1 : -1);
  const [mine, writes] = [select > 0, rw < 0 && ready > 0];
  const runs = mine && writes && reg === 0 && bus === 1;
  return {
    SELECT: select, REG: reg, RW: rw, READY: ready, D: bus, CLK: 0, RST: -1, IRQ: -1,
    data_amplifier: bus,
    'access.READ_REQUEST': yes(mine && rw > 0 && reg === 1),
    'access.WRITE_REQUEST': yes(mine && writes && reg === 1),
    'access.WRITE_COMMAND': yes(mine && writes && reg === 0),
    request, FLUSH: yes(runs), folder: yes(runs),
  };
}

const rowsOf = (levels: Levels, block: string): Record<string, string> => {
  const face = HOST.faces(HOST.derive(pinsOf(cell, levels), devices, 'u13'))[block];
  return face?.kind === 'rows' ? Object.fromEntries(face.rows) : {};
};

describe('the block view of the host bridge', () => {
  it('shows on its wires what is on the wires of the circuit', () => {
    const next = dice(13);
    for (let round = 0; round < 300; round++) {
      const levels = chip(next(-1, 1), next(-1, 2), next(-1, 1), next(-1, 1), next(-1, 2), next(-193710244, 193710244));
      const pins = pinsOf(cell, levels);
      const wires = wiresOf(HOST, cell, pins, HOST.derive(pins, devices, 'u13'));
      const pairs = { reads: 'access.READ_REQUEST', takes: 'access.WRITE_REQUEST', ordered: 'access.WRITE_COMMAND', written: 'data_amplifier', request: 'request', done: 'folder', FLUSH: 'FLUSH' };
      for (const [wire, net] of Object.entries(pairs)) {
        expect([wire, wires.value(wire)]).toEqual([wire, levels[net]]);
      }
    }
  });

  it('tells a word for COMMAND that starts a request from one that does not', () => {
    expect(rowsOf(chip(1, 0, -1, 1, 1, 9), 'order_detector')).toEqual({ 'written now': 'yes', starts: 'yes' });
    expect(rowsOf(chip(1, 0, -1, 1, 4, 9), 'order_detector')).toEqual({ 'written now': 'yes', starts: 'no' });
    expect(rowsOf(chip(1, 0, -1, 0, 1, 9), 'order_detector')).toEqual({ 'written now': 'no', starts: 'no' });
  });

  it('names the register, and says when a word comes in', () => {
    expect(rowsOf(chip(1, 1, -1, 1, 7, 9), 'port_decoder')).toEqual({ register: '64 request', now: 'takes a word' });
    expect(rowsOf(chip(1, 1, -1, 1, 7, 9), 'address_register')['next clock']).toBe('takes a word');
    expect(rowsOf(chip(1, 1, 1, 0, 9, 9), 'port_decoder')).toEqual({ register: '64 request', now: 'answers' });
    expect(rowsOf(chip(1, 2, 1, 1, 0, 9), 'port_decoder')).toEqual({ register: 'none', now: 'nothing' });
    expect(rowsOf(chip(-1, 0, 0, 0, 0, 9), 'port_decoder')).toEqual({ register: 'none', now: 'nothing' });
  });

  it('names the last request, in the chip and in the part that did it', () => {
    expect(rowsOf(chip(-1, 0, 0, 0, 0, 9), 'folder')['last request']).toBe('read');
    const part = pinsOf(PARTS['HostFolder']!, { REQUEST: 3000, RUN: 1, DONE: 1 });
    const facts = HOST_FOLDER.derive(part, devices, 'folder');
    expect(facts).toMatchObject({ request: 3000, runs: true });
    expect(HOST_FOLDER.faces(facts)['local_files']).toEqual({ kind: 'driver', on: true });
    const before = HOST_FOLDER.derive(part, { ...DEVICES }, 'folder');
    expect(before.last[0]).toEqual(['last request', 'none yet']);
  });
});
