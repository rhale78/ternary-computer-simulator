import type { CardFacts } from '../../explorer/names/facts';
import { valueFacts } from '../../explorer/names/value';
import { wordsOf } from '../../explorer/names/words';
import type { ImageDto } from '../../net/protocol';
import { linesIn, meaningOf, OPERATIONS, type LineState } from './control';
import { BARS, BLOCKS, decidesJump, loads, mayJump, multiplierState, SELECTORS, signalOf, traps, usesAlu, WIRES } from './drawing';
import { constantsOf, contentOf, field, lowTryte, num, occupied, on, rdOf, registerName, shown, STAGE_TITLES, textIn, trit, type Moment, type Stage, type Write } from './moment';
import { LINES } from './names';
import { controlText, hazardText } from './sentences';
import { partOf, portOf, type Signal } from './signals';
import { whyOf } from './why';

/** Something in the drawing that can be pointed at. The id of a control line is its stage and its name: "3:ACCESS". */
export interface Spot {
  kind: 'line' | 'selector' | 'bar' | 'block' | 'control';
  id: string;
}

export interface Scene {
  now: Moment;
  /** The moment before the last step, or null when there is nothing to compare with. */
  before: Moment | null;
  write: Write;
  images: readonly ImageDto[];
}

type Row = { label: string; text: string };

/** Signals that say a place. The card then tells what is there. */
const ADDRESSES = /\.(PC|NEXT|ADDRESS|TARGET|PREDICTED|RETURN_TO|D|A)$/;
const isAddress = (signal: Signal): boolean => ADDRESSES.test(signal) && signal !== 'core/decodeExecute.A';
const sign = (level: string): string => level.replaceAll('-', '−');
const capital = (text: string): string => text.charAt(0).toUpperCase() + text.slice(1);
const tryteCount = (n: number): string => `${n} ${n === 1 ? 'tryte' : 'trytes'}`;

const valueOfSignal = ({ now, images }: Scene, signal: Signal) => valueFacts(now.levels[signal], { own: portOf(signal), role: isAddress(signal) ? 'address' : 'data', whole: true }, images);
const textOf = (moment: Moment, signal: Signal, write: Write): string => (moment.levels[signal].length === 1 ? sign(moment.levels[signal]) : shown(moment, signal, write, moment.levels[signal].length));
const changed = ({ now, before }: Scene, signal: Signal): boolean => before !== null && before.levels[signal] !== now.levels[signal];
const beforeOf = (scene: Scene, signal: Signal): string | null => (changed(scene, signal) ? textOf(scene.before!, signal, scene.write) : null);
/** "1,003 (before 1,000)" */
const withBefore = (scene: Scene, signal: Signal): string => `${textOf(scene.now, signal, scene.write)}${changed(scene, signal) ? ` (before ${textOf(scene.before!, signal, scene.write)})` : ''}`;
const ends = (from: string, to: string, state: string): Row[] => [
  { label: 'Comes from', text: from },
  { label: 'Goes to', text: to },
  { label: 'In this cycle', text: state },
];

/** Trytes of the instruction in Fetch: 2 + form. */
const lengthOf = (now: Moment): number => (num(now, 'core/fetch/adder.B') ?? 0) + (num(now, 'core/fetch/adder.CIN') ?? 0);
const lengthKnown = (now: Moment): boolean => on(now, 'core/fetch.READY') && !on(now, 'core/fetch/unwanted.Y');
const orderText = ({ line, level }: LineState): string => (level.length > 1 ? `${line.name}: ${meaningOf(line, level)}` : `${line.name} ${sign(level)}: ${meaningOf(line, level)}`);

/** "The value to store" explains nothing beside the name "value to store". */
const repeats = (about: string, name: string): boolean => about.toLowerCase().replace(/^the /, '') === name.toLowerCase();

function lineFacts(id: string, scene: Scene): CardFacts | null {
  const wire = WIRES.find((candidate) => candidate.id === id);
  if (!wire) {
    return null;
  }
  const { now } = scene;
  const signal = signalOf(wire.signal, now);
  const { name, from, to } = LINES[id]!;
  const rows = ends(from, to, whyOf(wire, now));
  let order: string | null = null;
  if (id === 'length' && lengthKnown(now)) {
    order = `This instruction is ${tryteCount(lengthOf(now))} long`;
  } else if (id === 'control-bar' && occupied(now, 1)) {
    const lines = linesIn(1, now, null);
    order = orderText(lines.find((state) => state.line.name === 'ALU_OP')!);
    rows.push({ label: 'Lines set', text: lines.filter((state) => state.matters && state.line.name !== 'ALU_OP').map((state) => `${state.line.name} ${sign(state.level)}`).join(', ') || 'none' });
  }
  return { name, own: signal, about: repeats(wire.about, name) ? null : `${wire.about}.`, values: [{ label: null, facts: valueOfSignal(scene, signal) }], order, before: beforeOf(scene, signal), rows };
}

const SELECTOR_NAMES: Readonly<Record<string, { name: string; to: string; idle: string }>> = {
  pc: { name: 'Selector in front of the PC', to: 'the PC', idle: 'the PC keeps its address' },
  forward1: { name: 'Selector of operand A', to: 'the ALU, the multiplier or the address selector', idle: 'no operand A is taken in' },
  forward2: { name: 'Selector of operand B', to: 'the selector of the second input, or memory', idle: 'no second register is taken in' },
  operandB: { name: 'Selector of the second input', to: 'the ALU or the multiplier', idle: 'neither the ALU nor the multiplier takes a number in' },
  address: { name: 'Address selector', to: 'the register between Execute and Memory', idle: 'no instruction in Execute goes to memory' },
  result: { name: 'Result selector', to: 'the register between Execute and Memory', idle: 'no result is ready for a register' },
  writeback: { name: 'Write back selector', to: 'the registers', idle: 'no register gets a value from it' },
};

function selectorFacts(id: string, scene: Scene): CardFacts | null {
  const selector = SELECTORS.find((candidate) => candidate.id === id);
  if (!selector) {
    return null;
  }
  const { now, write } = scene;
  const { name, to, idle } = SELECTOR_NAMES[id]!;
  const { select, output } = selector;
  const line = select && linesIn(partOf(select.signal) === 'core/decodeExecute' ? 2 : 4, now, null).find((state) => state.line.name === portOf(select.signal));
  const chosen = selector.inputs.find((input) => input.chosen(now))!;
  return {
    name,
    own: output,
    about: `${selector.title}.`,
    values: [{ label: null, facts: valueOfSignal(scene, output) }],
    order: !select ? null : line ? orderText(line) : `${portOf(select.signal)} ${sign(now.levels[select.signal])}: ${chosen.name}`,
    before: beforeOf(scene, output),
    rows: [
      ...selector.inputs.map((input) => ({ label: input.name, text: `${textOf(now, signalOf(input.signal, now), write)}${input === chosen ? ' ← let through' : ''}` })),
      { label: 'Goes to', text: to },
      { label: 'In this cycle', text: selector.used(now) ? `Used: it lets "${chosen.name}" through.` : `Not used: ${idle}.` },
    ],
  };
}

const BAR_ROWS: Readonly<Record<(typeof BARS)[number]['part'], readonly (readonly [string, Signal])[]>> = {
  'core/fetchDecode': [['Address', 'core/fetchDecode.PC'], ['Next address', 'core/fetchDecode.NEXT']],
  'core/decodeExecute': [['Address', 'core/decodeExecute.PC'], ['Next address', 'core/decodeExecute.NEXT'], ['Operand A', 'core/decodeExecute.A'], ['Operand B', 'core/decodeExecute.B'], ['Constant', 'core/decodeExecute.IMM']],
  'core/executeMemory': [['Address', 'core/executeMemory.PC'], ['Result', 'core/executeMemory.RESULT'], ['Memory address', 'core/executeMemory.ADDRESS'], ['Value to store', 'core/executeMemory.STORE']],
  'core/memoryWriteback': [['Address', 'core/memoryWriteback.PC'], ['Result', 'core/memoryWriteback.RESULT'], ['Loaded value', 'core/memoryWriteback.LOADED']],
};
const BAR_WORD = { 'core/fetchDecode': 'core/fetchDecode.INSTR', 'core/decodeExecute': 'core/decodeExecute.INSTR', 'core/executeMemory': 'core/executeMemory.INSTR', 'core/memoryWriteback': 'core/memoryWriteback.INSTR' } as const;

function barFacts(id: string, scene: Scene): CardFacts | null {
  const bar = BARS.find((candidate) => candidate.part === id);
  if (!bar) {
    return null;
  }
  const { now } = scene;
  const from = STAGE_TITLES[(bar.reads - 1) as Stage];
  const to = STAGE_TITLES[bar.reads];
  const load = on(now, bar.reads === 1 ? 'core/control.LOAD_DECODE' : bar.reads === 2 ? 'core/control.MOVE_EXECUTE' : 'core/control.MOVE_MEMORY');
  const held = occupied(now, bar.reads) ? `Holds ${textIn(now, bar.reads) || 'an instruction'}` : 'Holds no instruction';
  return {
    name: `Register between ${from} and ${to}`,
    own: bar.part,
    about: `Keeps what ${to} works with for a whole clock cycle.`,
    values: [{ label: 'Instruction word', facts: valueOfSignal(scene, BAR_WORD[bar.part]) }],
    rows: [
      ...BAR_ROWS[bar.part].map(([label, signal]) => ({ label, text: withBefore(scene, signal) })),
      ...ends(from, to, `${held}. ${load ? 'Takes new contents at the next clock edge' : 'Keeps its contents, because the stage behind it has to wait'}.`),
    ],
  };
}

interface BlockText {
  name: string;
  about: string;
  /** What it puts out, and what else is worth a line. */
  value: Signal | ((now: Moment) => Signal);
  from: string;
  to: string;
  state: (now: Moment, write: Write) => string;
  rows?: (scene: Scene) => Row[];
}

const REGISTER_NAMES = ['SP', 'FP', 'Y', 'X', 'A', 'B', 'C', 'D', 'E'] as const;
const busGrant = (now: Moment): string => (on(now, 'bus.LENT') ? 'another chip' : on(now, 'bus/grant_data.Y') ? 'Memory' : 'Fetch');

const BLOCK_TEXTS: Readonly<Record<string, BlockText>> = {
  hazards: {
    name: 'Hazard unit', about: 'Compares the registers that Decode and Execute read with those that older instructions still have to write.',
    value: 'core/hazards.STALL', from: 'the register numbers in Decode, Execute, Memory and Writeback', to: 'the pipeline control and the selectors of the operands',
    state: (now) => `${capital(hazardText(now))}.`,
    rows: ({ now }) => ([1, 2] as const).map((i) => ({ label: `FORWARD${i}`, text: `${sign(trit(now, `core/hazards.FORWARD${i}`))} ${{ '+': 'from Memory', '0': 'from the registers', '-': 'from Writeback' }[trit(now, `core/hazards.FORWARD${i}`)] ?? ''}` })),
  },
  control: {
    name: 'Pipeline control', about: 'Lets every stage go on, makes it wait, or empties it.',
    value: 'core/control.REDIRECT', from: 'the hazard unit, Execute and Memory', to: 'the PC and the registers between the stages',
    state: (now) => `${capital(controlText(now))}.`,
    rows: ({ now }) => (['ACCEPT', 'ISSUE', 'MOVE_EXECUTE', 'MOVE_MEMORY'] as const).map((name) => ({ label: name, text: sign(trit(now, `core/control.${name}`)) })),
  },
  pc: {
    name: 'Program counter', about: 'The address of the instruction in Fetch.',
    value: 'core/fetch.PC', from: 'the selector in front of the PC', to: 'the instruction cache, the adder and the register between Fetch and Decode',
    state: (now, write) => (on(now, 'core/fetch/pc.EN') ? `Takes ${shown(now, 'core/fetch/pc.D', write)} at the next clock edge.` : 'Keeps its address at the next clock edge.'),
  },
  adder: {
    name: 'Adder of the PC', about: 'Adds the length of the instruction to the PC: 2 + form.',
    value: 'core/fetch.NEXT', from: 'the PC and the top trit of the first tryte', to: 'the selector in front of the PC, and Decode',
    state: (now, write) => (lengthKnown(now) ? `${shown(now, 'core/fetch.PC', write)} + ${lengthOf(now)} = ${shown(now, 'core/fetch.NEXT', write)}.` : 'The length is not known yet, so its sum does not count.'),
  },
  icache: {
    name: 'Instruction cache', about: 'The trytes of program read last: 2,187, or 729 when the processor has the small caches. Three trytes at any address come out in one go.',
    value: 'icache.DATA', from: 'the PC', to: 'the register between Fetch and Decode',
    state: (now) => (!on(now, 'core/fetch.READ') ? 'At rest: Fetch reads nothing.' : on(now, 'icache.HIT') ? 'Has the three trytes.' : on(now, 'icache.MISS') ? 'Does not have them, so they come over the bus.' : 'Switched off, so everything comes over the bus.'),
    rows: ({ now, write }) => [{ label: 'Address', text: shown(now, 'core/fetch.ADDRESS', write) }],
  },
  decoder: {
    name: 'Decoder', about: 'Turns the operation and form of the instruction into the switch settings of all later stages.',
    value: 'core/decode.ALU_OP', from: 'the register between Fetch and Decode', to: 'the register between Decode and Execute',
    state: (now) => (occupied(now, 1) ? `Sets the control lines for ${textIn(now, 1) || 'the instruction'}.` : 'Not used: Decode is empty.'),
    rows: ({ now }) => [{ label: 'Lines set', text: occupied(now, 1) ? linesIn(1, now, null).filter((state) => state.matters).map((state) => (state.level.length > 1 ? `${state.line.name} ${state.meaning}` : `${state.line.name} ${sign(state.level)}`)).join(', ') || 'none' : 'none' }],
  },
  predictor: {
    name: 'Predictor', about: 'Guesses whether a jump will be taken, from 27 counters of one trit.',
    value: 'core/predictor.TARGET', from: 'the next address and the constant', to: 'the selector in front of the PC',
    state: (now, write) => (!on(now, 'core/predictor.ENABLE') ? 'Switched off.' : !mayJump(now) ? 'Not used: there is no jump in Decode that could be guessed.' : on(now, 'core/predictor.TAKE') ? `Guesses that it jumps, to ${shown(now, 'core/predictor.TARGET', write)}.` : 'Guesses that it goes straight on.'),
    rows: ({ now }) => [{ label: 'Counter', text: `${sign(trit(now, 'core/predictor.COUNTER'))} ${{ '+': 'taken lately', '-': 'not taken lately', '0': 'no idea, so jumps backwards count as taken' }[trit(now, 'core/predictor.COUNTER')] ?? ''}` }],
  },
  constant: {
    name: 'Constant', about: 'The constant in the instruction: none, one or two trytes, widened with zeros.',
    value: 'core/decode.IMM', from: 'the second and third tryte of the instruction', to: 'the predictor and the register between Decode and Execute',
    state: (now) => { const count = occupied(now, 1) ? constantsOf(now, 'core/fetchDecode.INSTR') : 0; return count > 0 ? `Used: makes a word of ${tryteCount(count)}.` : `Not used: ${occupied(now, 1) ? `${textIn(now, 1) || 'the instruction'} has no constant` : 'Decode is empty'}.`; },
  },
  registers: {
    name: 'Registers', about: 'Nine registers of 18 trits. Two are read and two can be written in every cycle. A value that is being written can already be read.',
    value: 'core/registers.RD1', from: 'Writeback', to: 'the register between Decode and Execute',
    state: (now, write) => {
      const read = ([1, 2] as const).filter((i) => occupied(now, 1) && on(now, `core/decode.USES${i}`)).map((i) => registerName(now, `core/decode.SOURCE${i}`));
      const written = ([1, 2] as const).filter((i) => on(now, `core/registers.WE${i}`)).map((i) => `${registerName(now, `core/registers.WA${i}`)} becomes ${shown(now, `core/registers.WD${i}`, write)} at the next clock edge`);
      return `${read.length > 0 ? `Reads ${[...new Set(read)].join(' and ')}` : 'Reads nothing that is needed'}. ${written.length > 0 ? `${written.join(', ')}.` : 'Nothing is written.'}`;
    },
    rows: ({ now, write }) => [{ label: 'Hold now', text: REGISTER_NAMES.map((name) => `${name} ${write(contentOf(now, name))}`).join(', ') }],
  },
  jump: {
    name: 'Jump decision', about: 'Decides whether a jump is taken, where to, and whether the guess was right. A trap goes the same way.',
    value: (now) => (traps(now) || on(now, 'core/fetch.REDIRECT') ? 'core/execute.TARGET' : 'core/execute/branch.TARGET'), from: 'the next address, the constant, the flags and operand A', to: 'the selector in front of the PC',
    state: (now, write) => {
      if (traps(now)) {
        return `Used: trap to handler ${shown(now, 'core/execute.TRAP_NUMBER', write, 4)}.`;
      }
      const wrong = on(now, 'core/execute/branch.WRONG');
      return decidesJump(now)
        ? `Used: ${on(now, 'core/execute.TAKEN') ? `the jump is taken, ${wrong ? 'which was not foreseen' : 'as guessed'}` : `the jump is not taken${wrong ? ', so the guess was wrong' : ''}`}.`
        : on(now, 'core/fetch.REDIRECT') ? 'Used: Fetch starts anew.' : 'Not used: there is no jump in Execute.';
    },
  },
  alu: {
    name: 'Arithmetic and logic unit', about: 'Adds, subtracts, compares, shifts and combines two numbers of 18 trits.',
    value: 'core/execute/alu.Y', from: 'operand A and the second input', to: 'the result selector and the address selector',
    state: (now) => (usesAlu(now) ? `Used: ${OPERATIONS[num(now, 'core/decodeExecute.ALU_OP') ?? 0]?.name ?? 'works'}, for ${textIn(now, 2) || 'the instruction'}.` : 'Not used: no instruction needs its result.'),
    rows: ({ now, write }) => [{ label: 'Inputs', text: `${shown(now, 'core/execute/operands.LEFT', write)} and ${shown(now, 'core/execute/operands.RIGHT', write)}` }],
  },
  multiplier: {
    name: 'Multiplier and divider', about: 'Works through one trit per cycle, so an instruction stays here for about twenty cycles.',
    value: 'core/execute/muldiv.Y', from: 'operand A and the second input', to: 'the result selector',
    state: (now) => { const state = multiplierState(now); return state === 'rests' ? 'Not used: at rest.' : state === 'waits' ? 'Starts as soon as Memory is done.' : state === 'starts' ? 'Used: takes its two numbers in.' : `Used: step ${state}.`; },
  },
  special: {
    name: 'Special registers and flags', about: 'S is the sign of the last result, C its carry, I says whether interrupts are allowed.',
    value: 'core/special.FLAGS', from: 'the ALU, traps and MTS', to: 'the result selector and the jump decision',
    state: (now) => (on(now, 'core/execute.DO_FLAGS') ? 'Used: the flags change at the next clock edge.' : 'Not used: the flags stay as they are.'),
    rows: ({ now }) => [{ label: 'Flags', text: (['S', 'C', 'I'] as const).map((name, i) => `${name} ${sign(field(now, 'core/special.FLAGS', i, 1))}`).join(', ') }],
  },
  bus: {
    name: 'Bus', about: 'One bus for Fetch and Memory. Memory goes first, because its instruction is older. The disk, the network and the block mover borrow it now and then; the processor goes on with what its caches have.',
    value: 'bus.A', from: 'Memory or Fetch', to: 'the memory chips and the devices',
    state: (now) => (trit(now, 'bus.RW') === '0' ? (on(now, 'bus.LENT') ? 'Lent to another chip, which does not use it in this cycle.' : 'Not used: the bus is quiet.') : `Used: ${trit(now, 'bus.RW') === '+' ? 'reads' : 'writes'} for ${busGrant(now)}.`),
  },
  dcache: {
    name: 'Data cache', about: 'The trytes of data used last: 2,187, or 729 when the processor has the small caches. Stores go to memory at once and to the cache as well.',
    value: 'core/memory.LOADED', from: 'the register between Execute and Memory', to: 'the register between Memory and Writeback',
    state: (now, write) => {
      const access = trit(now, 'core/executeMemory.ACCESS');
      if (!occupied(now, 3) || access === '0') {
        return `Not used: ${occupied(now, 3) ? `${textIn(now, 3) || 'the instruction'} does not go to memory` : 'Memory is empty'}.`;
      }
      if (on(now, 'core/guard.REFUSED')) {
        return 'Not used: the page guard has refused the access.';
      }
      if (access === '-') {
        return `Used: ${trit(now, 'core/executeMemory.SIZE') === '-' ? lowTryte(now, 'core/executeMemory.STORE', write) : shown(now, 'core/executeMemory.STORE', write)} is stored${on(now, 'core/memory.WAITS') ? ', as soon as the bus is done' : ''}.`;
      }
      return on(now, 'core/memory.WAITS') ? 'Used: the value has not arrived yet.' : `Used: ${on(now, 'dcache.HIT') ? 'it has the value' : 'the bus brings the value'}.`;
    },
    rows: ({ now, write }) => (occupied(now, 3) && (loads(now) || trit(now, 'core/executeMemory.ACCESS') === '-') ? [{ label: 'Address', text: shown(now, 'core/executeMemory.ADDRESS', write) }] : []),
  },
  writeback: {
    name: 'Writeback', about: 'The value on its way into the registers.',
    value: 'core/writeback.VALUE', from: 'the write back selector', to: 'the registers, and Execute if it needs it at once',
    state: (now) => (on(now, 'core/memoryWriteback.WRITES_RD') ? `Used: it goes into ${rdOf(now, 'core/memoryWriteback.INSTR')}.` : `Not used: ${occupied(now, 4) ? `${textIn(now, 4) || 'the instruction'} writes no register` : 'Writeback is empty'}.`),
  },
};

function blockFacts(id: string, scene: Scene): CardFacts | null {
  const plan = BLOCKS.find((candidate) => candidate.id === id);
  const text = BLOCK_TEXTS[id];
  if (!plan || !text) {
    return null;
  }
  const { now, write } = scene;
  const signal = typeof text.value === 'function' ? text.value(now) : text.value;
  return {
    name: text.name,
    own: typeof plan.part === 'function' ? plan.part(now) : plan.part,
    about: text.about,
    values: [{ label: portLabel(signal), facts: valueOfSignal(scene, signal) }],
    before: beforeOf(scene, signal),
    rows: [...(text.rows?.(scene) ?? []), ...ends(text.from, text.to, text.state(now, write))],
  };
}
const portLabel = (signal: Signal): string => capital(wordsOf(portOf(signal), isAddress(signal) ? 'address' : 'data'));

function controlFacts(id: string, scene: Scene): CardFacts | null {
  const [stage, name] = [Number(id.slice(0, 1)) as Stage, id.slice(2)];
  const state = linesIn(stage, scene.now, scene.before).find((candidate) => candidate.line.name === name);
  if (!state) {
    return null;
  }
  const { line, signal, matters } = state;
  return {
    name: capital(wordsOf(name, 'control')),
    own: signal,
    about: `${line.about}.`,
    values: [{ label: null, facts: valueOfSignal(scene, signal) }],
    order: orderText(state),
    before: beforeOf(scene, signal),
    rows: ends(stage === 1 ? 'the decoder' : `the register between ${STAGE_TITLES[(stage - 1) as Stage]} and ${STAGE_TITLES[stage]}`, `where it is needed: ${line.used.map((used) => STAGE_TITLES[used]).join(', ')}`, `${matters ? 'Used: ' : 'Not used: '}${textIn(scene.now, stage) || 'the instruction'} ${matters ? 'follows it' : 'does not ask for it'}.`),
  };
}

const MAKERS = { line: lineFacts, selector: selectorFacts, bar: barFacts, block: blockFacts, control: controlFacts } as const;

/** What the card says about something in the drawing; null when it is not there. */
export const factsOf = (spot: Spot, scene: Scene): CardFacts | null => MAKERS[spot.kind](spot.id, scene);

const LEVELS: Readonly<Record<string, string>> = { '+': 'plus', '0': 'zero', '-': 'minus' };
/** Labels that make a sentence with what follows them. */
const SPOKEN = new Set(['Comes from', 'Goes to']);

/** The card as sentences, for a screen reader. */
export function spoken({ name, about, values = [], before, order, rows = [] }: CardFacts): string {
  const told = values.map(({ facts }) => {
    const instruction = facts?.parts.find((part) => part.name === 'Instruction')?.text;
    const value = !facts ? 'No value yet' : instruction ? capital(instruction) : facts.decimal !== null ? `Value ${facts.decimal}` : LEVELS[facts.signs] ? `Level ${LEVELS[facts.signs]}` : `No valid value, ${facts.note ?? 'unknown'}`;
    return `${value}${before ? `, before the step ${before}` : ''}.`;
  });
  return [
    `${name}.`,
    ...told,
    ...(order ? [`${order}.`] : []),
    ...(about ? [about] : []),
    ...rows.map(({ label, text }) => (label === 'In this cycle' ? text : SPOKEN.has(label) ? `${label} ${text}.` : `${label}: ${text}.`)),
  ].join(' ');
}
