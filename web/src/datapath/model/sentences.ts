import { constantsOf, field, lowTryte, num, occupied, on, rdOf, registerName, shown, specialOf, textIn, trit, type Moment, type Stage, type Write } from './moment';
import { OPERATIONS } from './control';
import { valueOf, type Signal } from './signals';

const list = (items: string[]): string => (items.length < 2 ? (items[0] ?? '') : `${items.slice(0, -1).join(', ')} and ${items.at(-1)}`);
const capital = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);

/** One or two plain sentences about a stage in this cycle. Every statement rests on a net. */
export function sentence(moment: Moment, stage: Stage, write: Write): string {
  const say = [fetch, decode, execute, memory, writeback][stage];
  return say(moment, write, (signal) => on(moment, signal), (signal, width) => write(num(moment, signal), width));
}

type Is = (signal: Signal) => boolean;
type Show = (signal: Signal, width?: number) => string;

/** Who sends the PC elsewhere at the end of this cycle, oldest instruction first, as in the circuit. */
function elsewhere(is: Is, show: Show): string | null {
  if (is('core/fetch.RETURN')) {
    return `the RET in Memory sends the PC back to ${show('core/fetch.RETURN_TO')}`;
  }
  if (is('core/fetch.REDIRECT')) {
    const target = show('core/fetch.TARGET');
    return is('core/execute.TRAP')
      ? `Execute sends the PC to the trap handler at ${target}`
      : is('core/decodeExecute.RETI')
        ? `RETI sends the PC back to ${target}, where the trap came in`
        : `Execute sets the PC to ${target}`;
  }
  return is('core/fetch.PREDICT') ? `the predictor sends the PC to ${show('core/fetch.PREDICTED')}` : null;
}

function fetch(moment: Moment, write: Write, is: Is, show: Show): string {
  const turn = elsewhere(is, show);
  const address = show('core/fetch.ADDRESS');
  if (is('core/fetch/unwanted.Y')) {
    return `The bus is still reading at ${address}, which is no longer wanted. The answer will be thrown away.${turn ? ` ${capital(turn)}.` : show('core/fetch.PC') === address ? '' : ` After that Fetch goes on at ${show('core/fetch.PC')}.`}`;
  }
  if (!is('core/fetch.READ')) {
    const alone = ([1, 2, 3, 4] as Stage[]).filter((stage) => occupied(moment, stage));
    if (is('core/control.STOP') && alone.length === 1) {
      return `Fetch reads nothing yet: the processor is held, so that ${textIn(moment, alone[0]!) || 'one instruction'} can be seen alone. The next step lets go, and Fetch then still reads in this cycle.`;
    }
    const why = is('core/control.STOP')
      ? 'the processor is held'
      : is('core/special.ASLEEP')
        ? 'the processor sleeps until an interrupt'
        : is('core/executeMemory.RET')
          ? 'only the RET in Memory knows where to go on'
          : !is('core/special.PIPE')
            ? 'the pipeline is switched off, so the instruction at work finishes first'
            : 'nothing may enter now';
    return `Fetch reads nothing: ${why}.${turn ? ` ${capital(turn)}.` : ''}`;
  }
  if (!is('core/fetch.READY')) {
    const late = is('bus.LENT')
      ? 'Another chip has the bus, and they have to wait for it'
      : is('bus/grant_data.Y')
        ? 'The bus is busy with the data of an older instruction'
        : 'They have to come over the bus and are not there yet';
    return `Fetch wants 3 trytes at ${address}${is('icache.MISS') ? ', which the instruction cache does not have' : ''}. ${late}.${turn ? ` Meanwhile ${turn}.` : ''}`;
  }
  const where = is('icache.HIT') ? 'the instruction cache has them' : is('icache.MISS') ? 'they come over the bus, and the instruction cache keeps them' : 'they come over the bus';
  const read = `Fetch reads 3 trytes at ${address}; ${where}.`;
  if (turn) {
    return `${read} They are not used, because ${turn}.`;
  }
  if (!is('core/control.ACCEPT')) {
    return `${read} The instruction waits here, because Decode is still occupied.`;
  }
  const length = (num(moment, 'core/fetch/adder.B') ?? 0) + (num(moment, 'core/fetch/adder.CIN') ?? 0);
  return `${read} This instruction is ${length} ${length === 1 ? 'tryte' : 'trytes'} long, so the next address is ${show('core/fetch.PC')} + ${write(length, 2)} = ${show('core/fetch.NEXT')}.`;
}

/** Why the instructions in Fetch and Decode are thrown away: it depends on the older one in Execute. */
function whyDropped(is: Is): string {
  if (is('core/execute.TRAP')) {
    return 'A trap comes first. This instruction is thrown away, and fetched again if the program comes back to it.';
  }
  if (is('core/decodeExecute.HALT')) {
    return 'HLT puts the processor to sleep first. This instruction is thrown away and fetched again later.';
  }
  if (is('core/decodeExecute.MTS')) {
    return 'New settings come into force. This instruction is thrown away and fetched again under them.';
  }
  return is('core/decodeExecute.RET') || is('core/decodeExecute.RETI')
    ? 'This instruction was fetched before it was known where the program goes on. It is thrown away.'
    : 'This instruction was fetched on a path the program does not take. It is thrown away.';
}

function decode(moment: Moment, write: Write, is: Is, show: Show): string {
  if (!occupied(moment, 1)) {
    return is('core/control.TAKE_IRQ') ? 'An interrupt wakes the processor and enters here.' : 'Empty: no instruction came from Fetch.';
  }
  if (is('core/control.REDIRECT')) {
    return whyDropped(is);
  }
  if (is('core/control.TAKE_IRQ') && !is('core/control.MOVE_EXECUTE')) {
    return 'An interrupt is asking. It will take the place of this instruction as soon as Execute is free.';
  }
  if (is('core/control.TAKE_IRQ') && is('core/control.ISSUE')) {
    return 'An interrupt takes the place of this instruction, which has done nothing yet and will be fetched again later.';
  }
  const registers = [...new Set([is('core/decode.USES1') ? registerName(moment, 'core/decode.SOURCE1') : '', is('core/decode.USES2') ? registerName(moment, 'core/decode.SOURCE2') : ''])].filter(Boolean);
  const constant = constantsOf(moment, 'core/fetchDecode.INSTR') > 0 ? `${is('core/decode.BR3') ? 'the two distances are' : 'the constant is'} ${shown(moment, 'core/decode.IMM', write).replace('|', 'and')}` : 'there is no constant';
  const opens = `Decode opens ${registers.length === 0 ? 'no register' : `register${registers.length > 1 ? 's' : ''} ${list(registers)}`}; ${constant}.`;
  if (is('core/hazards.STALL')) {
    const late = is('core/hazards.FORWARDING') ? (['core/hazards/wait1.LOAD_USE', 'core/hazards/wait2.LOAD_USE'] as const) : (['core/hazards/wait1.BUSY', 'core/hazards/wait2.BUSY'] as const);
    const names = [...new Set([is(late[0]) ? registerName(moment, 'core/decode.SOURCE1') : '', is(late[1]) ? registerName(moment, 'core/decode.SOURCE2') : ''])].filter(Boolean);
    const why = is('core/hazards.FORWARDING') ? 'the value from memory is not there yet' : 'an older instruction has not written it yet, and forwarding is switched off';
    return `Waits for ${list(names)}: ${why}.`;
  }
  if (is('core/control/interrupt.WAIT')) {
    return `${opens} It waits, because an older instruction may still decide about the interrupt that is asking.`;
  }
  if (!is('core/control.MOVE_EXECUTE')) {
    return `${opens} It waits, because Execute is still occupied.`;
  }
  return is('core/control.PREDICT') ? `${opens} The predictor guesses that it jumps to ${show('core/predictor.TARGET')}.` : opens;
}

/** Operands that did not come from the register file but from an instruction further on. */
function forwarded(moment: Moment, is: Is): string {
  const parts = ([1, 2] as const).flatMap((i) => {
    const select = trit(moment, `core/hazards.FORWARD${i}`);
    return is(`core/decodeExecute.USES${i}`) && select !== '0' ? [{ name: registerName(moment, `core/decodeExecute.SOURCE${i}`), from: select === '+' ? 'Memory' : 'Writeback' }] : [];
  });
  if (parts.length === 2 && parts[0]!.name === parts[1]!.name) {
    parts.pop();
  }
  return parts.map(({ name, from }) => ` ${name} comes straight from the ${from} stage.`).join('');
}

function execute(moment: Moment, write: Write, is: Is, show: Show): string {
  if (is('core/guard.REFUSED')) {
    const trap = `The access in Memory was refused: trap ${show('core/execute.TRAP_NUMBER', 4)}, with its handler at ${show('core/execute.TARGET')}.`;
    return occupied(moment, 2) ? `${trap} This instruction is thrown away.` : trap;
  }
  if (!occupied(moment, 2)) {
    return 'Empty: nothing to compute.';
  }
  if (is('core/decodeExecute.IRQ')) {
    return `An interrupt: the return address ${show('core/decodeExecute.PC')} and the flags are saved, and the handler starts at ${show('core/execute.TARGET')}.`;
  }
  if (trit(moment, 'core/decodeExecute.RESULT') === '+' && is('core/execute.BUSY') && !is('core/execute/muldiv.START')) {
    const sign = OPERATIONS[num(moment, 'core/decodeExecute.ALU_OP') ?? 0]?.sign;
    return `Will ${sign?.startsWith('×') ? 'multiply' : 'divide'} ${show('core/execute/operands.LEFT')} ${sign} ${show('core/execute/operands.RIGHT')} as soon as Memory is done.`;
  }
  // The multiplier keeps its operands after the first cycle; what arrives later no longer counts.
  const more = is('core/execute/muldiv.START') && !is('core/execute/muldiv/control.LOAD') ? '' : forwarded(moment, is);
  const stays = !is('core/memory.WAITS') ? '' : ' It stays here, because Memory is still waiting.';
  if (is('core/execute.TRAP')) {
    const why = is('core/decodeExecute.INT') ? 'INT calls the operating system' : is('core/execute/trap.FORBIDDEN') ? 'An ordinary program must not do this' : is('core/execute/muldiv.ZERODIV') ? 'Division by zero' : 'This is not an instruction';
    return `${why}: trap ${show('core/execute.TRAP_NUMBER', 4)}, with its handler at ${show('core/execute.TARGET')}.${stays}`;
  }
  return `${work(moment, write, is, show)}${more}${stays}`;
}

function work(moment: Moment, write: Write, is: Is, show: Show): string {
  const left = show('core/execute/operands.LEFT');
  const right = show('core/execute/operands.RIGHT');
  const second = right.startsWith('-') && right.length > 1 ? `(${right})` : right;
  const result = show('core/execute/alu.Y');
  const operation = OPERATIONS[num(moment, 'core/decodeExecute.ALU_OP') ?? 0];
  const carry = write(valueOf(field(moment, 'core/special.FLAGS', 1, 1)), 1);
  const expression = !operation ? result : operation.unary ? (operation.sign === 'B' ? right : `${operation.sign} ${right} = ${result}`) : operation.sign.startsWith('+ C') ? `${left} ${operation.sign.at(-1)} ${second} + carry ${carry} = ${result}` : `${left} ${operation.sign} ${second} = ${result}`;
  const counts = is('core/decodeExecute.DJNZ');
  if (is('core/decodeExecute.JUMP') || counts || is('core/decodeExecute.BR3')) {
    const jump = is('core/execute.TAKEN') ? `The jump is taken, to ${show('core/execute/branch.TARGET')}` : 'The jump is not taken';
    const saved = is('core/decodeExecute.CALL') && is('core/execute.DO_ACCESS') === false && trit(moment, 'core/execute.DO_ACCESS') === '-' ? ` The return address ${show('core/execute.STORE')} goes to the stack at ${show('core/execute.ADDRESS')}.` : '';
    const guess = is('core/execute/branch.WRONG') ? `, and Fetch had ${is('core/execute.TAKEN') ? 'simply gone on' : 'followed a wrong guess'}: what came after it is thrown away.` : is('core/execute.TAKEN') ? ', as guessed.' : ', and Fetch has gone straight on.';
    return `${counts ? `Counts down: ${expression}. ` : ''}${jump}${guess}${saved}`;
  }
  if (is('core/decodeExecute.HALT')) {
    return 'The processor goes to sleep. What was fetched after HLT is thrown away.';
  }
  if (is('core/decodeExecute.RETI')) {
    return `The trap is over: the flags come back, and the program goes on at ${show('core/execute.TARGET')}.`;
  }
  if (is('core/decodeExecute.SEI')) {
    return `Interrupts are switched ${field(moment, 'core/decodeExecute.INSTR', 0, 1) === '+' ? 'on' : 'off'}.`;
  }
  if (is('core/decodeExecute.MTS')) {
    return `${show('core/execute/operands.SECOND')} goes into the special register ${specialOf(moment, 'core/decodeExecute.INSTR')}.${is('core/execute.LEAVES') ? ' What was fetched behind it is thrown away and fetched again under the new settings.' : ''}`;
  }
  const access = trit(moment, 'core/decodeExecute.ACCESS');
  if (access !== '0') {
    if (is('core/decodeExecute.RET') && trit(moment, 'core/execute.DO_ACCESS') === '0') {
      return 'The condition of this RET fails, so it does nothing.';
    }
    const stepped = is('core/decodeExecute.WRITES_BASE');
    const base = registerName(moment, 'core/decodeExecute.SOURCE1');
    const address = stepped ? `The address is ${show('core/execute.ADDRESS')}, and ${base} becomes ${result}.` : operation?.unary ? `The address is ${result}.` : `The address is ${expression}.`;
    if (is('core/decodeExecute.RET')) {
      return `${address} Only Memory will know where the program goes on, so what was fetched behind it is thrown away.`;
    }
    const tryte = trit(moment, 'core/decodeExecute.SIZE') === '-' ? lowTryte(moment, 'core/execute.STORE', write) : null;
    const whole = show('core/execute.STORE');
    return access === '-' ? `${address} The value to store is ${tryte === null || tryte === whole ? whole : `${tryte}, the low tryte of ${whole}`}.` : address;
  }
  const choice = trit(moment, 'core/decodeExecute.RESULT');
  if (choice === '-' && is('core/decodeExecute.WRITES_RD')) {
    return is('core/decodeExecute.SET')
      ? `The condition ${is('core/execute/condition.YES') ? 'holds' : 'does not hold'}, so the result is ${show('core/execute.RESULT_WORD')}.`
      : `Reads ${show('core/execute.RESULT_WORD')} from the special register ${specialOf(moment, 'core/decodeExecute.INSTR')}.`;
  }
  if (choice === '+') {
    if (is('core/execute.BUSY')) {
      const multiplies = operation?.sign.startsWith('×');
      return is('core/execute/muldiv/control.LOAD') ? `Starts to ${multiplies ? 'multiply' : 'divide'} ${left} ${operation?.sign} ${right}, one trit per cycle.` : `Still ${multiplies ? 'multiplying' : 'dividing'}, one trit per cycle. The stages behind it wait.`;
    }
    if (is('core/decodeExecute.WRITES_BASE')) {
      const [first, second] = operation?.sign.startsWith('×') ? ['The low word', 'the high word'] : ['The quotient', 'the remainder'];
      return `${first} is ${show('core/execute.STORE')}, ${second} ${show('core/execute.RESULT_WORD')}.`;
    }
    return `${multiplierName(operation?.sign)} is ready: ${show('core/execute.RESULT_WORD')}.`;
  }
  if (is('core/decodeExecute.WRITES_RD')) {
    return operation?.sign === 'B' ? `Execute passes ${right} on.` : `Execute: ${expression}.`;
  }
  if (is('core/decodeExecute.SETS_FLAGS')) {
    return `Execute compares ${left} with ${right}: the sign is ${trit(moment, 'core/execute.NEW_S')}. Only the flags change.`;
  }
  return 'Nothing to compute for this instruction.';
}

const multiplierName = (sign: string | undefined): string => (sign?.startsWith('×') ? 'The product' : sign === '÷' ? 'The quotient' : 'The remainder');

function memory(moment: Moment, write: Write, is: Is, show: Show): string {
  if (!occupied(moment, 3)) {
    return 'Empty: no access.';
  }
  const access = trit(moment, 'core/executeMemory.ACCESS');
  if (access === '0') {
    if (is('core/memory.IS_LOAD')) {
      return trit(moment, 'core/executeMemory.SIZE') === '+'
        ? `No access needed. The 18 trits of the result are added up: ${show('core/memory.LOADED')}.`
        : `No access needed; both results pass through, ${show('core/executeMemory.STORE')} and ${show('core/executeMemory.RESULT')}.`;
    }
    return is('core/executeMemory.WRITES_RD') ? `No access needed; ${show('core/executeMemory.RESULT')} passes through.` : 'No access needed, and nothing to pass on.';
  }
  const memoryAccess = is('core/executeMemory.MEMORY');
  const waits = is('bus.LENT') ? 'Another chip has the bus, so this and everything behind it waits.' : null;
  const thing = !memoryAccess ? 'port' : trit(moment, 'core/executeMemory.SIZE') === '-' ? 'the tryte at' : 'the word at';
  const place = memoryAccess ? 'address' : 'port';
  const address = show('core/executeMemory.ADDRESS');
  if (is('core/guard.REFUSED')) {
    return `The page guard refuses address ${address}: ${is('core/guard.KNOWN') ? 'this page is only for reading' : 'it does not know this page'}. The access never reaches the bus, and this instruction ends here with a trap.`;
  }
  if (access === '-') {
    const tryte = memoryAccess && trit(moment, 'core/executeMemory.SIZE') === '-';
    const stores = `Writes ${tryte ? lowTryte(moment, 'core/executeMemory.STORE', write) : show('core/executeMemory.STORE')} to ${thing} ${address}.`;
    return is('core/memory.WAITS') ? `${stores} ${waits ?? 'The bus is not done yet, so everything behind it waits.'}` : stores;
  }
  if (is('core/memory.WAITS')) {
    return `Wants ${thing} ${address}${is('dcache.MISS') ? ', which the data cache does not have' : ''}. ${waits ?? 'The bus has not answered yet, so everything behind it waits.'}`;
  }
  const from = !memoryAccess ? '' : is('dcache.HIT') ? '; the data cache has it' : ', over the bus';
  const loaded = `Reads ${show('core/memory.LOADED')} from ${place} ${address}${from}.`;
  return is('core/memory.RETURN') ? `${loaded} That is the return address, so the PC goes there.` : loaded;
}

function writeback(moment: Moment, _: Write, is: Is, show: Show): string {
  if (!occupied(moment, 4)) {
    return 'Empty: nothing to write.';
  }
  // If both ports name the same register, the first one wins.
  const isPair = OPERATIONS[valueOf(field(moment, 'core/memoryWriteback.INSTR', 4, 4)) ?? 0]?.sign.includes(' ') ?? false;
  const same = is('core/registers.WE1') && is('core/registers.WE2') && registerName(moment, 'core/registers.WA1') === registerName(moment, 'core/registers.WA2');
  const writes = [
    is('core/registers.WE1') ? `${rdOf(moment, 'core/memoryWriteback.INSTR')} becomes ${show('core/registers.WD1')}` : '',
    is('core/registers.WE2') && !same ? `${registerName(moment, 'core/registers.WA2')} becomes ${show('core/registers.WD2')}` : '',
  ].filter(Boolean);
  const text = `${writes.length > 0 ? `${list(writes)}.` : 'No register changes.'}${same ? (isPair ? ` The other result, ${show('core/registers.WD2')}, is dropped, because both go into the same register.` : ` The stepped address ${show('core/registers.WD2')} is dropped, because the loaded value goes into the same register.`) : ''}`;
  return is('core/writeback.RETIRE') ? `${text} The instruction is finished.` : `${text} It is kept here until Memory is done, so that others still find the value.`;
}

/** One line for the hazard unit. */
export function hazardText(now: Moment): string {
  if (occupied(now, 1) && on(now, 'core/hazards.STALL') && !on(now, 'core/control.ISSUE') && !on(now, 'core/control.REDIRECT')) {
    return 'Decode has to wait';
  }
  const passed = ([1, 2] as const).filter((i) => on(now, 'core/execute.LIVE') && on(now, `core/decodeExecute.USES${i}`) && trit(now, `core/hazards.FORWARD${i}`) !== '0');
  return passed.length > 0 ? `passes ${list([...new Set(passed.map((i) => registerName(now, `core/decodeExecute.SOURCE${i}`)))])} forward` : 'nothing in the way';
}

/** One line for the pipeline control: what it orders in this cycle. Only stages that hold something can wait. */
export function controlText(now: Moment): string {
  const is = (signal: Signal): boolean => on(now, signal);
  const decoding = occupied(now, 1);
  if (is('core/memory.WAITS')) {
    return 'all wait for Memory';
  }
  if (is('core/execute.BUSY')) {
    return decoding ? 'F and D wait for Execute' : 'Execute takes longer';
  }
  if (is('core/control.REDIRECT')) {
    return 'empties F and D';
  }
  if (is('core/fetch.RETURN')) {
    return 'Fetch goes to the caller';
  }
  if (is('core/control.TAKE_IRQ')) {
    return 'lets an interrupt in';
  }
  if (decoding && !is('core/control.ISSUE')) {
    return 'F and D wait';
  }
  return is('core/fetch.PREDICT') ? 'Fetch follows the guess' : is('core/special.ASLEEP') ? 'asleep' : 'all stages go on';
}
