import type { CellDto } from '../../net/protocol';
import { CONTROL_LINES } from '../../datapath/model/control';
import { noteOf } from '../blocks/build';
import { familyOf } from '../layout/outline';
import type { WireName } from './words';

/** What the important wires are for. Taken from the texts of the design and docs/spec/05-circuits.md; the key is the name in the design without its part. */
const ABOUT: Readonly<Record<string, string>> = {
  ADDRESS_BUS: 'Says which place in memory or which port is meant.',
  DATA_BUS: 'Carries up to three trytes between the processor, memory and devices. One chip drives it at a time.',
  READ_WRITE: 'Tells memory and devices what to do: + read, 0 nothing, - write.',
  RW: 'Tells memory and devices what to do: + read, 0 nothing, - write.',
  SPACE: 'Tells memory from ports.',
  READY: 'Says that the other side has done its work, so waiting can end.',
  CLK: 'The beat of the machine. Registers take over new values when it rises to +.',
  CLOCK: 'The beat of the machine. Registers take over new values when it rises to +.',
  RST: 'Puts registers into their first state.',
  RESET: 'Puts registers into their first state.',
  PC: 'Address of the instruction.',
  NEXT: 'Address of the instruction that follows.',
  INSTR: 'The three trytes that were read at the PC: the instruction with its constants.',
  INSTRUCTION: 'The three trytes that were read at the PC: the instruction with its constants.',
  TARGET: 'Where a jump goes.',
  JUMP_TARGET: 'Where a jump goes.',
  REDIRECT: 'Sends the PC elsewhere, because a jump or a trap was settled in Execute.',
  PREDICT: 'The predictor expects a jump to be taken.',
  PREDICTED: 'Where the predictor sends the PC.',
  VALID: 'There is an instruction here; - means an empty slot.',
  STALL: 'An instruction has to wait for a value that is not ready.',
  RUN: 'Lets the pipeline go on.',
  IMM: 'The constant from the instruction.',
  SOURCE1: 'Number of the register that gives operand A.',
  SOURCE2: 'Number of the register that is read second.',
  RD1: 'What the register at read port 1 holds.',
  RD2: 'What the register at read port 2 holds.',
  WE1: 'Lets write port 1 store its value.',
  WE2: 'Lets write port 2 store its value.',
  FORWARD1: 'Takes operand A from a later stage, where it is newer than in the register file.',
  FORWARD2: 'Takes operand B from a later stage, where it is newer than in the register file.',
  CIN: 'What the lower place carries over.',
  COUT: 'What does not fit and goes to the next place.',
  CC: 'Which condition the instruction asks for.',
  EPC: 'Where RETI goes back to after a trap.',
  EFL: 'The flags and the mode as they were before the trap.',
  IVEC: 'Where the table of trap handlers begins.',
  FLAGS: 'Sign, carry, interrupt switch and mode.',
  REFUSED: 'The page guard stops this load or store. It becomes a trap.',
  PAGE_KNOWN: 'The page guard has an entry for the page. With a refusal: the page is only for reading.',
  GUARDED: 'Loads and stores have to pass the page guard: it is on, and this is not the kernel.',
  ORDINARY: 'An ordinary program runs, which must leave some instructions to the kernel.',
  FORBIDDEN: 'This instruction belongs to the kernel. It becomes a trap.',
  WRITE_GUARD: 'Puts an entry into the page guard, or empties it.',
  HIT: 'The cache holds what was asked for.',
  MISS: 'The cache does not hold it, so the bus has to fetch it.',
  TAG: 'The part of the address that a cache place remembers, to tell which one it holds.',
  INDEX: 'The part of the address that picks the place in the cache.',
  IRQ: 'A device asks for attention.',
  INTERRUPT: 'The interrupt controller has a request for the processor.',
  INTERRUPT_LINES: 'One wire for each device that asks for attention.',
  VEC: 'Number of the trap handler for the waiting interrupt.',
  VECTOR: 'Number of the trap handler for the waiting interrupt.',
  HOLD: 'Another chip asks for the bus.',
  HLDA: 'The processor has left the bus to another chip.',
  STOP: 'Asks the processor to stand still, for a debugger.',
  STOPPED: 'The processor stands still, and nothing is under way.',
  LENT: 'The processor does not have the bus.',
  STORE: 'The data that an instruction writes to memory.',
  LOADED: 'The data that came from memory.',
  WRITEBACK_VALUE: 'The result on its way into the register file.',
  PLUS_5_VOLTS: 'The supply for level +.',
  ZERO_VOLTS: 'The middle supply, for level 0.',
  MINUS_5_VOLTS: 'The supply for level -.',
  PLUS_9_VOLTS: 'Comes from the power socket; a regulator makes +5 V of it.',
  MINUS_9_VOLTS: 'Comes from the power socket; a regulator makes -5 V of it.',
};

/** Some short names mean something else in other modules. These explanations hold only for this many trits, or in these modules. */
const ONLY: Readonly<Record<string, number | readonly string[]>> = {
  NEXT: 18,
  PREDICTED: 18,
  EPC: 18,
  IVEC: 18,
  EFL: 4,
  FLAGS: 4,
  HOLD: 1,
  RUN: ['Core', 'FetchStage', 'PipelineControl'],
  HIT: ['CacheBank', 'DataCache', 'InstructionCache', 'StoreUpdate', 'T18'],
  INDEX: ['CacheBank', 'CacheSram', 'DataCache', 'InstructionCache', 'StoreUpdate'],
};

function known(key: string, width: number, cell: string): string | undefined {
  if (key === 'PREDICTED' && width === 1) {
    return 'The predictor expected this jump to be taken.';
  }
  const only = ONLY[key];
  const holds = only === undefined || (typeof only === 'number' ? only === width : only.includes(familyOf(cell)));
  return holds ? ABOUT[key] : undefined;
}

const lineOf = (name: WireName) => (name.net.role === 'control' ? CONTROL_LINES.find((line) => line.name === bare(name)) : undefined);

/** The name in the design without part and trits, in capitals. */
const bare = ({ net }: WireName): string => net.name.replace(/^.*\./, '').replace(/^(NEXT|X|M|W|D)_/, '').toUpperCase();

/** What a wire is for, in one sentence, or null when the design does not say. */
export function aboutWire(name: WireName, cell: CellDto): string | null {
  const drawn = noteOf(cell, name.net.name);
  if (drawn) {
    return drawn;
  }
  const line = lineOf(name);
  if (line) {
    return `${line.about}.`;
  }
  const full = name.net.name.replace(/^.*\./, '').toUpperCase();
  const text = known(full, name.net.width, cell.name) ?? known(bare(name), name.net.width, cell.name);
  if (text) {
    return text;
  }
  return fromText(name.net.name.replace(/^.*\./, ''), cell);
}

/** A sentence of the module's own text that begins with the name of the wire. */
function fromText(name: string, cell: CellDto): string | null {
  if (name.length < 2 || !/^[A-Z]/.test(name)) {
    return null;
  }
  const text = `${cell.summary} ${cell.doc}`.replace(/[*`]/g, '');
  const sentence = text.split(/(?<=[.!?])\s+/).find((one) => new RegExp(`^${name}\\b`).test(one));
  return sentence && sentence.length < 170 ? sentence : null;
}

/** Whether the levels of a wire order something, whatever its present one is. */
export const givesOrders = (name: WireName): boolean => lineOf(name) !== undefined;

/** What the present level of a control line orders. */
export function orderOf(name: WireName, signs: string): string | null {
  const line = lineOf(name);
  if (!line || /[~!]/.test(signs)) {
    return null;
  }
  if (typeof line.says === 'function') {
    return line.says([...signs].reduce((sum, sign) => sum * 3 + '-0+'.indexOf(sign) - 1, 0));
  }
  const says = line.says[signs as '-' | '0' | '+'];
  return says ? `${signs} : ${says}` : null;
}
