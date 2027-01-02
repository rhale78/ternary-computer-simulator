import { accesses, constantJump, decidesJump, guessed, guesses, inExecute, loads, mayJump, multiplies, redirected, returning, stores, usesA, usesAlu, usesB, works, type Wire } from './drawing';
import { fateOf } from './flow';
import { constantsOf, occupied, on, registerName, specialOf, STAGE_TITLES, textIn, trit, type Moment, type Stage } from './moment';
import type { Signal } from './signals';

type Reason = (moment: Moment) => string;
/** Why a line is used, and why not. */
interface Why {
  yes: Reason;
  no: Reason;
}

const who = (moment: Moment, stage: Stage): string => textIn(moment, stage) || 'the instruction';
const is = (moment: Moment, signal: Signal): boolean => on(moment, signal);
/** Without an instruction there is nothing more to say. */
const unless = (stage: Stage, reason: Reason): Reason => (moment) => (occupied(moment, stage) ? reason(moment) : `${STAGE_TITLES[stage]} is empty`);

/** Who sends the PC elsewhere, the oldest first, or null when it goes straight on. */
const turn = (moment: Moment): string | null =>
  returning(moment) ? 'the return address goes into the PC' : redirected(moment) ? 'Execute sends the PC elsewhere' : guessed(moment) ? 'the PC follows the guess of the predictor' : null;
const fetchWaits = (moment: Moment): string =>
  !is(moment, 'core/fetch.READ') ? 'Fetch reads nothing' : !is(moment, 'core/fetch.VALID') ? 'the instruction has not arrived yet' : 'Decode is still occupied';
const noNext: Reason = (moment) => turn(moment) ?? fetchWaits(moment);
const noFetched: Reason = (moment) => {
  const other = turn(moment);
  return other ? `what Fetch has read is thrown away, because ${other}` : fetchWaits(moment);
};
/** Why the instruction in a stage does not go on at the next clock edge. */
const stays = (stage: 1 | 2): Reason =>
  unless(stage, (moment) => {
    const fate = fateOf(moment, stage);
    const text = who(moment, stage);
    return fate === 'dropped' ? `${text} is thrown away` : fate === 'replaced' ? `an interrupt takes the place of ${text}` : fate === 'trapped' ? `${text} ends here with a trap` : `${text} waits in ${STAGE_TITLES[stage]}`;
  });
const noGuess = unless(1, (moment) =>
  !is(moment, 'core/predictor.ENABLE') ? 'the predictor is switched off' : mayJump(moment) ? 'the predictor expects no jump' : `${who(moment, 1)} is no jump that could be guessed`,
);

const noMultiplier: Reason = (moment) =>
  !multiplies(moment) ? `${who(moment, 2)} needs no multiplier` : !is(moment, 'core/execute/muldiv.START') ? 'the multiplier has to wait until Memory is done' : 'the multiplier has already taken its numbers';
const noAlu: Reason = (moment) => (multiplies(moment) ? 'the multiplier works, not the ALU' : `${who(moment, 2)} needs no result of the ALU`);
const NOT_IN_EXECUTE: Reason = (moment) => (is(moment, 'core/decodeExecute.IRQ') ? 'an interrupt takes the place of an instruction' : `${who(moment, 2)} has no effect`);
/** For lines of Execute: first whether an instruction is at work there at all. */
const working = (reason: Reason): Reason => unless(2, (moment) => (inExecute(moment) ? reason(moment) : NOT_IN_EXECUTE(moment)));

const uses = { 1: usesA, 2: usesB } as const;
const letter = { 1: 'A', 2: 'B' } as const;
const operandName = (moment: Moment, operand: 1 | 2): string => registerName(moment, `core/decodeExecute.SOURCE${operand}`);
/** Why the value of an operand does not come over a line, in terms of where it does come from. */
const noOperand = (operand: 1 | 2): Reason =>
  working((moment) => {
    if (!is(moment, `core/decodeExecute.USES${operand}`)) {
      return `${who(moment, 2)} needs no operand ${letter[operand]}`;
    }
    if (!uses[operand](moment)) {
      return noMultiplier(moment);
    }
    const name = operandName(moment, operand);
    const from = trit(moment, `core/hazards.FORWARD${operand}`);
    if (from === '0') {
      return `Decode has read the newest value of ${name}`;
    }
    return from === '+' ? `a newer value of ${name} comes from Memory` : `a newer value of ${name} comes from Writeback`;
  });
const forwards = (operand: 1 | 2, stage: 3 | 4): Why => ({
  yes: (moment) => `the instruction in ${STAGE_TITLES[stage]}, ${who(moment, stage)}, has the newest value of ${operandName(moment, operand)}`,
  no: noOperand(operand),
});
const operand = (which: 1 | 2): Why => ({ yes: (moment) => `Decode has read the newest value of ${operandName(moment, which)}`, no: noOperand(which) });
const factor: Why = { yes: () => 'the multiplier takes it in', no: working(noMultiplier) };
const noAccess: Reason = (moment) => `${who(moment, 2)} does not go to memory`;
const noInput: Reason = (moment) => (multiplies(moment) ? noMultiplier(moment) : `${who(moment, 2)} needs no second input`);
const SECOND = { '-': 'a register', '0': 'the constant', '+': 'a small step' } as const;
const secondInput = (own: '-' | '0'): Why => ({
  yes: (moment) => `it is the second input for ${who(moment, 2)}`,
  no: working((moment) => {
    const chosen = trit(moment, 'core/decodeExecute.OPERAND_B') as '-' | '0' | '+';
    return !works(moment) || chosen === own ? noInput(moment) : `the second input is ${SECOND[chosen]}`;
  }),
});
const writes = (moment: Moment): boolean => is(moment, 'core/execute.DO_WRITE_RD') || is(moment, 'core/execute.DO_WRITE_BASE');
const guess = (yes: string): Why => ({ yes: () => yes, no: noGuess });

const whyJump: Reason = (moment) =>
  is(moment, 'core/execute.TRAP')
    ? 'a trap starts its handler'
    : is(moment, 'core/decodeExecute.RETI')
      ? 'the program goes on where the trap came in'
      : is(moment, 'core/execute/branch.WRONG')
        ? is(moment, 'core/execute.TAKEN') ? 'the jump is taken, and Fetch had gone straight on' : 'the jump is not taken, and Fetch had followed a wrong guess'
        : is(moment, 'core/decodeExecute.RET')
          ? 'what was fetched behind the RET is thrown away'
          : `${who(moment, 2)} makes Fetch start anew`;

const WHY: Readonly<Record<string, Why>> = {
  // Fetch
  'next-loop': { yes: () => 'no jump changes the way, so the PC goes on to this address', no: noNext },
  'next-bar': { yes: () => 'it goes on to Decode with the instruction', no: noFetched },
  'mux-pc': { yes: () => 'the PC takes it at the next clock edge', no: (moment) => `the PC keeps its address, because ${fetchWaits(moment)}` },
  'pc-bar': { yes: () => 'it goes on to Decode with the instruction', no: noFetched },
  'pc-adder': { yes: () => 'the next address is counted from it', no: noNext },
  'pc-cache': { yes: () => 'Fetch reads three trytes there', no: () => 'Fetch reads nothing' },
  length: { yes: () => 'it says how far the PC goes on', no: noNext },
  instruction: { yes: () => 'the instruction goes on to Decode', no: noFetched },
  // Decode
  'to-decoder': { yes: (moment) => `the decoder sets the control lines for ${who(moment, 1)}`, no: unless(1, () => 'there is nothing to decode') },
  'next-predictor': guess('the target of the guessed jump is counted from it'),
  'to-constant': {
    yes: (moment) => `${who(moment, 1)} has a constant of ${constantsOf(moment, 'core/fetchDecode.INSTR') === 1 ? 'one tryte' : 'two trytes'}`,
    no: unless(1, (moment) => `${who(moment, 1)} has no constant`),
  },
  'constant-predictor': guess('the guessed jump goes this far'),
  guess: {
    yes: () => 'the predictor sends the PC there',
    no: unless(1, (moment) => (guesses(moment) ? (turn(moment) ?? `${who(moment, 1)} waits in Decode`) : noGuess(moment))),
  },
  read1: { yes: (moment) => `${who(moment, 1)} reads ${registerName(moment, 'core/decode.SOURCE1')}`, no: unless(1, (moment) => `${who(moment, 1)} needs no operand A`) },
  read2: { yes: (moment) => `${who(moment, 1)} reads ${registerName(moment, 'core/decode.SOURCE2')}`, no: unless(1, (moment) => `${who(moment, 1)} needs no second register`) },
  'constant-bar': {
    yes: () => 'it goes on to Execute with the instruction',
    no: unless(1, (moment) => (constantsOf(moment, 'core/fetchDecode.INSTR') > 0 ? stays(1)(moment) : `${who(moment, 1)} has no constant`)),
  },
  'a-bar': { yes: () => 'it goes on to Execute with the instruction', no: unless(1, (moment) => (is(moment, 'core/decode.USES1') ? stays(1)(moment) : `${who(moment, 1)} needs no operand A`)) },
  'b-bar': { yes: () => 'it goes on to Execute with the instruction', no: unless(1, (moment) => (is(moment, 'core/decode.USES2') ? stays(1)(moment) : `${who(moment, 1)} needs no second register`)) },
  'control-bar': { yes: () => 'the settings go on to Execute with the instruction', no: stays(1) },
  // Execute
  'next-branch': {
    yes: (moment) => (is(moment, 'core/decodeExecute.CALL') ? 'the call saves it as its return address' : 'the target of the jump is counted from it'),
    no: working((moment) => (decidesJump(moment) ? (constantJump(moment) ? 'the call saves nothing' : is(moment, 'core/execute.TAKEN') ? 'the target of the jump is in a register' : 'the jump is not taken') : `${who(moment, 2)} is no jump`)),
  },
  constant: secondInput('0'),
  'constant-branch': {
    yes: () => 'the jump is taken and goes this far',
    no: working((moment) => (!decidesJump(moment) ? `${who(moment, 2)} is no jump` : is(moment, 'core/execute.TAKEN') ? 'the target of the jump is in a register' : 'the jump is not taken')),
  },
  a: operand(1),
  b: operand(2),
  left: {
    yes: (moment) => `it is operand A of ${who(moment, 2)}`,
    no: working((moment) => (!is(moment, 'core/decodeExecute.USES1') ? `${who(moment, 2)} needs no operand A` : !usesA(moment) ? noMultiplier(moment) : 'operand A serves as the address and nothing else')),
  },
  'left-address': { yes: () => 'operand A is the address as it stands', no: working((moment) => (accesses(moment) ? 'the ALU works out the address' : noAccess(moment))) },
  'left-multiplier': factor,
  second: secondInput('-'),
  store: {
    yes: (moment) => (is(moment, 'core/decodeExecute.CALL') ? 'the return address goes to the stack' : `${who(moment, 2)} stores it`),
    no: working((moment) => `${who(moment, 2)} stores nothing`),
  },
  right: { yes: (moment) => `the ALU works with it for ${who(moment, 2)}`, no: working(noAlu) },
  'right-multiplier': factor,
  'alu-result': {
    yes: (moment) => (accesses(moment) ? 'it goes on with the instruction' : `it is the result of ${who(moment, 2)}`),
    no: working((moment) => (!usesAlu(moment) ? noAlu(moment) : trit(moment, 'core/decodeExecute.RESULT') !== '0' ? 'the result comes from elsewhere' : accesses(moment) ? 'it is an address and no result' : `${who(moment, 2)} writes no register`)),
  },
  'alu-address': { yes: (moment) => `the ALU has worked it out for ${who(moment, 2)}`, no: working((moment) => (accesses(moment) ? 'operand A is the address as it stands' : noAccess(moment))) },
  'multiplier-result': { yes: () => 'the multiplier is done', no: working((moment) => (multiplies(moment) ? 'the multiplier is not done yet' : `${who(moment, 2)} needs no multiplier`)) },
  'special-result': {
    yes: (moment) => (is(moment, 'core/decodeExecute.SET') ? 'it says whether the condition holds' : `${who(moment, 2)} reads the special register ${specialOf(moment, 'core/decodeExecute.INSTR')}`),
    no: working((moment) => `${who(moment, 2)} asks for no special register and no condition`),
  },
  result: { yes: () => 'it goes on to Memory with the instruction', no: working((moment) => (writes(moment) ? stays(2)(moment) : `${who(moment, 2)} ${multiplies(moment) ? 'has no result yet' : 'writes no register'}`)) },
  address: { yes: (moment) => `${who(moment, 2)} goes to memory`, no: working(noAccess) },
  jump: { yes: whyJump, no: unless(2, (moment) => (decidesJump(moment) && is(moment, 'core/execute.TAKEN') ? 'Fetch has already followed the jump' : 'Execute does not change the way of the PC')) },
  // Memory
  'memory-address': { yes: (moment) => `${who(moment, 3)} ${loads(moment) ? 'reads' : 'writes'} there`, no: unless(3, (moment) => `${who(moment, 3)} does not go to memory`) },
  'memory-store': {
    yes: (moment) => `${who(moment, 3)} stores it`,
    no: unless(3, (moment) => (loads(moment) ? `${who(moment, 3)} reads, so there is nothing to store` : `${who(moment, 3)} does not go to memory`)),
  },
  loaded: { yes: () => 'the value has arrived', no: unless(3, (moment) => (is(moment, 'core/guard.REFUSED') ? 'the page guard has refused the access' : loads(moment) ? 'the value has not arrived yet' : `${who(moment, 3)} reads nothing from memory`)) },
  pass: {
    yes: (moment) => (loads(moment) || stores(moment) ? 'the stepped address goes on to Writeback' : `the result of ${who(moment, 3)} goes on to Writeback`),
    no: unless(3, (moment) => (loads(moment) ? 'the loaded value counts instead' : `${who(moment, 3)} has no result`)),
  },
  return: { yes: () => 'RET sends the PC back to the caller', no: unless(3, (moment) => (is(moment, 'core/executeMemory.RET') ? 'the return address has not arrived yet' : 'there is no RET in Memory')) },
  'cache-bus': { yes: () => 'Memory has the bus', no: (moment) => (is(moment, 'bus.LENT') ? 'another chip has the bus' : trit(moment, 'bus.RW') === '0' ? 'the bus is quiet' : 'Fetch has the bus') },
  'forward-memory1': forwards(1, 3),
  'forward-memory2': forwards(2, 3),
  // Writeback
  'writeback-loaded': { yes: (moment) => `${who(moment, 4)} puts it into a register`, no: unless(4, (moment) => `${who(moment, 4)} has loaded nothing`) },
  'writeback-result': {
    yes: (moment) => `${who(moment, 4)} puts it into a register`,
    no: unless(4, (moment) => (is(moment, 'core/memoryWriteback.IS_LOAD') ? 'the loaded value counts instead' : `${who(moment, 4)} writes no register`)),
  },
  'writeback-value': { yes: (moment) => `${who(moment, 4)} puts it into a register`, no: unless(4, (moment) => `${who(moment, 4)} writes no register`) },
  write: {
    yes: (moment) => `${registerName(moment, 'core/registers.WA1')} takes it at the next clock edge`,
    no: unless(4, (moment) => (is(moment, 'core/memoryWriteback.WRITES_RD') ? 'the write waits until Memory is done' : `${who(moment, 4)} writes no register`)),
  },
  'write-step': {
    yes: (moment) => `${registerName(moment, 'core/registers.WA2')} takes it at the next clock edge`,
    no: unless(4, (moment) => (is(moment, 'core/memoryWriteback.WRITES_BASE') ? 'the write waits until Memory is done' : `${who(moment, 4)} steps no address`)),
  },
  'forward-writeback1': forwards(1, 4),
  'forward-writeback2': forwards(2, 4),
  'forward-step1': forwards(1, 4),
  'forward-step2': forwards(2, 4),
};

/** Whether a line is used in this cycle, and why. */
export function whyOf(wire: Wire, moment: Moment): string {
  const { yes, no } = WHY[wire.id]!;
  return wire.used(moment) ? `Used: ${yes(moment)}.` : `Not used: ${no(moment)}.`;
}
