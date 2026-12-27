import type { Counters, Features } from '../../net/protocol';

export type CauseId = 'work' | 'instructions' | 'data' | 'bus' | 'loadUse' | 'noForwarding' | 'mulDiv' | 'branch' | 'flush' | 'trap' | 'oneAtATime' | 'asleep' | 'lent';

export interface Cause {
  id: CauseId;
  name: string;
  /** What the hardware does in such a cycle. */
  happens: string;
  /** Which switch or which change of the program makes this part smaller. */
  helps: (features: Features) => string;
  /** The step of a lesson that shows it. Without one, the pipeline itself is the example. */
  lesson?: { id: string; step: string };
}

/** In the order in which the server counts them (CycleCause.cs). */
export const CAUSES: Cause[] = [
  {
    id: 'work',
    name: 'Work',
    happens: 'The next instruction moved from Fetch to Decode and later finished. Each finished instruction counts one such cycle.',
    helps: () => 'Only a program with fewer instructions makes this part smaller.',
    lesson: { id: 'pipeline', step: 'An assembly line' },
  },
  {
    id: 'instructions',
    name: 'Instruction from memory',
    happens: 'Fetch waited while an instruction came over the bus from memory.',
    helps: (features) =>
      features.icache
        ? `A loop that fits into the ${features.largeCache ? '2,187' : '729'} trytes of the instruction cache needs the bus only in its first round.`
        : 'Switch the instruction cache on. Then only the first round of a loop has to wait.',
    lesson: { id: 'caches', step: 'The long way' },
  },
  {
    id: 'data',
    name: 'Data from memory',
    happens: 'The instruction in Memory waited for its own load or store, or for a device.',
    helps: (features) =>
      features.dcache
        ? 'Keep values in registers, and use data that lie close together. Stores always go to memory, with or without the cache.'
        : 'Switch the data cache on, or keep values in registers. Stores always go to memory.',
    lesson: { id: 'caches', step: 'Keep a copy' },
  },
  {
    id: 'bus',
    name: 'Bus taken',
    happens: 'Fetch and Memory needed the bus at the same time. There is only one, so one of them waited for the other.',
    helps: (features) =>
      features.icache ? 'It happens when a load or store meets a miss in the instruction cache. Shorter loops miss less often.' : 'Switch the instruction cache on. Then Fetch seldom needs the bus.',
    lesson: { id: 'caches', step: 'The long way' },
  },
  {
    id: 'loadUse',
    name: 'Value still loading',
    happens: 'An instruction needed the value that the load just before it was still fetching. Even forwarding cannot deliver it earlier.',
    helps: () => 'Put an instruction that does not need the value between the two.',
    lesson: { id: 'pipeline', step: 'When one needs the other' },
  },
  {
    id: 'noForwarding',
    name: 'Register not written yet',
    happens: 'An instruction waited in Decode until an earlier one had written the register it reads.',
    helps: () => 'Switch forwarding on. Then results go straight to the next instruction.',
    lesson: { id: 'pipeline', step: 'Without forwarding' },
  },
  {
    id: 'mulDiv',
    name: 'Multiply and divide',
    happens: 'The instruction in Execute multiplied or divided, one step per cycle, and all behind it waited.',
    helps: () => 'Move it out of the loop. A shift by 1, 2 or 3 trits multiplies by 3, 9 or 27 in one cycle. To the right it divides, but rounds to the nearest number, where DIV cuts off.',
  },
  {
    id: 'branch',
    name: 'Jump',
    happens: 'A jump, call or return went elsewhere, and what had been fetched behind it was thrown away.',
    helps: (features) =>
      features.pipeline && !features.prediction
        ? 'Switch branch prediction on, or use fewer jumps.'
        : 'Use fewer jumps and calls in the loop, and branches that mostly go the same way.',
    lesson: { id: 'prediction', step: 'A fork in the line' },
  },
  {
    id: 'flush',
    name: 'Switches changed',
    happens: 'The program changed the features of the CPU, and Fetch and Decode had to start again.',
    helps: () => 'Change the switches less often. Few programs do it at all.',
  },
  {
    id: 'trap',
    name: 'Interrupt or system call',
    happens: 'The CPU went into a handler of the kernel or came back from one, and the pipeline had to be filled again.',
    helps: () => 'Call the kernel less often, for example to print a whole line instead of single characters.',
    lesson: { id: 'processes', step: 'The beat' },
  },
  {
    id: 'oneAtATime',
    name: 'One at a time',
    happens: 'The next instruction waited outside until the one before it had passed all five stages.',
    helps: (features) => (features.pipeline ? 'With the pipeline on it only happens when the simulator takes the machine out of the gates again.' : 'Switch the pipeline on. Then up to five instructions are in work at once.'),
    lesson: { id: 'pipeline', step: 'An assembly line' },
  },
  {
    id: 'asleep',
    name: 'Asleep',
    happens: 'No program had work, so the CPU slept until the next interrupt.',
    helps: () => 'Nothing is lost here. Sleep is left out of the cycles per instruction.',
    lesson: { id: 'processes', step: 'Doing nothing well' },
  },
  {
    id: 'lent',
    name: 'Bus lent to the block mover',
    happens: 'The block mover U19 copied, filled or searched memory, and Fetch had to wait until it gave the bus back.',
    helps: () => 'Nothing is wrong here. For a large block the same work with loads and stores would take longer.',
  },
];

export interface Group {
  id: string;
  name: string;
  color: string;
  causes: CauseId[];
}

/**
 * Seven parts are as many as the eye can tell apart in a stack. The colours are far from the red and blue of the trits and were checked
 * for all kinds of colour vision between neighbours; grey is for the two in which no part of the CPU is held up.
 */
export const GROUPS: Group[] = [
  { id: 'work', name: 'Work', color: '#0b8a6a', causes: ['work'] },
  { id: 'fetch', name: 'Waiting for instructions', color: '#c98500', causes: ['instructions', 'bus', 'lent'] },
  { id: 'data', name: 'Waiting for data', color: '#7a4fc0', causes: ['data'] },
  { id: 'registers', name: 'Waiting for a register', color: '#7f9410', causes: ['loadUse', 'noForwarding'] },
  { id: 'jumps', name: 'Jumps and interrupts', color: '#a8449a', causes: ['branch', 'trap', 'flush'] },
  { id: 'arithmetic', name: 'Multiply and divide', color: '#a35a1a', causes: ['mulDiv'] },
  { id: 'single', name: 'One at a time', color: '#6f7d77', causes: ['oneAtATime'] },
  { id: 'asleep', name: 'Asleep', color: '#bac7bf', causes: ['asleep'] },
];

const INDEX = Object.fromEntries(CAUSES.map(({ id }, i) => [id, i])) as Record<CauseId, number>;

/** The gates may first take a cycle for work and learn later that its instruction was dropped, so a short stretch can count less than nothing. */
const cyclesOf = (counters: Counters, id: CauseId): number => Math.max(0, counters.causes[INDEX[id]] ?? 0);

export const groupOf = (id: CauseId): Group => GROUPS.find(({ causes }) => causes.includes(id))!;

export const groupCycles = (counters: Counters): number[] => GROUPS.map(({ causes }) => causes.reduce((sum, id) => sum + cyclesOf(counters, id), 0));

/** The cycles per instruction, cut into the groups. Sleep is not part of it. Null when nothing ran. */
export function perInstruction(counters: Counters): number[] | null {
  return counters.instructions === 0 ? null : groupCycles(counters).map((cycles, i) => (GROUPS[i].id === 'asleep' ? 0 : cycles / counters.instructions));
}

export const total = (stack: number[]): number => stack.reduce((sum, value) => sum + value, 0);

export interface CauseRow {
  cause: Cause;
  cycles: number;
  share: number;
}

export function causeRows(counters: Counters): { rows: CauseRow[]; none: Cause[] } {
  const all = CAUSES.map((cause) => ({ cause, cycles: cyclesOf(counters, cause.id) }));
  const sum = all.reduce((cycles, row) => cycles + row.cycles, 0);
  const rows = all.filter(({ cycles }) => cycles > 0).map((row) => ({ ...row, share: row.cycles / sum }));
  const first = (row: CauseRow): number => (row.cause.id === 'work' ? 1 : 0);
  return { rows: rows.sort((a, b) => first(b) - first(a) || b.cycles - a.cycles), none: all.filter(({ cycles }) => cycles === 0).map(({ cause }) => cause) };
}

/** One path per group. A sample is an average over half a second, so it is a column and not a point on a line. */
export function stackPaths(samples: (number[] | null)[], capacity: number, width: number, height: number, max: number): string[] {
  const groups = samples.find((sample) => sample !== null)?.length ?? 0;
  const paths = Array<string>(groups).fill('');
  const x = (i: number): number => Math.round(((capacity - samples.length + i) * width) / capacity);
  const y = (value: number): number => Math.round(height - (Math.min(value, max) / max) * height);
  samples.forEach((sample, i) => {
    let sum = 0;
    sample?.forEach((value, group) => {
      const bottom = y(sum) - (sum > 0 ? 1 : 0);
      sum += value;
      const top = y(sum);
      if (value > 0 && top < bottom) {
        paths[group] += `M${x(i)} ${top}H${x(i + 1)}V${bottom}H${x(i)}Z`;
      }
    });
  });
  return paths;
}

/** Which part of the stack moved most from one run to the next. Null below a hundredth of the cycles. */
export function biggestChange(before: Counters, after: Counters): string | null {
  const [old, now] = [groupCycles(before), groupCycles(after)];
  const change = now.map((cycles, i) => cycles - old[i]);
  const most = change.reduce((best, value, i) => (Math.abs(value) > Math.abs(change[best]) ? i : best), 0);
  if (Math.abs(change[most]) <= before.cycles / 100) {
    return null;
  }
  return `${GROUPS[most].name} ${change[most] < 0 ? 'shrank' : 'grew'} most, from ${old[most].toLocaleString('en')} to ${now[most].toLocaleString('en')} cycles.`;
}
