import { describe, expect, it } from 'vitest';
import type { OsBlock, Status } from '../net/protocol';
import { gateNote, honestLine, inSlots, momentOf, placeOf, stopReason } from './moment';

export const status: Status = {
  powered: true,
  running: true,
  stop: null,
  clockHz: 5_000_000,
  actualHz: 5_000_000,
  instructionsPerSecond: 2_100_000,
  engine: 'auto',
  engineNow: 'fast',
  circuitShare: 0,
  phase: 0,
  halted: false,
  recording: false,
  features: { pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true, waitStates: 2, fastAdder: false, largeCache: false },
  clock: { sync: 'second', ahead: 0 },
  designHash: 'x',
  cycles: 1_234_567,
  instructions: 600_000,
  program: { pid: 4, name: 'EDIT.EXE', path: 'C:\\BIN\\EDIT.EXE', console: 0 },
  where: { address: 100, text: 'ADD A, 1', symbol: 'main', offset: 14, file: 'hello.c', line: 12, source: '    count = count + 1;', unit: 'u1/core/execute/alu', unitText: '41 + 1 = 42', busText: 'reads 81 from RAM', busNote: '', stage: '' },
  bare: null,
  voices: [],
};
const idle: Partial<Status> = { running: false, stop: { kind: 'pause', text: 'Paused' } };

describe('honestLine', () => {
  it.each<[string, Partial<Status>, string]>([
    ['nobody watches', {}, 'TernDOS runs at 5 MHz on the fast engine. No circuit is being computed right now.'],
    ['a burst per frame', { engineNow: 'mixed', circuitShare: 0.00248 }, 'TernDOS runs at 5 MHz on the fast engine; 12,400 cycles per second are computed gate by gate and shown here.'],
    ['gates only', { engineNow: 'gates', circuitShare: 1, clockHz: 200_000, actualHz: 200_000 }, 'Every cycle is computed gate by gate, at 200 kHz.'],
    ['transistors', { engineNow: 'transistors', circuitShare: 1, clockHz: 10, actualHz: 10 }, 'Every cycle is computed transistor by transistor, at 10 Hz. TernDOS needs about 5,000 cycles for one key press, which takes 8 minutes now.'],
    ['too fast', { clockHz: 100_000_000, actualHz: 34_000_000 }, 'TernDOS runs at 34 MHz on the fast engine. No circuit is being computed right now. 100 MHz is more than this computer can do.'],
    ['at full speed', { clockHz: 0, actualHz: 34_000_000 }, 'TernDOS runs at 34 MHz on the fast engine, as fast as this computer can. No circuit is being computed right now.'],
    ['off', { powered: false }, 'The computer is off.'],
    ['paused on the fast engine', idle, 'Stopped at cycle 1,234,567. The fast engine got here; circuit views show the last state they computed.'],
    ['off while the system is built', { powered: false, running: false, stop: { kind: 'poweroff', text: 'The system is being prepared.' } }, 'The system is being prepared.'],
    ['stopped by a breakpoint', { ...idle, stop: { kind: 'breakpoint', text: 'Breakpoint at main+14' } }, 'Stopped at cycle 1,234,567: Breakpoint at main+14. The fast engine got here; circuit views show the last state they computed.'],
    ['too slow to use', { engineNow: 'gates', circuitShare: 1, clockHz: 10, actualHz: 10 }, 'Every cycle is computed gate by gate, at 10 Hz. TernDOS needs about 5,000 cycles for one key press, which takes 8 minutes now.'],
    ['slow', { engineNow: 'gates', circuitShare: 1, clockHz: 1000, actualHz: 1000 }, 'Every cycle is computed gate by gate, at 1 kHz. TernDOS needs about 5,000 cycles for one key press, which takes 5 seconds now.'],
    ['paused in circuits', { ...idle, engineNow: 'gates' }, 'Stopped at cycle 1,234,567. Every circuit you see was computed gate by gate.'],
  ])('%s', (_, change, text) => {
    expect(honestLine({ ...status, ...change }, true)).toBe(text);
  });

  it('does not speak of TernDOS on the bare machine', () => {
    const bare = { name: 'ADD.ASM', path: 'BARE\\ADD.ASM', base: 1000, size: 17, start: 1000, stack: 1000, wasOn: true, from: 'memory' as const };
    expect(honestLine({ ...status, bare }, true)).toMatch(/^ADD.ASM runs at/);
    expect(momentOf({ ...status, bare }).screen).toBe('ADD.ASM, without TernDOS');
    expect(honestLine({ ...status, bare, engineNow: 'gates', actualHz: 10 }, true)).not.toContain('TernDOS');
  });

  it('admits a lost connection', () => {
    expect(honestLine(status, false)).toBe('No connection to the simulator. What you see is the last picture it sent.');
    expect(honestLine(null, false)).toBe('No connection to the simulator.');
  });
});

describe('the numbers of the honest line', () => {
  it('get room of their own, so that the words stay where they are', () => {
    expect(inSlots('It runs at 4.98 MHz; 12,400 cycles per second are shown here.')).toEqual([
      { text: 'It runs at ', room: 0 }, { text: '4.98 MHz', room: 7.5 }, { text: '; ', room: 0 }, { text: '12,400', room: 7 }, { text: ' cycles per second are shown here.', room: 0 },
    ]);
    const words = (text: string) => inSlots(text).map(({ text: part, room }) => (room === 0 ? part : room));
    expect(words('at 5 MHz; 9,998 cycles per second')).toEqual(words('at 850 kHz; 12,400 cycles per second'));
    // A step does not make a long count longer, so that needs no more room than it has.
    expect(words('Stopped at cycle 1,234,567.')).toEqual(['Stopped at cycle ', 8, '.']);
    // Numbers that only change with the words around them need none.
    expect(words('Stopped at cycle 12: Breakpoint at main+14.')).toEqual(['Stopped at cycle ', 2, ': Breakpoint at main+14.']);
    expect(words('The computer is off.')).toEqual(['The computer is off.']);
  });
});

describe('momentOf', () => {
  it('describes one moment on every level', () => {
    expect(momentOf(status)).toEqual({
      screen: 'EDIT.EXE on console 1',
      c: { code: 'count = count + 1;', place: 'hello.c 12' },
      assembly: { code: 'ADD A, 1', place: 'main+14' },
      board: 'CPU reads 81 from RAM',
      cpu: '41 + 1 = 42',
    });
  });

  it('names the pipeline stage while circuits run, and says why the bus is quiet', () => {
    const where = { ...status.where, stage: 'memory' as const, unitText: 'word 42 has arrived', busText: '', busNote: 'the data cache has the answer' };
    expect(momentOf({ ...status, where }).cpu).toBe('Memory: word 42 has arrived');
    expect(momentOf({ ...status, where }).board).toBe('The bus is quiet: the data cache has the answer');
    expect(momentOf({ ...status, where: { ...where, busNote: '' } }).board).toBe('The bus is quiet');
    const asleep = { ...where, unitText: 'waiting for an interrupt', busNote: '' };
    expect(momentOf({ ...status, halted: true, where: asleep }).cpu).toBe('Waiting for an interrupt');
    // The CPU still counts as asleep in the cycle in which the interrupt is in Execute.
    const woken = { ...asleep, stage: 'execute' as const, unitText: 'an interrupt takes the place of this instruction' };
    expect(momentOf({ ...status, halted: true, where: woken }).cpu).toBe('An interrupt takes the place of this instruction');
  });

  it('says so when there is no C behind the instruction', () => {
    const where = { ...status.where, file: 'bios.asm', source: 'ADD A, 1' };
    expect(momentOf({ ...status, where }).c).toEqual({ code: '', place: 'Written in assembly, no C here' });
    expect(momentOf({ ...status, where: { ...where, file: null, source: null } }).c.place).toBe('No source is known here');
  });

  it('names the start-up phase when no program runs', () => {
    expect(momentOf({ ...status, program: null }).screen).toBe('Starting up');
    expect(momentOf({ ...status, powered: false }).screen).toBe('Switched off');
  });

  it('names the program on the visible console, not the one that has the CPU at the moment', () => {
    const os = {
      ready: true,
      processes: [{ pid: 2, name: 'COMMAND' }, { pid: 4, name: 'EDIT.EXE' }],
      consoles: [{ index: 0, foreground: 4, visible: false }, { index: 1, foreground: 2, visible: true }],
    } as unknown as OsBlock;
    expect(momentOf(status, os).screen).toBe('COMMAND on console 2');
    expect(momentOf(status, { ...os, ready: false }).screen).toBe('EDIT.EXE on console 1');
  });

  it('starts the line of the processor like a sentence', () => {
    expect(momentOf({ ...status, where: { ...status.where, unitText: 'copies SP into A' } }).cpu).toBe('Copies SP into A');
  });

  it('describes waiting as waiting', () => {
    const where = { ...status.where, unitText: 'waiting for an interrupt', busText: '' };
    expect(momentOf({ ...status, halted: true, where }).cpu).toBe('Waiting for an interrupt');
    expect(momentOf({ ...status, halted: true, where }).board).toBe('The bus is quiet');
  });
});

it('writes a place as symbol plus offset, or as an address', () => {
  expect(placeOf({ ...status.where, offset: 0 })).toBe('main');
  expect(placeOf({ ...status.where, symbol: null })).toBe('at 100');
});

it('claims no activity while the power is off', () => {
  const off = { ...status, powered: false, running: false, where: { ...status.where, text: 'switched off', file: null, source: null, unitText: '', busText: '' } };
  expect(momentOf(off)).toEqual({
    screen: 'Switched off',
    c: { code: '', place: 'No power' },
    assembly: { code: '', place: 'No power' },
    board: 'No power',
    cpu: 'No power',
  });
});

it('says why no gate is on show, and null when one can be', () => {
  expect(gateNote(status)).toBeNull();
  expect(gateNote({ ...status, engine: 'fast' })).toBe('The fast engine computes no gates');
  expect(gateNote({ ...status, powered: false })).toBe('No power');
  expect(gateNote(null)).toBe('No signal');
});

it('gives the reason for a stop only when the user did not ask for it', () => {
  expect(stopReason({ ...status, stop: { kind: 'pause', text: 'Paused' } })).toBeNull();
  expect(stopReason({ ...status, stop: { kind: 'step', text: 'One instruction' } })).toBeNull();
  expect(stopReason({ ...status, stop: { kind: 'trap', text: 'Trap -2 at main+3' } })).toBe('Trap -2 at main+3');
});
