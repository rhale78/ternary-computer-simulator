import { textValue } from '../ui/nets';

const REGISTERS = ['SP', 'FP', 'Y', 'X', 'A', 'B', 'C', 'D', 'E'];
const CONDITIONS = ['GE', 'NE', 'LE', 'CC', '', 'CS', 'LT', 'EQ', 'GT'];
const SPECIAL = ['SCR1', 'SCR0', 'CAUSE', 'CYC', 'FLAGS', 'EPC', 'EFL', 'IVEC', 'CFG'];

type Kind =
  | 'none' | 'int' | 'sei' | 'mfs' | 'mts' | 'move' | 'one' | 'two' | 'cmp' | 'set' | 'jump' | 'ret' | 'br3' | 'djnz'
  | 'load' | 'store' | 'load at' | 'store at' | 'load after' | 'store after' | 'load before' | 'store before' | 'in' | 'out';

/** The instructions of docs/spec/01-isa.md by operation: name, kind of the operands, and the forms that exist. */
const OPERATIONS: Readonly<Record<number, readonly [string, Kind, string]>> = {
  1: ['NOP', 'none', 'R'], 2: ['HLT', 'none', 'R'], 3: ['INT', 'int', 'I'], 4: ['RETI', 'none', 'R'], [-1]: ['SEI', 'sei', 'R'], [-2]: ['MFS', 'mfs', 'R'], [-3]: ['MTS', 'mts', 'R'],
  5: ['MOV', 'move', 'RIL'], 6: ['ADD', 'two', 'RIL'], 7: ['SUB', 'two', 'RIL'], 8: ['ADC', 'two', 'RIL'], 9: ['SBB', 'two', 'RIL'], 10: ['CMP', 'cmp', 'RIL'],
  11: ['NEG', 'one', 'R'], 12: ['ABS', 'one', 'R'], 13: ['SGN', 'one', 'R'], 14: ['AND', 'two', 'RIL'], 15: ['OR', 'two', 'RIL'], 16: ['XOR', 'two', 'RIL'], 17: ['MSK', 'two', 'RIL'],
  18: ['SHL', 'two', 'RI'], 19: ['SHR', 'two', 'RI'], 20: ['ROL', 'two', 'RI'], 21: ['NTI', 'one', 'R'], 22: ['PTI', 'one', 'R'], 28: ['CNS', 'two', 'RIL'], 29: ['DAA', 'one', 'R'], 30: ['DAS', 'one', 'R'], 31: ['DOT', 'two', 'RIL'], 33: ['MULW', 'two', 'R'], 35: ['DIVM', 'two', 'R'],
  23: ['MUL', 'two', 'RIL'], 24: ['MULH', 'two', 'RIL'], 25: ['DIV', 'two', 'RIL'], 26: ['MOD', 'two', 'RIL'], 27: ['SET', 'set', 'R'],
  [-5]: ['JMP', 'jump', 'RIL'], [-6]: ['CALL', 'jump', 'RIL'], [-7]: ['RET', 'ret', 'R'], [-8]: ['BR3', 'br3', 'L'], [-9]: ['DJNZ', 'djnz', 'IL'],
  [-14]: ['LD', 'load', 'RIL'], [-15]: ['ST', 'store', 'RIL'], [-16]: ['LDT', 'load', 'RIL'], [-17]: ['STT', 'store', 'RIL'],
  [-18]: ['LD', 'load at', 'L'], [-19]: ['ST', 'store at', 'L'], [-20]: ['LDT', 'load at', 'L'], [-21]: ['STT', 'store at', 'L'],
  [-22]: ['SWP', 'load', 'RIL'],
  [-23]: ['LD', 'load after', 'R'], [-24]: ['ST', 'store after', 'R'], [-25]: ['LD', 'load before', 'R'], [-26]: ['ST', 'store before', 'R'],
  [-27]: ['LDT', 'load after', 'R'], [-28]: ['STT', 'store after', 'R'], [-29]: ['LDT', 'load before', 'R'], [-30]: ['STT', 'store before', 'R'],
  [-32]: ['IN', 'in', 'RI'], [-33]: ['OUT', 'out', 'RI'],
};

/** Whether a wire of this name carries instructions when it is 27 trits wide. */
export const carriesInstruction = (name: string): boolean => /INSTR|instruction/i.test(name);

/** Where a jump goes. The bus does not tell the address of the instruction, so the way is counted from its end. */
const to = (offset: number): string => (offset === 0 ? 'to the next instruction' : `to ${Math.abs(offset)} ${offset < 0 ? 'before' : 'after'} the next instruction`);

/**
 * The instruction that 27 trits stand for, highest trit first, written as in the listings. Null when some trits have no
 * valid level or the code is not one of the instructions.
 */
export function instructionText(signs: string): string | null {
  const [high, low, first] = [signs.slice(0, 9), signs.slice(9, 18), signs.slice(18)].map(textValue);
  if (signs.length !== 27 || first == null) {
    return null;
  }
  const at = (from: number, count: number): number => textValue(signs.slice(27 - from - count, 27 - from))!;
  const [form, op, d, s] = [at(8, 1), at(4, 4), at(2, 2), at(0, 2)];
  const known = OPERATIONS[op];
  // The trytes behind a short instruction do not belong to it, so they may be anything.
  if (!known?.[2].includes('RIL'[form + 1]!) || (form >= 0 && low == null) || (form > 0 && high == null)) {
    return null;
  }
  const [name, kind] = known;
  const [rd, rs, cc] = [REGISTERS[d + 4]!, REGISTERS[s + 4]!, CONDITIONS[s + 4]!];
  const short = form < 0;
  const imm = short ? 0 : form === 0 ? low! : low! + high! * 19_683;
  const memory = short ? `[${rs}]` : `[${rs}${imm < 0 ? '' : '+'}${imm}]`;
  switch (kind) {
    case 'none': return name;
    case 'int': return `INT ${imm}`;
    case 'sei': return at(0, 1) > 0 ? 'EI' : 'DI';
    case 'mfs': return `MFS ${rd}, ${SPECIAL[s + 4]!}`;
    case 'mts': return `MTS ${SPECIAL[s + 4]!}, ${rd}`;
    case 'move': return `MOV ${rd}, ${short ? rs : imm}`;
    case 'one': return d === s ? `${name} ${rd}` : `${name} ${rd}, ${rs}`;
    case 'two': return short ? `${name} ${rd}, ${rs}` : d === s ? `${name} ${rd}, ${imm}` : `${name} ${rd}, ${rs}, ${imm}`;
    case 'cmp': return short ? `CMP ${rd}, ${rs}` : `CMP ${rs}, ${imm}`;
    case 'set': return `SET${cc === '' ? 'AL' : cc} ${rd}`;
    case 'jump': return `${cc === '' ? name : name === 'JMP' ? `J${cc}` : `${name}${cc}`} ${short ? `[${rd}]` : to(imm)}`;
    case 'ret': return `RET${cc}`;
    case 'br3': return `BR3 -: ${to(low!)}, +: ${to(high!)}`;
    case 'djnz': return `DJNZ ${rd}, ${to(imm)}`;
    case 'load': return `${name} ${rd}, ${memory}`;
    case 'store': return `${name} ${memory}, ${rd}`;
    case 'load at': return `${name} ${rd}, [${imm}]`;
    case 'store at': return `${name} [${imm}], ${rd}`;
    case 'load after': return op === -23 && rs === 'SP' ? `POP ${rd}` : `${name} ${rd}, [${rs}]+`;
    case 'store after': return `${name} [${rs}]+, ${rd}`;
    case 'load before': return `${name} ${rd}, -[${rs}]`;
    case 'store before': return op === -26 && rs === 'SP' ? `PUSH ${rd}` : `${name} -[${rs}], ${rd}`;
    case 'in': return `IN ${rd}, ${short ? memory : imm}`;
    case 'out': return `OUT ${short ? memory : imm}, ${rd}`;
  }
}
