import { type Moment, type Stage } from './moment';
import { SIGNALS, valueOf, type Signal } from './signals';

/** Operations of the ALU and the multiplier, numbered like the op field of an instruction. */
export const OPERATIONS: Readonly<Record<number, { name: string; sign: string; unary?: boolean }>> = {
  5: { name: 'pass B on', sign: 'B', unary: true },
  6: { name: 'add', sign: '+' },
  7: { name: 'subtract', sign: '−' },
  8: { name: 'add with carry', sign: '+ C +' },
  9: { name: 'subtract with borrow', sign: '+ C −' },
  10: { name: 'compare', sign: '−' },
  11: { name: 'negate', sign: 'NEG', unary: true },
  12: { name: 'absolute value', sign: 'ABS', unary: true },
  13: { name: 'take the sign', sign: 'SGN', unary: true },
  14: { name: 'smaller trit', sign: 'AND' },
  15: { name: 'larger trit', sign: 'OR' },
  16: { name: 'exclusive or', sign: 'XOR' },
  17: { name: 'mask', sign: 'MSK' },
  18: { name: 'shift left', sign: 'SHL' },
  19: { name: 'shift right', sign: 'SHR' },
  20: { name: 'rotate left', sign: 'ROL' },
  21: { name: 'negative inverter', sign: 'NTI', unary: true },
  22: { name: 'positive inverter', sign: 'PTI', unary: true },
  23: { name: 'multiply, low word', sign: '×' },
  24: { name: 'multiply, high word', sign: '× high' },
  25: { name: 'divide', sign: '÷' },
  26: { name: 'remainder', sign: 'mod' },
  28: { name: 'consensus', sign: 'CNS' },
  31: { name: 'multiply trit by trit', sign: 'DOT' },
  29: { name: 'decimal adjust after adding', sign: 'DAA', unary: true },
  30: { name: 'decimal adjust after subtracting', sign: 'DAS', unary: true },
  33: { name: 'multiply, both words', sign: '× wide' },
  35: { name: 'divide, quotient and remainder', sign: '÷ mod' },
};

const WORDS: Readonly<Record<string, string>> = { B: 'pass', '+': 'add', '−': 'sub', '+ C +': 'adc', '+ C −': 'sbb', '×': 'mul', '× high': 'mulh', '÷': 'div', '× wide': 'mulw', '÷ mod': 'divm' };
/** The operation as a short word. A sign would look like the level of the line. */
export function operationWord(value: number): string {
  const operation = OPERATIONS[value];
  return operation?.name === 'compare' ? 'cmp' : operation ? (WORDS[operation.sign] ?? operation.sign.toLowerCase()) : '';
}

export interface ControlLine {
  name: string;
  /** What the line decides. */
  about: string;
  /** What each level says; for wider lines a function of the value. */
  says: Readonly<Record<'-' | '0' | '+', string>> | ((value: number) => string);
  /** Stages that act on it. */
  used: readonly Stage[];
  /** Whether an instruction with these other lines pays attention to it. Without it: whenever it is not at rest. */
  matters?: (read: (name: string) => string) => boolean;
}

const yesNo = (yes: string, no: string) => ({ '+': yes, '-': no, '0': '' }) as const;
const computes = (read: (name: string) => string): boolean =>
  read('RESULT') !== '-' && (read('WRITES_RD') === '+' || read('SETS_FLAGS') === '+' || read('ACCESS') !== '0' || read('WRITES_BASE') === '+');
const accesses = (read: (name: string) => string): boolean => read('ACCESS') !== '0';

/** The lines that leave the control table, in its order. A test holds this list to the ports of the circuit. */
export const CONTROL_LINES: readonly ControlLine[] = [
  { name: 'PORT1', about: 'Which register is operand A', says: { '-': 'the stack pointer', '0': 'the one named in rd', '+': 'the one named in rs' }, used: [1], matters: (read) => read('USES1') === '+' },
  { name: 'USES1', about: 'Operand A is needed', says: yesNo('needed, so its register must be up to date', 'not needed'), used: [1, 2] },
  { name: 'PORT2', about: 'Which register is read second', says: yesNo('the one named in rd', 'the one named in rs'), used: [1], matters: (read) => read('USES2') === '+' },
  { name: 'USES2', about: 'The second register is needed', says: yesNo('needed, so it must be up to date', 'not needed'), used: [1, 2] },
  { name: 'ALU_OP', about: 'What the ALU or the multiplier does', says: (value) => OPERATIONS[value]?.name ?? 'nothing of use', used: [2], matters: computes },
  { name: 'OPERAND_B', about: 'Second input of the ALU', says: { '-': 'a register', '0': 'the constant in the instruction', '+': 'a small step' }, used: [2], matters: computes },
  { name: 'STEP', about: 'The small step', says: (value) => `${value > 0 ? '+' : ''}${value}`, used: [2], matters: (read) => computes(read) && read('OPERAND_B') === '+' },
  { name: 'RESULT', about: 'Whose result counts', says: { '-': 'special register or condition', '0': 'the ALU', '+': 'the multiplier' }, used: [2], matters: (read) => read('WRITES_RD') === '+' && read('ACCESS') !== '+' },
  { name: 'SETS_FLAGS', about: 'S and C', says: yesNo('they change', 'they stay'), used: [2] },
  { name: 'WRITES_RD', about: 'The result goes into rd', says: yesNo('yes', 'no register gets a result'), used: [4] },
  { name: 'WRITES_BASE', about: 'The stepped address goes back', says: yesNo('into the register it came from', 'no'), used: [4] },
  { name: 'ACCESS', about: 'Memory or port', says: { '-': 'write', '0': 'nothing', '+': 'read' }, used: [3] },
  { name: 'SIZE', about: 'How much', says: { '-': 'one tryte', '0': 'a word', '+': 'nothing, but its trits are added up' }, used: [2, 3], matters: (read) => accesses(read) || read('SIZE') === '+' },
  { name: 'MEMORY', about: 'Where', says: yesNo('memory', 'a port'), used: [3], matters: accesses },
  { name: 'ADDRESS_A', about: 'Which address', says: yesNo('operand A as it is', 'the result of the ALU'), used: [2], matters: accesses },
  { name: 'JUMP', about: 'A jump or call', says: yesNo('yes', 'no'), used: [1, 2] },
  { name: 'VIA_REGISTER', about: 'Where the jump goes', says: yesNo('to the address in a register', 'as far from here as the constant says'), used: [1, 2], matters: (read) => read('JUMP') === '+' },
  { name: 'CALL', about: 'A call', says: yesNo('the return address goes to the stack', 'no'), used: [2] },
  { name: 'RET', about: 'A return', says: yesNo('the word from the stack becomes the PC', 'no'), used: [2, 3] },
  { name: 'BR3', about: 'Three-way branch', says: yesNo('the sign flag picks one of three ways', 'no'), used: [2] },
  { name: 'DJNZ', about: 'Count down and jump', says: yesNo('jumps until the count is 0', 'no'), used: [1, 2] },
  { name: 'SET', about: 'Condition or special register', says: yesNo('store whether the condition holds', 'read a special register'), used: [2], matters: (read) => read('RESULT') === '-' && read('WRITES_RD') === '+' },
  { name: 'INT', about: 'Software trap', says: yesNo('calls the operating system', 'no'), used: [2] },
  { name: 'ILLEGAL', about: 'Not an instruction', says: yesNo('trap to vector -1', 'it is one'), used: [2] },
  { name: 'RETI', about: 'Return from a trap', says: yesNo('PC and flags come back', 'no'), used: [2] },
  { name: 'SEI', about: 'Interrupt switch', says: yesNo('interrupts are switched on or off', 'stays'), used: [2] },
  { name: 'MTS', about: 'Write a special register', says: yesNo('yes', 'no'), used: [2] },
  { name: 'HALT', about: 'Sleep', says: yesNo('until an interrupt comes', 'no'), used: [2] },
];

const HOLDERS = ['', 'core/decode', 'core/decodeExecute', 'core/executeMemory', 'core/memoryWriteback'] as const;
const known: ReadonlySet<string> = new Set(SIGNALS);

/** The net that carries a control line in one stage, or null where it has ended. */
export function lineSignal(name: string, stage: Stage): Signal | null {
  if (stage === 0) {
    return null;
  }
  if (stage === 1 && (name === 'PORT1' || name === 'PORT2')) {
    return `core/decode/control.${name}`;
  }
  // Beyond Execute, RESULT is the name of the value and no longer that of the line that chose it.
  if (stage > 2 && name === 'RESULT') {
    return null;
  }
  const signal = `${HOLDERS[stage]}.${name}`;
  return known.has(signal) ? (signal as Signal) : null;
}

export function meaningOf(line: ControlLine, level: string): string {
  const value = valueOf(level);
  if (value === null) {
    return 'no valid level';
  }
  return typeof line.says === 'function' ? line.says(value) : line.says[level as '-' | '0' | '+'];
}

export interface LineState {
  line: ControlLine;
  signal: Signal;
  level: string;
  meaning: string;
  /** This instruction pays attention to it. */
  matters: boolean;
  /** Its level is not the one before the last step. */
  changed: boolean;
}

/** The control lines of the instruction in one stage. In Memory and Writeback only a few are left. */
export function linesIn(stage: Stage, now: Moment, before: Moment | null): LineState[] {
  // Where a line has ended, the others are judged as if it were at rest.
  const read = (name: string): string => {
    const signal = lineSignal(name, stage);
    return signal ? now.levels[signal] : name === 'RESULT' || name === 'ACCESS' ? '0' : '-';
  };
  return CONTROL_LINES.flatMap((line) => {
    const signal = lineSignal(line.name, stage);
    if (!signal) {
      return [];
    }
    const level = now.levels[signal];
    const matters = line.matters ? line.matters(read) : level !== '-' && !(line.name === 'ACCESS' && level === '0');
    return [{ line, signal, level, meaning: meaningOf(line, level), matters, changed: before !== null && before.levels[signal] !== level }];
  });
}
