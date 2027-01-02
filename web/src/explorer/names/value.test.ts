import { describe, expect, it } from 'vitest';
import { formatTrits } from '../../design/number';
import { instructionText } from './instruction';
import { valueFacts } from './value';

const data = { own: 'data_bus', role: 'data', whole: true } as const;
/** Three trytes as they lie on the bus, highest trit first. */
const code = (first: number, second = 0, third = 0): string => formatTrits(third, 9) + formatTrits(second, 9) + formatTrits(first, 9);
const op = (form: number, number: number, rd: number, rs: number): number => form * 6561 + number * 81 + rd * 9 + rs;

describe('the value on a wire', () => {
  it('is a voltage for one trit, and words when nobody or two drive it', () => {
    expect(valueFacts('-', { ...data, role: 'control' }).note).toBe('-5 V');
    expect(valueFacts('~', data).note).toBe('floating: nobody drives it');
    expect(valueFacts('???', data)).toMatchObject({ decimal: null, note: 'has a value that this page does not know' });
    expect(valueFacts('?', data).note).toBe('has a value that this page does not know');
    expect(valueFacts('0~~', data)).toMatchObject({ decimal: null, note: 'trits 0 to 1 floating: nobody drives them' });
    expect(valueFacts('0!0', data).note).toContain('conflict on trit 1');
  });

  it('is a number in three notations', () => {
    expect(valueFacts('+0-', data)).toMatchObject({ decimal: '8', base27: '8', note: null });
  });

  it('takes the data bus apart into trytes and a word', () => {
    expect(valueFacts(code(5, -2, 7), data).parts).toEqual([{ name: 'Trytes 0, 1, 2', text: '5 | -2 | 7' }, { name: 'As a word', text: (5 - 2 * 19_683).toLocaleString('en-US') }]);
  });

  it('keeps its rows when the wire floats, so that a card about it does not change its height', () => {
    const names = (signs: string, about: Parameters<typeof valueFacts>[1]) => valueFacts(signs, about).parts.map(({ name }) => name);
    const address = { own: 'address_bus', role: 'address', whole: true } as const;
    const code = { own: 'INSTR', role: 'data', whole: true } as const;
    for (const [trits, about] of [[27, data], [27, code], [18, data], [18, address]] as const) {
      const still = names('0'.repeat(trits), about);
      expect(still.length).toBeGreaterThan(0);
      expect(names('~'.repeat(trits), about)).toEqual(still);
      expect(names(`~${'+'.repeat(trits - 1)}`, about)).toEqual(still);
      expect(names(`!${'+'.repeat(trits - 1)}`, about)).toEqual(still);
    }
    expect(valueFacts('~'.repeat(18), address).parts).toEqual([{ name: 'Points at', text: 'nothing' }]);
  });

  it('says where an address points', () => {
    expect(valueFacts(formatTrits(-1_594_323, 18), { own: 'address_bus', role: 'address', whole: true }).parts[0]).toMatchObject({ name: 'Points at', text: 'unused ROM' });
  });

  it('reads instructions', () => {
    expect(instructionText(code(op(0, 6, 0, 1), 5))).toBe('ADD A, B, 5');
    expect(instructionText(code(op(-1, 5, -4, -3)))).toBe('MOV SP, FP');
    expect(instructionText(code(op(0, -5, 0, 3), -12))).toBe('JEQ to 12 before the next instruction');
    expect(instructionText(code(op(0, -14, 2, -3), 4))).toBe('LD C, [FP+4]');
    expect(instructionText(code(0))).toBeNull();
  });

  it('knows every instruction of the book, written as in the listings', () => {
    const [R, I, L] = [-1, 0, 1];
    const cases: [string | null, number, number?, number?][] = [
      ['PUSH B', op(R, -26, 1, -4)],
      ['POP B', op(R, -23, 1, -4)],
      ['DIVM B, A', op(R, 35, 1, 0)],
      ['SWP B, [X]', op(R, -22, 1, -1)],
      ['SWP B, [X+7]', op(I, -22, 1, -1), 7],
      ['LD B, [X]+', op(R, -23, 1, -1)],
      ['ST [X]+, B', op(R, -24, 1, -1)],
      ['LD B, -[X]', op(R, -25, 1, -1)],
      ['ST -[X], B', op(R, -26, 1, -1)],
      ['LDT B, [X]+', op(R, -27, 1, -1)],
      ['STT [X]+, B', op(R, -28, 1, -1)],
      ['LDT B, -[X]', op(R, -29, 1, -1)],
      ['STT -[X], B', op(R, -30, 1, -1)],
      ['IN A, 12', op(I, -32, 0, 0), 12],
      ['IN A, [B]', op(R, -32, 0, 1)],
      ['OUT -40, A', op(I, -33, 0, 0), -40],
      ['OUT [B], A', op(R, -33, 0, 1)],
      ['EI', op(R, -1, 0, 1)],
      ['DI', op(R, -1, 0, -1)],
      ['MFS A, CYC', op(R, -2, 0, -1)],
      ['MTS IVEC, A', op(R, -3, 0, 3)],
      ['NEG A', op(R, 11, 0, 0)],
      ['ABS A, B', op(R, 12, 0, 1)],
      ['ADD A, 5', op(I, 6, 0, 0), 5],
      ['CMP B, 5', op(I, 10, 0, 1), 5],
      ['SETLT C', op(R, 27, 2, 2)],
      ['RET', op(R, -7, 0, 0)],
      ['RETNE', op(R, -7, 0, -3)],
      ['CALL to 100 after the next instruction', op(I, -6, 0, 0), 100],
      ['JMP [B]', op(R, -5, 1, 0)],
      ['LD A, [19690]', op(L, -18, 0, 0), 7, 1],
      ['STT [7], A', op(L, -21, 0, 0), 7],
      // These lengths do not exist.
      [null, op(I, 11, 0, 0), 5],
      [null, op(R, -9, 0, 0)],
      [null, op(L, 18, 0, 0), 5],
      [null, op(R, -18, 0, 0)],
      [null, op(I, -8, 0, 0)],
      [null, op(I, 1, 0, 0)],
      [null, op(R, -31, 0, 0)],
    ];
    expect(cases.map(([, first, second, third]) => instructionText(code(first, second, third)))).toEqual(cases.map(([text]) => text));
  });

  it('speaks of one floating trit as one', () => {
    expect(valueFacts('0~0', data).note).toBe('trit 1 floating: nobody drives it');
  });
});
