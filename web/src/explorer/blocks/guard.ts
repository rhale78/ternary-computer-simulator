import { LEVEL_MINUS } from '../../net/protocol';
import { lower, upper } from './digits';
import { count } from './text';
import type { BlockPlan, Diagram, WirePlan } from './types';

const GROUPS = ['minus', 'zero', 'plus'] as const;
const SIGNS = ['-', '0', '+'];
/** Three groups of nine: the low two trits of a page number choose one entry in each. */
const SETS = 9;

interface Entry {
  /** + read and write, 0 only read, - empty. */
  right: number | null;
  /** The upper ten trits of its page. */
  tag: number | null;
  /** It is in use and speaks of the page that is asked for. */
  holds: boolean;
  /** It does not hold the page, or its right is not enough. */
  denies: boolean;
}

export interface GuardFacts {
  /** A program asks for memory now, so the answer counts. */
  checks: boolean;
  /** Fetch asks for the page of an instruction. Only programs with virtual addresses do that. */
  checksFetch: boolean;
  page: number | null;
  /** The upper ten trits of the page that is asked for. */
  asked: number | null;
  /** -4 to 4: which entry of each group. */
  set: number | null;
  /** The entries that the three groups offer for this set. */
  kept: Entry[];
  /** The frames that belong to these entries, and the one of the entry that holds the page. */
  frames: (number | null)[];
  frame: number | null;
  wantsToWrite: boolean;
  known: boolean;
  allowed: boolean;
  answer: 'does not look' | 'lets it pass' | 'refuses';
  fills: boolean;
  doing: string;
  /** 0 to 2: the group for the next entry. */
  next: number | null;
  /** The frame for the next entry. The kernel puts it here before it writes the entry. */
  nextFrame: number | null;
}

const RIGHTS = ['empty', 'reads', 'reads, writes'];
const rightText = (right: number | null): string => (right === null ? '?' : RIGHTS[right + 1]!);
const yes = (on: boolean): string => (on ? 'yes' : ' no');

/** A plus or a minus for each group, side by side in one wire. */
const flags = (of: readonly boolean[]): number => of.reduce((sum, on, i) => sum + (on ? 1 : -1) * 3 ** i, 0);

/** Distance of the three groups in the wires between the blocks. */
const STEP = 50;
const eachGroup = <T>(make: (name: (typeof GROUPS)[number], i: number) => [string, T]): Record<string, T> => Object.fromEntries(GROUPS.map(make));

/** A second view of the page guard. Its values are nets of the circuit. */
export const GUARD: Diagram<GuardFacts> = {
  cell: 'PageGuard',
  w: 1301,
  h: 760,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  noteAt: 300,
  note: 'The clock and the reset of the block "the kernel fills it" are left out.',
  nets: {
    ...eachGroup((name, i) => [`entry_${name}`, { width: 11, about: `The entry that group ${SIGNS[i]} offers for this set: the right is the lowest trit, the tag stands above it.` }]),
    ...eachGroup((name, i) => [`frame_${name}`, { width: 12, role: 'address', about: `The frame that belongs to the entry of group ${SIGNS[i]}: the place of its page in memory.` }]),
    holds: { width: 3, role: 'control', about: 'One trit for each group: plus when its entry is in use and speaks of the very page that is asked for.' },
    denies: { width: 3, role: 'control', about: 'One trit for each group: minus when its entry holds the page and allows what the program wants to do.' },
    fills: { width: 1, role: 'control', about: 'Plus while the kernel changes the entries: at the next clock edge one is filled, or all are emptied.' },
    new_entry: { width: 11, about: 'The right and the tag that the kernel puts into an entry.' },
    new_frame: { width: 12, role: 'address', about: 'The frame that the next entry takes with it.' },
    next: { width: 1, about: 'The group into which the next entry goes. It takes a step with every new entry: minus, zero, plus, and minus again.' },
  },
  blocks: {
    new_entries: {
      title: 'the kernel fills it',
      about: 'MTS CYC of the kernel puts a frame here. MTS CAUSE then writes an entry with it, or with a right of minus it empties all of them. The groups take turns.',
      at: [500, 50, 360, 110],
      pins: { NEW_RIGHT: ['N', 46.5], WRITE: ['N', 142.3], WRITE_FRAME: ['N', 333.8], NEW_PAGE: ['W', 12], NEW_FRAME: ['W', 26], NEXT: ['W', 45], FILL: ['W', 60], NEW: ['W', 75], FRAME: ['W', 90] },
    },
    page_entries: {
      title: '27 entries in three groups',
      about: 'The lowest two trits of the page number choose one entry in each group of nine. So three pages have room that agree in these trits.',
      at: [100, 240, 330, 330],
      pins: {
        NEXT: ['N', 200],
        FILL: ['N', 230],
        NEW: ['N', 260],
        NEW_FRAME: ['N', 290],
        SET: ['W', 171],
        ...eachGroup((name, i) => [name.toUpperCase(), ['E', 50 + STEP * i]]),
        ...eachGroup((name, i) => [`FRAME_${name.toUpperCase()}`, ['E', 260 + 20 * i]]),
        CLK: ['S', 56.1],
        RST: ['S', 151.9],
      } as BlockPlan['pins'],
    },
    compare: {
      title: 'three comparators',
      about: 'Each compares the tag of one entry with the page that is asked for. An entry allows reading when it holds the page, and writing when its right is a plus as well.',
      at: [560, 240, 205, 200],
      pins: {
        ACCESS: ['N', 140],
        ...eachGroup((name, i) => [name.toUpperCase(), ['W', 50 + STEP * i]]),
        ASKED: ['W', 180],
        DENIES: ['E', 30],
        HOLDS: ['E', 60],
      } as BlockPlan['pins'],
    },
    verdict: {
      title: 'pass or refuse',
      about: 'The page is known when one group holds it. The guard refuses when a program asks and all three groups deny. Then the kernel is called.',
      at: [940, 60, 230, 260],
      pins: { CHECK_FETCH: ['N', 54.2], CHECK: ['N', 150], DENIES: ['W', 210], HOLDS: ['W', 240], REFUSED: ['E', 40], REFUSED_ANY: ['E', 70], KNOWN: ['E', 100] },
    },
    choice: {
      title: 'the frame of the page',
      about: 'Takes the frame of the group that holds the page. With MAP on, memory is asked with this frame in the place of the page.',
      at: [900, 470, 270, 150],
      pins: { HOLDS: ['N', 20], ...eachGroup((name, i) => [name.toUpperCase(), ['W', 30 + 20 * i]]), FRAME: ['E', 110] } as BlockPlan['pins'],
    },
  },
  bars: [['PAGE', 60, 378, 42]],
  // The wires from the border have a bend each, because the planner places the pins.
  wires: [
    ['PAGE', 'PAGE', 20, [60, 399]],
    ['PAGE[0..1]', [64, 411], 'page_entries.SET'],
    ['PAGE[2..11]', [64, 388], 78, 590, 480, 420, 'compare.ASKED'],
    ['NEW_PAGE', 'NEW_PAGE', 20, 62, 'new_entries.NEW_PAGE'],
    ['NEW_FRAME', 'NEW_FRAME', 40, 76, 'new_entries.NEW_FRAME'],
    ['NEW_RIGHT', 'NEW_RIGHT', 14, 'new_entries.NEW_RIGHT'],
    ['WRITE', 'WRITE', 14, 'new_entries.WRITE'],
    ['WRITE_FRAME', 'WRITE_FRAME', 30, 'new_entries.WRITE_FRAME'],
    ['ACCESS', 'ACCESS', 14, 880, 215, 'compare.ACCESS'],
    ['CHECK_FETCH', 'CHECK_FETCH', 14, 'verdict.CHECK_FETCH'],
    ['CHECK', 'CHECK', 14, 'verdict.CHECK'],
    ['CLK', 'CLK', 740, 'page_entries.CLK'],
    ['RST', 'RST', 740, 'page_entries.RST'],
    ...GROUPS.flatMap((name): WirePlan[] => {
      const pin = name.toUpperCase();
      return [
        [`entry_${name}`, `page_entries.${pin}`, `compare.${pin}`],
        [`frame_${name}`, `page_entries.FRAME_${pin}`, `choice.${pin}`],
      ];
    }),
    ['denies', 'compare.DENIES', 'verdict.DENIES'],
    ['holds', 'compare.HOLDS', 'verdict.HOLDS'],
    ['holds', [920, 300], 'choice.HOLDS'],
    ['next', 'new_entries.NEXT', 300, 'page_entries.NEXT'],
    ['fills', 'new_entries.FILL', 330, 'page_entries.FILL'],
    ['new_entry', 'new_entries.NEW', 360, 'page_entries.NEW'],
    ['new_frame', 'new_entries.FRAME', 390, 'page_entries.NEW_FRAME'],
    ['REFUSED', 'verdict.REFUSED', 1230, 'REFUSED'],
    ['REFUSED_ANY', 'verdict.REFUSED_ANY', 1250, 'REFUSED_ANY'],
    ['KNOWN', 'verdict.KNOWN', 1230, 'KNOWN'],
    ['FRAME', 'choice.FRAME', 1230, 'FRAME'],
  ],
  derive(pins) {
    const page = pins.value('PAGE');
    const set = page === null ? null : lower(page, SETS);
    const asked = page === null ? null : upper(page, SETS);
    const wantsToWrite = pins.level('ACCESS') === LEVEL_MINUS;
    const kept = GROUPS.map((name): Entry => {
      const [right, tag] = [pins.value(`group_${name}.Q`, 0, 1), pins.value(`group_${name}.Q`, 1, 10)];
      const holds = right !== null && right >= 0 && asked !== null && tag === asked;
      return { right, tag, holds, denies: !(holds && (!wantsToWrite || right > 0)) };
    });
    const [checks, checksFetch] = [pins.on('CHECK'), pins.on('CHECK_FETCH')];
    const frames = GROUPS.map((name) => pins.value(`frames_${name}`));
    const fills = pins.on('WRITE');
    const [newRight, newPage, turn] = [pins.value('NEW_RIGHT'), pins.value('NEW_PAGE'), pins.value('NEXT')];
    return {
      checks,
      checksFetch,
      page,
      asked,
      set,
      kept,
      frames,
      // As the two selectors do it: the last group that holds the page, and the first one when none does.
      frame: frames[Math.max(0, kept.findLastIndex(({ holds }) => holds))]!,
      wantsToWrite,
      known: kept.some(({ holds }) => holds),
      allowed: kept.some(({ denies }) => !denies),
      // The circuit has the last word.
      answer: !checks && !checksFetch ? 'does not look' : pins.on('REFUSED_ANY') ? 'refuses' : 'lets it pass',
      fills,
      doing: !fills ? (pins.on('WRITE_FRAME') ? 'takes a frame' : 'nothing') : newRight === -1 ? 'empties all' : `fills set ${newPage === null ? '?' : lower(newPage, SETS)}`,
      next: turn === null ? null : turn + 1,
      nextFrame: pins.value('frame'),
    };
  },
  drive(facts, wires, pins) {
    // In this circuit yes is + and no is -.
    GROUPS.forEach((name, i) => {
      const { right, tag } = facts.kept[i]!;
      wires.value(`entry_${name}`, right === null || tag === null ? null : right + 3 * tag);
      wires.value(`frame_${name}`, facts.frames[i]!);
    });
    wires.value('holds', flags(facts.kept.map(({ holds }) => holds)));
    wires.value('denies', flags(facts.kept.map(({ denies }) => denies)));
    wires.value('new_frame', facts.nextFrame);
    wires.value('fills', facts.fills ? 1 : -1);
    wires.value('next', facts.next === null ? null : facts.next - 1);
    const [right, page] = [pins.value('NEW_RIGHT'), pins.value('NEW_PAGE')];
    wires.value('new_entry', right === null || page === null ? null : right + 3 * upper(page, SETS));
  },
  faces(facts) {
    const { set, kept } = facts;
    const holder = kept.findLastIndex(({ holds }) => holds);
    const pageOf = (tag: number | null): number | null => (tag === null || set === null ? null : tag * SETS + set);
    return {
      page_entries: {
        kind: 'rows',
        rows: [
          ['page asked for', count(facts.page, 6)],
          ['its set', count(set, 6)],
          ...kept.map(({ right, tag }, i): [string, string] => [
            `group ${SIGNS[i]}`,
            `${right === -1 ? '' : `page ${count(pageOf(tag), 6)}`.padEnd(11)} ${rightText(right).padStart(13)}`.padStart(25),
          ]),
        ],
        ...(holder < 0 ? {} : { mark: 2 + holder }),
      },
      compare: {
        kind: 'rows',
        rows: kept.flatMap(({ holds, denies }, i): [string, string][] => [
          [`group ${SIGNS[i]} holds it`, yes(holds)],
          [facts.wantsToWrite ? 'and may write' : 'and may read', yes(!denies)],
        ]),
      },
      verdict: {
        kind: 'rows',
        rows: [
          ['a program asks', yes(facts.checks)],
          ['Fetch asks', yes(facts.checksFetch)],
          ['page known', yes(facts.known)],
          ['one allows it', yes(facts.allowed)],
          ['so it', facts.answer.padStart(13)],
        ],
      },
      new_entries: {
        kind: 'rows',
        rows: [
          ['now', facts.doing.padStart(15)],
          ['next goes into', `group ${facts.next === null ? '?' : SIGNS[facts.next]}`],
          ['with the frame', count(facts.nextFrame, 6)],
        ],
      },
      choice: {
        kind: 'rows',
        rows: [...facts.frames.map((frame, i): [string, string] => [`group ${SIGNS[i]}`, count(frame, 6)]), ['so the frame is', facts.known ? count(facts.frame, 6) : '     -']],
        ...(facts.known ? { mark: kept.findLastIndex(({ holds }) => holds) } : {}),
      },
    };
  },
};
