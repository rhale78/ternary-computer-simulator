/** Two threads of one program, taking turns by hand: one instruction, or one call for a mutex, at a time. */

export type Who = 0 | 1;

export type Instruction = { do: 'load' | 'add' | 'store'; text: string } | { do: 'lock' | 'unlock'; mutex: string; text: string };

export interface Moment {
  /** The instruction that each thread has before it. */
  at: [number, number];
  /** Register B of each thread. null: nothing loaded yet. */
  registers: [number | null, number | null];
  counter: number;
  holders: Record<string, Who | undefined>;
  /** The mutex that a thread is asleep for. */
  waits: [string | null, string | null];
}

export type Outcome = 'running' | 'correct' | 'lost' | 'stuck';

export const BEGIN: Moment = { at: [0, 0], registers: [null, null], counter: 0, holders: {}, waits: [null, null] };

// What the compiler makes of counter++ in RACE.C.
const COUNT: Instruction[] = [
  { do: 'load', text: 'LD B, [counter]' },
  { do: 'add', text: 'ADD B, 1' },
  { do: 'store', text: 'ST [counter], B' },
];
const lock = (mutex: string): Instruction => ({ do: 'lock', mutex, text: `mutex_lock(&${mutex})` });
const unlock = (mutex: string): Instruction => ({ do: 'unlock', mutex, text: `mutex_unlock(&${mutex})` });
const GUARDED = [lock('door'), ...COUNT, unlock('door')];

export const PROGRAMS = {
  counter: [COUNT, COUNT],
  mutex: [GUARDED, GUARDED],
  two: [
    [lock('left'), lock('right'), unlock('right'), unlock('left')],
    [lock('right'), lock('left'), unlock('left'), unlock('right')],
  ],
} satisfies Record<string, Program>;

export type Program = [Instruction[], Instruction[]];

const put = <T,>([first, second]: [T, T], who: Who, value: T): [T, T] => (who === 0 ? [value, second] : [first, value]);

export const mayGoOn = (program: Program, moment: Moment, who: Who): boolean => moment.at[who] < program[who].length && moment.waits[who] === null;

/** The moment after this thread has gone on by one instruction. The same moment when it cannot. */
export function next(program: Program, moment: Moment, who: Who): Moment {
  if (!mayGoOn(program, moment, who)) {
    return moment;
  }
  const other: Who = who === 0 ? 1 : 0;
  const instruction = program[who][moment.at[who]];
  const after = { ...moment, at: put(moment.at, who, moment.at[who] + 1) };
  switch (instruction.do) {
    case 'load':
      return { ...after, registers: put(moment.registers, who, moment.counter) };
    case 'add':
      return { ...after, registers: put(moment.registers, who, (moment.registers[who] ?? 0) + 1) };
    case 'store':
      return { ...after, counter: moment.registers[who] ?? 0 };
    case 'lock':
      return moment.holders[instruction.mutex] === undefined
        ? { ...after, holders: { ...moment.holders, [instruction.mutex]: who } }
        : { ...moment, waits: put(moment.waits, who, instruction.mutex) };
    case 'unlock':
      // As in TernDOS: the mutex goes straight to the one who waits.
      return moment.waits[other] === instruction.mutex
        ? { ...after, at: put(after.at, other, moment.at[other] + 1), waits: put(moment.waits, other, null), holders: { ...moment.holders, [instruction.mutex]: other } }
        : { ...after, holders: { ...moment.holders, [instruction.mutex]: undefined } };
  }
}

export function outcome(program: Program, moment: Moment): Outcome {
  if (mayGoOn(program, moment, 0) || mayGoOn(program, moment, 1)) {
    return 'running';
  }
  if (moment.waits[0] !== null || moment.waits[1] !== null) {
    return 'stuck';
  }
  const additions = program.flat().filter((instruction) => instruction.do === 'store').length;
  return moment.counter === additions ? 'correct' : 'lost';
}
