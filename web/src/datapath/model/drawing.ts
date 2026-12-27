import { constantsOf, num, occupied, on, trit, type Moment, type Stage } from './moment';
import { fateOf } from './flow';
import { linesIn } from './control';
import type { Signal } from './signals';

/** The plan of the drawing, in its own units: five columns, the stage registers as bars between them. */
export const SHEET = { width: 1240, height: 560 };
export const COLUMNS: readonly { x: number; width: number }[] = [
  { x: 6, width: 192 },
  { x: 222, width: 206 },
  { x: 452, width: 446 },
  { x: 922, width: 136 },
  { x: 1082, width: 152 },
];
/** The bars between the stages; a gap lets the ways back to Fetch pass. */
export const BARS = [
  { part: 'core/fetchDecode', x: 200, title: 'Fetch to Decode: the instruction register', reads: 1 as Stage },
  { part: 'core/decodeExecute', x: 430, title: 'Decode to Execute', reads: 2 as Stage },
  { part: 'core/executeMemory', x: 900, title: 'Execute to Memory', reads: 3 as Stage },
  { part: 'core/memoryWriteback', x: 1060, title: 'Memory to Writeback', reads: 4 as Stage },
] as const;
export const BAR_WIDTH = 20;

export type Point = readonly [number, number];

export interface Wire {
  id: string;
  points: readonly Point[];
  signal: Signal | ((moment: Moment) => Signal);
  /** The stage whose instruction uses the wire. It gives the colour. */
  stage: Stage;
  used: (moment: Moment) => boolean;
  /** What travels here, for the pointer. */
  about: string;
  /** Where the value of a used line is written, if there is room for it, with a name before it if that fits as well. */
  tag?: { x: number; y: number; name?: string; room: number };
  /** Only drawn while used. */
  shy?: boolean;
}

export interface Selector {
  id: string;
  part: string;
  title: string;
  /** Corner points of the trapezoid. */
  shape: readonly Point[];
  inputs: readonly { at: Point; name: string; signal: Signal | ((moment: Moment) => Signal); chosen: (moment: Moment) => boolean }[];
  out: Point;
  output: Signal;
  used: (moment: Moment) => boolean;
  /** The line that chooses, written beside the selector. */
  select?: { signal: Signal; x: number; y: number };
  stage: Stage;
}

const is = (signal: Signal) => (moment: Moment): boolean => on(moment, signal);
const at = (signal: Signal, sign: string) => (moment: Moment): boolean => trit(moment, signal) === sign;
const both = (...tests: ((moment: Moment) => boolean)[]) => (moment: Moment): boolean => tests.every((test) => test(moment));
const not = (test: (moment: Moment) => boolean) => (moment: Moment): boolean => !test(moment);
const leaves = (stage: Stage) => (moment: Moment): boolean => fateOf(moment, stage) === 'moves';

export const inExecute = is('core/execute.LIVE');
/** The ALU works for this instruction, for a result, an address or the flags. */
export const usesAlu = both(inExecute, (moment) => linesIn(2, moment, null).some((state) => state.line.name === 'ALU_OP' && state.matters), not(at('core/decodeExecute.RESULT', '+')));
export const multiplies = both(inExecute, at('core/decodeExecute.RESULT', '+'), is('core/decodeExecute.WRITES_RD'));
/** The multiplier takes its operands in its first cycle only. */
export const feeds = both(multiplies, is('core/execute/muldiv/control.LOAD'));
export const works = (moment: Moment): boolean => usesAlu(moment) || feeds(moment);
export const accesses = both(inExecute, not(at('core/decodeExecute.ACCESS', '0')));
export const usesA = both(inExecute, is('core/decodeExecute.USES1'), (moment) => !multiplies(moment) || feeds(moment));
export const usesB = both(inExecute, is('core/decodeExecute.USES2'), (moment) => !multiplies(moment) || feeds(moment));
const jumps = both(inExecute, is('core/execute.TAKEN'));
export const constantJump = both(jumps, not(both(is('core/decodeExecute.JUMP'), is('core/decodeExecute.VIA_REGISTER'))));

const decoding = (moment: Moment): boolean => occupied(moment, 1);
/** The predictor works out a target. Without an instruction in Decode its outputs mean nothing. */
export const guesses = both(decoding, is('core/predictor.TAKE'));
export const returning = is('core/fetch.RETURN');
export const redirected = both(is('core/fetch.REDIRECT'), not(returning));
export const guessed = both(is('core/fetch.PREDICT'), not(returning), not(is('core/fetch.REDIRECT')));
const goesOn = both(not(returning), not(is('core/fetch.REDIRECT')), not(is('core/fetch.PREDICT')));
const pcMoves = is('core/fetch/pc.EN');

const late = (operand: 1 | 2) => (moment: Moment): Signal => (on(moment, `core/hazards.STEPPED${operand}`) ? 'core/memoryWriteback.RESULT' : 'core/writeback.VALUE');
const fromMemory = (operand: 1 | 2) => at(`core/hazards.FORWARD${operand}`, '+');
const fromWriteback = (operand: 1 | 2) => at(`core/hazards.FORWARD${operand}`, '-');
const fromRegister = (operand: 1 | 2) => at(`core/hazards.FORWARD${operand}`, '0');
const stepped = (operand: 1 | 2) => is(`core/hazards.STEPPED${operand}`);

export const loads = both((moment) => occupied(moment, 3), at('core/executeMemory.ACCESS', '+'));
export const stores = both((moment) => occupied(moment, 3), at('core/executeMemory.ACCESS', '-'));
const passes = both((moment) => occupied(moment, 3), (moment) => (on(moment, 'core/executeMemory.WRITES_RD') && !loads(moment)) || on(moment, 'core/executeMemory.WRITES_BASE'));

const specialOrCondition = (moment: Moment): Signal => (on(moment, 'core/decodeExecute.SET') ? 'core/execute.RESULT_WORD' : 'core/special.READ');

export const SELECTORS: readonly Selector[] = [
  {
    id: 'pc', part: 'core/fetch', title: 'Selectors in front of the program counter: the oldest instruction that wants to jump wins', stage: 0,
    shape: [[16, 194], [192, 194], [160, 220], [48, 220]],
    inputs: [
      { at: [36, 194], name: 'next', signal: 'core/fetch.NEXT', chosen: goesOn },
      { at: [84, 194], name: 'return', signal: 'core/fetch.RETURN_TO', chosen: returning },
      { at: [128, 194], name: 'jump', signal: 'core/fetch.TARGET', chosen: redirected },
      { at: [172, 194], name: 'guess', signal: 'core/fetch.PREDICTED', chosen: guessed },
    ],
    out: [104, 220], output: 'core/fetch/pc.D', used: pcMoves,
  },
  ...([1, 2] as const).map((operand): Selector => {
    const y = operand === 1 ? 336 : 398;
    return {
      id: `forward${operand}`, part: 'core/execute/operands', title: `Newest value of operand ${operand === 1 ? 'A' : 'B'}: from Memory, from the registers or from Writeback`, stage: 2,
      shape: [[492, y - 26], [514, y - 16], [514, y + 16], [492, y + 26]],
      inputs: [
        { at: [492, y - 16], name: 'Memory', signal: 'core/executeMemory.RESULT', chosen: fromMemory(operand) },
        { at: [492, y], name: 'register', signal: operand === 1 ? 'core/decodeExecute.A' : 'core/decodeExecute.B', chosen: fromRegister(operand) },
        { at: [492, y + 16], name: 'Writeback', signal: late(operand), chosen: fromWriteback(operand) },
      ],
      out: [514, y], output: operand === 1 ? 'core/execute/operands.LEFT' : 'core/execute/operands.SECOND', used: operand === 1 ? usesA : usesB,
      select: { signal: `core/hazards.FORWARD${operand}`, x: 503, y: y - 27 },
    };
  }),
  {
    id: 'operandB', part: 'core/execute/operands', title: 'Second input of the ALU: the constant, a register or a small step', stage: 2,
    shape: [[600, 370], [622, 382], [622, 414], [600, 426]],
    inputs: [
      { at: [600, 382], name: 'constant', signal: 'core/decodeExecute.IMM', chosen: at('core/decodeExecute.OPERAND_B', '0') },
      { at: [600, 398], name: 'register', signal: 'core/execute/operands.SECOND', chosen: at('core/decodeExecute.OPERAND_B', '-') },
      { at: [600, 414], name: 'step', signal: 'core/decodeExecute.STEP', chosen: at('core/decodeExecute.OPERAND_B', '+') },
    ],
    out: [622, 398], output: 'core/execute/operands.RIGHT', used: works, select: { signal: 'core/decodeExecute.OPERAND_B', x: 611, y: 371 },
  },
  {
    id: 'address', part: 'core/execute', title: 'Address for Memory: operand A as it is, or what the ALU worked out', stage: 2,
    shape: [[836, 280], [852, 290], [852, 318], [836, 328]],
    inputs: [
      { at: [836, 292], name: 'A', signal: 'core/execute/operands.LEFT', chosen: is('core/decodeExecute.ADDRESS_A') },
      { at: [836, 316], name: 'ALU', signal: 'core/execute/alu.Y', chosen: not(is('core/decodeExecute.ADDRESS_A')) },
    ],
    out: [852, 304], output: 'core/execute.ADDRESS', used: accesses, select: { signal: 'core/decodeExecute.ADDRESS_A', x: 845, y: 281 },
  },
  {
    id: 'result', part: 'core/execute/result', title: 'Result: from the ALU, the multiplier or a special register', stage: 2,
    shape: [[836, 350], [856, 366], [856, 456], [836, 480]],
    inputs: [
      { at: [836, 368], name: 'ALU', signal: 'core/execute/alu.Y', chosen: at('core/decodeExecute.RESULT', '0') },
      { at: [836, 452], name: 'multiplier', signal: 'core/execute/muldiv.Y', chosen: at('core/decodeExecute.RESULT', '+') },
      { at: [836, 470], name: 'special', signal: specialOrCondition, chosen: at('core/decodeExecute.RESULT', '-') },
    ],
    out: [856, 411], output: 'core/execute.RESULT_WORD', used: (moment) => on(moment, 'core/execute.DO_WRITE_RD') || on(moment, 'core/execute.DO_WRITE_BASE'),
    select: { signal: 'core/decodeExecute.RESULT', x: 847, y: 352 },
  },
  {
    id: 'writeback', part: 'core/writeback', title: 'Value for the register: loaded from memory or computed', stage: 4,
    shape: [[1102, 316], [1122, 330], [1122, 410], [1102, 424]],
    inputs: [
      { at: [1102, 330], name: 'loaded', signal: 'core/memoryWriteback.LOADED', chosen: is('core/memoryWriteback.IS_LOAD') },
      { at: [1102, 411], name: 'computed', signal: 'core/memoryWriteback.RESULT', chosen: not(is('core/memoryWriteback.IS_LOAD')) },
    ],
    out: [1122, 370], output: 'core/writeback.VALUE', used: is('core/memoryWriteback.WRITES_RD'), select: { signal: 'core/memoryWriteback.IS_LOAD', x: 1113, y: 319 },
  },
];

export const WIRES: readonly Wire[] = [
  // Fetch
  { id: 'next-loop', points: [[36, 338], [14, 338], [14, 182], [36, 182], [36, 194]], signal: 'core/fetch.NEXT', stage: 0, used: both(goesOn, pcMoves), about: 'Address of the following instruction, back to the PC' },
  { id: 'next-bar', points: [[14, 338], [14, 490], [200, 490]], signal: 'core/fetch.NEXT', stage: 0, used: leaves(0), about: 'Address of the following instruction. Jumps count from it, and calls save it', tag: { x: 22, y: 484, name: 'next address', room: 172 } },
  { id: 'mux-pc', points: [[104, 220], [104, 236]], signal: 'core/fetch/pc.D', stage: 0, used: pcMoves, about: 'What the PC becomes at the next clock edge' },
  { id: 'pc-bar', points: [[190, 260], [200, 260]], signal: 'core/fetch.PC', stage: 0, used: leaves(0), about: 'Address of the instruction, which travels with it' },
  { id: 'pc-adder', points: [[70, 284], [70, 318]], signal: 'core/fetch.PC', stage: 0, used: both(goesOn, pcMoves), about: 'The PC on its way to the adder' },
  { id: 'pc-cache', points: [[150, 284], [150, 392]], signal: 'core/fetch.ADDRESS', stage: 0, used: is('core/fetch.READ'), about: 'Address that Fetch reads' },
  { id: 'length', points: [[90, 392], [90, 358]], signal: 'core/fetch/adder.CIN', stage: 0, used: both(goesOn, pcMoves), about: 'The top trit of the first tryte says how long the instruction is: 2 + form' },
  { id: 'instruction', points: [[192, 427], [200, 427]], signal: 'core/fetch.INSTR', stage: 0, used: leaves(0), about: 'Three trytes, as many as an instruction can have' },
  // Decode
  { id: 'to-decoder', points: [[220, 95], [228, 95]], signal: 'core/fetchDecode.INSTR', stage: 1, used: (moment) => occupied(moment, 1), about: 'Operation and form of the instruction, for the decoder' },
  { id: 'next-predictor', points: [[220, 208], [250, 208]], signal: 'core/fetchDecode.NEXT', stage: 1, used: guesses, about: 'Address after this instruction. The target of a jump is counted from here' },
  { id: 'to-constant', points: [[220, 270], [270, 270]], signal: 'core/fetchDecode.INSTR', stage: 1, used: (moment) => occupied(moment, 1) && constantsOf(moment, 'core/fetchDecode.INSTR') > 0, about: 'The trytes behind the first one are the constant' },
  { id: 'constant-predictor', points: [[300, 252], [300, 234]], signal: 'core/decode.IMM', stage: 1, used: guesses, about: 'How far the jump goes' },
  { id: 'guess', points: [[335, 194], [335, 178], [172, 178], [172, 194]], signal: 'core/fetch.PREDICTED', stage: 1, used: is('core/fetch.PREDICT'), about: 'Target that the predictor guesses, on its way to the PC', tag: { x: 232, y: 174, name: 'guess', room: 190 } },
  { id: 'read1', points: [[220, 336], [262, 336]], signal: 'core/decode.SOURCE1', stage: 1, used: both(decoding, is('core/decode.USES1')), about: 'Number of the first register to read' },
  { id: 'read2', points: [[220, 398], [262, 398]], signal: 'core/decode.SOURCE2', stage: 1, used: both(decoding, is('core/decode.USES2')), about: 'Number of the second register to read' },
  { id: 'constant-bar', points: [[420, 270], [430, 270]], signal: 'core/decode.IMM', stage: 1, used: (moment) => leaves(1)(moment) && constantsOf(moment, 'core/fetchDecode.INSTR') > 0, about: 'The constant, widened to a word' },
  { id: 'a-bar', points: [[420, 336], [430, 336]], signal: 'core/registers.RD1', stage: 1, used: both(leaves(1), is('core/decode.USES1')), about: 'Content of the first register' },
  { id: 'b-bar', points: [[420, 398], [430, 398]], signal: 'core/registers.RD2', stage: 1, used: both(leaves(1), is('core/decode.USES2')), about: 'Content of the second register' },
  { id: 'control-bar', points: [[424, 95], [430, 95]], signal: 'core/decode.ALU_OP', stage: 1, used: leaves(1), about: 'All control lines leave the decoder here and travel with the instruction' },
  // Execute
  { id: 'next-branch', points: [[450, 214], [640, 214]], signal: 'core/decodeExecute.NEXT', stage: 2, used: both(inExecute, (moment) => constantJump(moment) || on(moment, 'core/decodeExecute.CALL')), about: 'Address after this instruction', tag: { x: 458, y: 208, name: 'next address', room: 178 } },
  { id: 'constant', points: [[450, 270], [580, 270], [580, 382], [600, 382]], signal: 'core/decodeExecute.IMM', stage: 2, used: both(works, at('core/decodeExecute.OPERAND_B', '0')), about: 'The constant of the instruction', tag: { x: 458, y: 264, name: 'constant', room: 118 } },
  { id: 'constant-branch', points: [[450, 270], [580, 270], [580, 236], [640, 236]], signal: 'core/decodeExecute.IMM', stage: 2, used: constantJump, about: 'How far the jump goes, counted from the next instruction', tag: { x: 458, y: 264, name: 'constant', room: 118 } },
  { id: 'a', points: [[450, 336], [492, 336]], signal: 'core/decodeExecute.A', stage: 2, used: both(usesA, fromRegister(1)), about: 'Operand A as Decode read it' },
  { id: 'b', points: [[450, 398], [492, 398]], signal: 'core/decodeExecute.B', stage: 2, used: both(usesB, fromRegister(2)), about: 'Operand B as Decode read it' },
  { id: 'left', points: [[514, 336], [708, 336]], signal: 'core/execute/operands.LEFT', stage: 2, used: both(usesA, not(both(accesses, is('core/decodeExecute.ADDRESS_A'), not(is('core/decodeExecute.WRITES_BASE'))))), about: 'Newest value of operand A', tag: { x: 598, y: 330, name: 'A', room: 88 } },
  { id: 'left-address', points: [[690, 336], [690, 292], [836, 292]], signal: 'core/execute/operands.LEFT', stage: 2, used: both(accesses, is('core/decodeExecute.ADDRESS_A')), about: 'Operand A as the address, before the step' },
  { id: 'left-multiplier', points: [[690, 336], [690, 446], [704, 446]], signal: 'core/execute/operands.LEFT', stage: 2, used: feeds, about: 'First factor, or what is to be divided' },
  { id: 'second', points: [[514, 398], [600, 398]], signal: 'core/execute/operands.SECOND', stage: 2, used: both(works, at('core/decodeExecute.OPERAND_B', '-')), about: 'Newest value of the second register', tag: { x: 526, y: 414, name: 'B', room: 74 } },
  { id: 'store', points: [[520, 398], [520, 506], [900, 506]], signal: 'core/execute.STORE', stage: 2, used: at('core/execute.DO_ACCESS', '-'), about: 'Value for memory. For a call it is the return address', tag: { x: 530, y: 500, name: 'to store', room: 155 } },
  { id: 'right', points: [[622, 398], [712, 398]], signal: 'core/execute/operands.RIGHT', stage: 2, used: usesAlu, about: 'Second input of the ALU', tag: { x: 626, y: 414, room: 62 } },
  { id: 'right-multiplier', points: [[622, 398], [698, 398], [698, 460], [704, 460]], signal: 'core/execute/operands.RIGHT', stage: 2, used: feeds, about: 'Second factor, or the divisor' },
  { id: 'alu-result', points: [[790, 368], [836, 368]], signal: 'core/execute/alu.Y', stage: 2, used: (moment) => usesAlu(moment) && at('core/decodeExecute.RESULT', '0')(moment) && (on(moment, 'core/execute.DO_WRITE_RD') || on(moment, 'core/execute.DO_WRITE_BASE')), about: 'What the ALU worked out' },
  { id: 'alu-address', points: [[790, 368], [812, 368], [812, 316], [836, 316]], signal: 'core/execute/alu.Y', stage: 2, used: both(accesses, not(is('core/decodeExecute.ADDRESS_A'))), about: 'The address that the ALU worked out' },
  { id: 'multiplier-result', points: [[790, 452], [836, 452]], signal: 'core/execute/muldiv.Y', stage: 2, used: both(multiplies, not(is('core/execute.BUSY'))), about: 'Product, quotient or remainder' },
  { id: 'special-result', points: [[800, 488], [820, 488], [820, 470], [836, 470]], signal: specialOrCondition, stage: 2, used: both(inExecute, is('core/decodeExecute.WRITES_RD'), at('core/decodeExecute.RESULT', '-')), about: 'A special register, or 1 for a condition that holds and 0 for one that fails' },
  { id: 'result', points: [[856, 411], [900, 411]], signal: 'core/execute.RESULT_WORD', stage: 2, used: (moment) => leaves(2)(moment) && (on(moment, 'core/execute.DO_WRITE_RD') || on(moment, 'core/execute.DO_WRITE_BASE')), about: 'The result of Execute' },
  { id: 'address', points: [[852, 304], [900, 304]], signal: 'core/execute.ADDRESS', stage: 2, used: accesses, about: 'Address for Memory' },
  { id: 'jump', points: [[720, 196], [720, 164], [128, 164], [128, 194]], signal: 'core/fetch.TARGET', stage: 2, used: is('core/fetch.REDIRECT'), about: 'Where Execute sends the PC: jump target, trap handler, or back from a trap', tag: { x: 458, y: 160, name: 'jump target', room: 250 } },
  // Memory
  { id: 'memory-address', points: [[920, 304], [934, 304]], signal: 'core/executeMemory.ADDRESS', stage: 3, used: (moment) => loads(moment) || stores(moment), about: 'Address of the access' },
  { id: 'memory-store', points: [[920, 506], [946, 506], [946, 368]], signal: 'core/executeMemory.STORE', stage: 3, used: stores, about: 'Value to store' },
  { id: 'loaded', points: [[1052, 330], [1060, 330]], signal: 'core/memory.LOADED', stage: 3, used: both(loads, not(is('core/memory.WAITS')), not(is('core/guard.REFUSED'))), about: 'What was read' },
  { id: 'pass', points: [[920, 411], [1060, 411]], signal: 'core/executeMemory.RESULT', stage: 3, used: passes, about: 'The result of Execute passes by', tag: { x: 950, y: 405, name: 'result', room: 96 } },
  { id: 'return', points: [[944, 290], [944, 150], [84, 150], [84, 194]], signal: 'core/fetch.RETURN_TO', stage: 3, used: returning, about: 'The return address that RET read from the stack', tag: { x: 640, y: 146, name: 'return address', room: 255 } },
  { id: 'cache-bus', points: [[1004, 290], [1004, 256]], signal: 'bus.A', stage: 3, used: is('bus/grant_data.Y'), about: 'Memory and Fetch share the bus. This is the address that one of them has put there' },
  { id: 'forward-memory1', points: [[1048, 411], [1048, 520], [474, 520], [474, 320], [492, 320]], signal: 'core/executeMemory.RESULT', stage: 3, used: both(usesA, fromMemory(1)), about: 'Forwarding: the result in Memory goes straight back to Execute', tag: { x: 560, y: 516, name: 'forwarded result', room: 330 } },
  { id: 'forward-memory2', points: [[1048, 411], [1048, 520], [474, 520], [474, 382], [492, 382]], signal: 'core/executeMemory.RESULT', stage: 3, used: both(usesB, fromMemory(2)), about: 'Forwarding: the result in Memory goes straight back to Execute', tag: { x: 560, y: 516, name: 'forwarded result', room: 330 } },
  // Writeback
  { id: 'writeback-loaded', points: [[1080, 330], [1102, 330]], signal: 'core/memoryWriteback.LOADED', stage: 4, used: is('core/memoryWriteback.IS_LOAD'), about: 'What Memory read' },
  { id: 'writeback-result', points: [[1080, 411], [1102, 411]], signal: 'core/memoryWriteback.RESULT', stage: 4, used: both(is('core/memoryWriteback.WRITES_RD'), not(is('core/memoryWriteback.IS_LOAD'))), about: 'What Execute worked out' },
  { id: 'writeback-value', points: [[1122, 370], [1134, 370]], signal: 'core/writeback.VALUE', stage: 4, used: is('core/memoryWriteback.WRITES_RD'), about: 'The value for the register' },
  { id: 'write', points: [[1182, 396], [1182, 534], [384, 534], [384, 472]], signal: 'core/registers.WD1', stage: 4, used: is('core/registers.WE1'), about: 'The result goes back into the registers', tag: { x: 850, y: 530, name: 'write back', room: 235 } },
  { id: 'write-step', points: [[1092, 411], [1092, 548], [312, 548], [312, 472]], signal: 'core/registers.WD2', stage: 4, used: is('core/registers.WE2'), about: 'The stepped address goes back into the register it came from', tag: { x: 830, y: 544, name: 'stepped address', room: 256 } },
  ...([1, 2] as const).flatMap((operand): Wire[] => {
    const y = operand === 1 ? 352 : 414;
    const uses = operand === 1 ? usesA : usesB;
    return [
      { id: `forward-writeback${operand}`, points: [[1182, 396], [1182, 534], [462, 534], [462, y], [492, y]], signal: 'core/writeback.VALUE', stage: 4, used: both(uses, fromWriteback(operand), not(stepped(operand))), about: 'Forwarding: the value in Writeback goes straight back to Execute', tag: { x: 560, y: 530, name: 'forwarded value', room: 280 } },
      { id: `forward-step${operand}`, points: [[1092, 411], [1092, 548], [462, 548], [462, y], [492, y]], signal: 'core/memoryWriteback.RESULT', stage: 4, used: both(uses, fromWriteback(operand), stepped(operand)), about: 'Forwarding: the stepped address in Writeback goes straight back to Execute', tag: { x: 560, y: 544, name: 'forwarded step', room: 260 }, shy: true },
    ];
  }),
];

export const signalOf = (source: Signal | ((moment: Moment) => Signal), moment: Moment): Signal => (typeof source === 'function' ? source(moment) : source);
/** What the multiplier and divider does: its counter gives the step. It cannot start while Memory holds the values up. */
export function multiplierState(moment: Moment): string {
  if (!multiplies(moment)) {
    return 'rests';
  }
  return !on(moment, 'core/execute/muldiv.START') ? 'waits' : on(moment, 'core/execute/muldiv/control.LOAD') ? 'starts' : `${(num(moment, 'core/execute/muldiv/count.Q') ?? 0) + 6} of 19`;
}

/** A block of the drawing: where it lies, which part it stands for and whether it has work in this cycle. */
export interface BlockPlan {
  id: string;
  x: number;
  y: number;
  width: number;
  height: number;
  part: string | ((moment: Moment) => string);
  stage: Stage | ((moment: Moment) => Stage);
  used: (moment: Moment) => boolean;
}

const hasConstant = (moment: Moment): boolean => decoding(moment) && constantsOf(moment, 'core/fetchDecode.INSTR') > 0;
/** A jump in Decode whose target is a distance. Only for these the predictor guesses. */
export const mayJump = both(decoding, (moment) => on(moment, 'core/decode.JUMP') || on(moment, 'core/decode.DJNZ'), not(is('core/decode.VIA_REGISTER')));
/** TRAP is also set for a refused access in Memory, and then Execute may be empty. */
export const traps = is('core/execute.TRAP');
export const decidesJump = both(inExecute, (moment) => on(moment, 'core/decodeExecute.JUMP') || on(moment, 'core/decodeExecute.DJNZ') || on(moment, 'core/decodeExecute.BR3'));
/** Shifts and logic have circuits of their own inside the ALU. */
const aluPart = (moment: Moment): string => {
  const operation = num(moment, 'core/decodeExecute.ALU_OP') ?? 0;
  return operation >= 18 && operation <= 20 ? 'core/execute/alu/shifter' : 'core/execute/alu';
};

export const BLOCKS: readonly BlockPlan[] = [
  { id: 'hazards', x: 10, y: 52, width: 184, height: 40, part: 'core/hazards', stage: 1, used: both(is('core/hazards.STALL'), decoding) },
  { id: 'control', x: 10, y: 98, width: 184, height: 42, part: 'core/control', stage: 2, used: (moment) => on(moment, 'core/control.REDIRECT') || !on(moment, 'core/control.MOVE_EXECUTE') || !on(moment, 'core/control.MOVE_MEMORY') },
  { id: 'pc', x: 38, y: 238, width: 152, height: 46, part: 'core/fetch/pc', stage: 0, used: (moment) => on(moment, 'core/fetch.READ') || pcMoves(moment) },
  { id: 'adder', x: 42, y: 318, width: 56, height: 40, part: 'core/fetch/adder', stage: 0, used: pcMoves },
  { id: 'icache', x: 50, y: 392, width: 142, height: 70, part: 'icache', stage: 0, used: is('core/fetch.READ') },
  { id: 'decoder', x: 228, y: 52, width: 196, height: 88, part: 'core/decode/control', stage: 1, used: decoding },
  { id: 'predictor', x: 250, y: 194, width: 170, height: 40, part: 'core/predictor', stage: 1, used: mayJump },
  { id: 'constant', x: 270, y: 252, width: 150, height: 36, part: 'core/decode', stage: 1, used: hasConstant },
  { id: 'registers', x: 262, y: 306, width: 158, height: 166, part: 'core/registers', stage: 1, used: decoding },
  { id: 'jump', x: 640, y: 196, width: 160, height: 54, part: (moment) => (traps(moment) ? 'core/execute/trap' : 'core/execute/branch'), stage: 2, used: (moment) => decidesJump(moment) || traps(moment) || on(moment, 'core/fetch.REDIRECT') },
  { id: 'alu', x: 714, y: 336, width: 76, height: 64, part: aluPart, stage: 2, used: usesAlu },
  { id: 'multiplier', x: 704, y: 434, width: 86, height: 34, part: 'core/execute/muldiv', stage: 2, used: multiplies },
  { id: 'special', x: 690, y: 476, width: 110, height: 24, part: 'core/special', stage: 2, used: is('core/execute.DO_FLAGS') },
  { id: 'bus', x: 956, y: 196, width: 100, height: 60, part: 'bus', stage: (moment) => (on(moment, 'bus/grant_data.Y') ? 3 : 0), used: not(at('bus.RW', '0')) },
  { id: 'dcache', x: 934, y: 290, width: 118, height: 78, part: 'dcache', stage: 3, used: both((moment) => occupied(moment, 3), not(at('core/executeMemory.ACCESS', '0')), not(is('core/guard.REFUSED'))) },
  { id: 'writeback', x: 1134, y: 344, width: 98, height: 52, part: 'core/writeback', stage: 4, used: is('core/memoryWriteback.WRITES_RD') },
];
