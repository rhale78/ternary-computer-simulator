import type { PipelineBlock } from '../../net/protocol';

type Cycle = PipelineBlock['history'][number];

/** One run of one instruction through the stages: a row of the diagram. */
export interface Passage {
  id: string;
  address: number;
  /** Cycle of the first cell. */
  from: number;
  /** Stage in each cycle from there on, 0 fetch to 4 writeback. */
  stages: number[];
  /** Fetched on a wrong path and thrown away. */
  dropped: boolean;
}

/** What the present cycle would be called in the history. The server names a cycle only when it is over. */
function eventNow({ stages, stall }: PipelineBlock): string | null {
  const [fetch, decode, execute, memory] = stages.map((stage) => stage.note);
  return execute.startsWith('trap')
    ? execute
    : execute.startsWith('wrong guess')
      ? 'wrong guess'
      : memory === 'waits for the bus'
        ? 'waits for memory'
        : decode === 'waits for a register'
          ? decode
          : execute === 'calculates'
            ? execute
            : fetch === 'waits for memory' || stall?.startsWith('Fetch waits')
              ? 'waits for code'
              : stall?.startsWith('The CPU sleeps')
                ? 'sleeps'
                : null;
}

/**
 * The history holds the cycles that are over, and the stages show the one that has begun. With that one as the last
 * column, table and stages say the same.
 */
export function withPresent<T extends PipelineBlock>(block: T, cycle: number | null): T {
  if (!block.live || block.stages.length < 5) {
    return block;
  }
  const last = block.history.at(-1)?.cycle ?? null;
  const now = cycle !== null && (last === null || cycle > last) ? cycle : (last ?? 0) + 1;
  const slots = block.stages.map((stage) => (stage.valid ? stage.address : null));
  return { ...block, history: [...block.history, { cycle: now, slots, event: eventNow(block) }] };
}

const LETTERS = 'FDEMW';
const WRITEBACK = 4;

export const letters = (row: Passage): string => row.stages.map((stage) => LETTERS[stage]).join('');

/**
 * Finds out which address in one cycle is the same instruction as which address in the next. Instructions never
 * overtake each other, so going from the oldest to the youngest and taking the oldest that fits is enough.
 */
export function followInstructions(history: Cycle[]): Passage[] {
  const rows: Passage[] = [];
  let last: Cycle | null = null;
  let there: (Passage | null)[] = [];
  for (const cycle of history) {
    if (last && last.cycle + 1 !== cycle.cycle) {
      there = [];
    }
    const now: (Passage | null)[] = [null, null, null, null, null];
    const taken = new Set<Passage>();
    for (let stage = WRITEBACK; stage >= 0; stage--) {
      const address = cycle.slots[stage];
      if (address === null) {
        continue;
      }
      // Writeback empties every cycle unless the whole pipeline stands still.
      const stays = stage < WRITEBACK || last?.event === 'waits for memory' ? there[stage] : null;
      const row = [stays, there[stage - 1]].find((candidate) => candidate && candidate.address === address && !taken.has(candidate));
      if (row) {
        row.stages.push(stage);
        taken.add(row);
        now[stage] = row;
      } else {
        now[stage] = { id: `${cycle.cycle}-${stage}`, address, from: cycle.cycle, stages: [stage], dropped: false };
      }
    }
    for (const row of there.slice(0, WRITEBACK)) {
      if (row && !taken.has(row)) {
        row.dropped = true;
      }
    }
    for (let stage = WRITEBACK; stage >= 0; stage--) {
      const row = now[stage];
      if (row && !taken.has(row)) {
        rows.push(row);
      }
    }
    there = now;
    last = cycle;
  }
  return rows;
}

export function summary(history: Cycle[]): { cycles: number; finished: number; waiting: number } {
  const stands = (event: string | null | undefined): boolean => event === 'waits for memory';
  return {
    cycles: history.length,
    // An instruction that is held in writeback counts once, when it leaves.
    finished: history.filter((cycle) => cycle.slots[WRITEBACK] !== null && !stands(cycle.event)).length,
    waiting: history.filter((cycle) => cycle.event?.startsWith('waits') || cycle.event === 'calculates').length,
  };
}

/** The register an instruction delivers, as far as its text tells. */
const resultOf = (text: string): string | null => /^\w+ ([A-EXY]|FP|SP)\b/.exec(text)?.[1] ?? null;
const quote = (text: string): string => (text ? `'${text}'` : 'an instruction');
const capital = (text: string): string => text[0].toUpperCase() + text.slice(1);

/** The latest thing worth explaining, in plain words. */
export function explain(block: PipelineBlock, textOf: (address: number) => string): { cycle: number | null; text: string } | null {
  const forward = block.forwards[0];
  if (forward && !block.stall) {
    const user = block.stages.find((stage) => stage.name === 'execute')?.text ?? '';
    const source = block.stages.find((stage) => stage.name === forward.from)?.text ?? '';
    return {
      cycle: null,
      text: `${capital(quote(user))} needs ${forward.register}, which ${quote(source)} has only just ${/^(LD|POP)/.test(source) ? 'loaded' : 'computed'}. The value is passed on directly instead of waiting for the register to be written.`,
    };
  }
  const cycle = block.history.findLast((candidate) => candidate.event !== null);
  if (!cycle || !cycle.event) {
    return null;
  }
  const at = (stage: number): string => {
    const address = cycle.slots[stage];
    return address === null ? '' : textOf(address);
  };
  return { cycle: cycle.cycle, text: say(cycle.event, at, cycle.slots) };
}

function say(event: string, at: (stage: number) => string, slots: (number | null)[]): string {
  switch (event) {
    case 'waits for a register': {
      const register = resultOf(at(2));
      return register
        ? `${capital(quote(at(1)))} had to wait in decode: it needs ${register}, and ${quote(at(2))} was still getting it from memory.`
        : `${capital(quote(at(1)))} had to wait in decode for a register that an older instruction had yet to deliver.`;
    }
    case 'waits for memory':
      return `${capital(quote(at(3)))} waited for the bus. Memory is slower than the CPU, and everything behind it stood still.`;
    case 'waits for code':
      return 'Fetch waited for the bus: the next instruction was not in the instruction cache and had to come from memory.';
    case 'wrong guess': {
      const lost = [slots[0], slots[1]].filter((slot) => slot !== null).length;
      return `The guess for ${quote(at(2))} was wrong. ${lost} ${lost === 1 ? 'instruction' : 'instructions'} fetched after it ${lost === 1 ? 'was' : 'were'} thrown away, and fetching starts again at the right place.`;
    }
    case 'calculates':
      return `${capital(quote(at(2)))} takes many cycles in execute: multiplying and dividing work through one trit per cycle.`;
    case 'sleeps':
      return 'The CPU sleeps. An interrupt, for example from the clock or a key, will wake it.';
    default:
      return event.startsWith('trap')
        ? `${capital(quote(at(2)))} was interrupted by trap ${event.slice(5)}. The CPU goes to the operating system and comes back later.`
        : capital(event);
  }
}
