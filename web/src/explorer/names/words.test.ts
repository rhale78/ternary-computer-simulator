import { describe, expect, it } from 'vitest';
import { tritRoots } from '../layout/netlist';
import { MUX2_9, RIPPLE9, Sketch, SUM, part, trit } from '../layout/fixtures';
import { nameOfTrits, wordsOf } from './words';

describe('names in words', () => {
  it('expands abbreviations and drops underscores', () => {
    expect(wordsOf('CIN')).toBe('carry in');
    expect(wordsOf('next_pc')).toBe('next PC');
    expect(wordsOf('NEXT_PC')).toBe('next PC');
    expect(wordsOf('CC')).toBe('condition');
    expect(wordsOf('rd')).toBe('destination register');
    expect(wordsOf('memory_waits')).toBe('memory waits');
    expect(wordsOf('trap_now')).toBe('trap now');
  });

  it('says which part a pin belongs to', () => {
    expect(wordsOf('fa3.COUT')).toBe('carry out of full adder 3');
    expect(wordsOf('decodeExecute.IMM')).toBe('immediate of decode to execute');
  });

  it('knows that one letter means different things on different wires', () => {
    expect(wordsOf('S', 'flag')).toBe('sign flag');
    expect(wordsOf('S', 'control')).toBe('select');
    expect(wordsOf('RD1', 'data')).toBe('read data 1');
    expect(wordsOf('X_RD', 'address')).toBe('destination register in Execute');
  });

  it('calls the pins of a chip what they do there', () => {
    expect(wordsOf('A', 'address')).toBe('address');
    expect(wordsOf('D', 'data', 'inout')).toBe('data bus');
    expect(wordsOf('D', 'data', 'in')).toBe('new value');
    expect(wordsOf('REG', 'address')).toBe('register number');
    expect(wordsOf('BANK_D', 'data')).toBe('data to store');
    expect(wordsOf('IRQ_KEYBOARD', 'control')).toBe('keyboard interrupt request');
    expect(wordsOf('TX_ON', 'control')).toBe('frame on the outgoing wire');
    expect(wordsOf('RX_ON', 'control')).toBe('frame on the incoming wire');
    expect(wordsOf('STATION')).toBe('station number');
    expect(wordsOf('network_carrier')).toBe('frame on the incoming wire');
  });

  it('calls the pin that chooses a selector input so, whatever kind of wire it is', () => {
    expect(wordsOf('S', 'data', 'in')).toBe('select');
    expect(wordsOf('S', 'data', 'out')).toBe('sum');
    expect(wordsOf('N', 'control')).toBe('places to shift');
    expect(wordsOf('by_N2_1', 'data')).toBe('choice 1 by places to shift 2');
  });

  it('puts "next" and "load" before the thing and does not say it twice', () => {
    expect(wordsOf('NEXT_PC', 'address')).toBe('next PC');
    expect(wordsOf('NEXT_ADDRESS', 'address')).toBe('next address');
    expect(wordsOf('NEXT_BASE', 'address')).toBe('next base');
    expect(wordsOf('NEXT_SOURCE1', 'address')).toBe('next source register 1');
    expect(wordsOf('NEXT', 'address')).toBe('next address');
    expect(wordsOf('cfg_next')).toBe('next configuration');
    expect(wordsOf('epc_load', 'control')).toBe('load trap return address');
    expect(wordsOf('NEXT_IS_LOAD', 'control')).toBe('next is load');
  });

  it('knows flags, stages and operands inside longer names', () => {
    expect(wordsOf('ALU_S', 'flag')).toBe('ALU sign flag');
    expect(wordsOf('NEW_S', 'flag')).toBe('new sign flag');
    expect(wordsOf('c_next', 'flag')).toBe('next carry flag');
    expect(wordsOf('x_writes_rd', 'control')).toBe('writes a register in Execute');
    expect(wordsOf('x_loads', 'control')).toBe('loads in Execute');
    expect(wordsOf('x_a_b')).toBe('X, A or B');
    expect(wordsOf('memory_rd', 'control')).toBe('register written by Memory');
    expect(wordsOf('FORWARD_A', 'control')).toBe('forward to operand A');
    expect(wordsOf('M_MEMORY', 'control')).toBe('memory or port in Memory');
    expect(wordsOf('memory_port', 'control')).toBe('memory port');
    expect(wordsOf('adder_a')).toBe('adder a');
    expect(wordsOf('next_is_load', 'control')).toBe('next is load');
  });

  it('tells what the steps of a table of selectors are', () => {
    expect(wordsOf('by_OP0_6')).toBe('choice 6 by operation 0');
  });
});

describe('the name of some trits', () => {
  const name = (cell: typeof MUX2_9, ...trits: number[]) => nameOfTrits(cell, tritRoots(cell), trits);

  it('counts the trits within the bus', () => {
    const a = MUX2_9.nets!.find((n) => n.name === 'A')!;
    expect(name(MUX2_9, a.offset + 3).text).toBe('input A 3');
    expect(name(MUX2_9, ...Array.from({ length: 9 }, (_, i) => a.offset + i)).text).toBe('input A');
    expect(name(MUX2_9, a.offset + 2, a.offset + 3, a.offset + 4)).toMatchObject({ text: 'input A 2–4', own: 'A[2..4]', low: 2, count: 3 });
  });

  it('prefers a name that a person chose to that of a pin inside', () => {
    const made = MUX2_9.nets!.find((n) => n.name === 't4.Y')!;
    expect(name(MUX2_9, made.offset).text).toBe('output 4');
    const sum = RIPPLE9.nets!.find((n) => n.name === 'fa0.COUT')!;
    expect(name(RIPPLE9, sum.offset).text).toBe('carry out of full adder 0');
  });

  it('knows which of its nets is the select pin, and that the flags are flags', () => {
    const s = new Sketch('MUX3x3_S');
    s.input('S', 1);
    s.input('N', 3);
    const select = s.build();
    expect(name(select, 0).text).toBe('select');
    expect(name(select, 1, 2, 3).text).toBe('input for -');
    const f = new Sketch('FlagRegister');
    f.input('c_next', 1);
    expect(name(f.build(), 0).text).toBe('next carry flag');
    const r = new Sketch('RegisterFile');
    r.input('c', 1);
    expect(name(r.build(), 0).text).toBe('register C');
  });

  it('names the pieces of a wire that was put together', () => {
    const s = new Sketch('Mix');
    const low = s.input('LOW', 3);
    const high = s.input('HIGH', 3);
    s.add(SUM, 'sum', { A: trit(low, 0), B: trit(high, 1) });
    const cell = s.build();
    expect(part(low, 0, 3)).toHaveLength(1);
    expect(name(cell, 0, 1, 2, 3, 4, 5).text).toBe('low + high');
  });
});
