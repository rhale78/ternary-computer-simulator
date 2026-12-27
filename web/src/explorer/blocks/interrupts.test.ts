import { describe, expect, it } from 'vitest';
import { INTERRUPTS } from './interrupts';
import { dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';

const cell = PARTS['InterruptController']!;
const LINES = Array.from({ length: 9 }, (_, i) => i);

/** The nets as InterruptChip.cs wires them. Inside the chip yes is + and no is -. */
function chip(pending: number, enabled: number, extra: Levels = {}): Levels {
  const has = (set: number, line: number): boolean => ((set >> line) & 1) === 1;
  const yes = (on: boolean): number => (on ? 1 : -1);
  const first = LINES.find((line) => has(pending & enabled, line));
  const from = extra['SECOND'] === 1 ? 9 : 0;
  return {
    ...Object.fromEntries(
      LINES.flatMap((i) => [
        [`line${i}.PENDING`, yes(has(pending, i))],
        [`line${i}.ENABLED`, yes(has(enabled, i))],
        [`line${i}.ACTIVE`, yes(has(pending & enabled, i))],
      ]),
    ),
    'priority.LINE': (first ?? 3) - 4,
    'vector.CURRENT': first === undefined ? -1 : from + first,
    SECOND: -1,
    IRQ_IN: -1,
    VEC_IN: 0,
    IRQ: yes(first !== undefined || extra['IRQ_IN'] === 1),
    VEC: first === undefined ? (extra['VEC_IN'] ?? 0) : -10 - from - first,
    ...extra,
  };
}

describe('the block view of the interrupt controller', () => {
  it('names the lines that wait, the enabled ones and the one that wins', () => {
    const next = dice(9);
    for (let round = 0; round < 300; round++) {
      const [pending, enabled] = [next(0, 511), next(0, 511)];
      const pins = pinsOf(cell, chip(pending, enabled));
      const facts = INTERRUPTS.derive(pins, null, 'u9');
      expect(facts.waits).toEqual(LINES.map((i) => ((pending >> i) & 1) === 1));
      expect(facts.enabled).toEqual(LINES.map((i) => ((enabled >> i) & 1) === 1));
      const both = pending & enabled;
      expect(facts.wins).toBe(both === 0 ? null : Math.log2(both & -both));
      const wires = wiresOf(INTERRUPTS, cell, pins, facts);
      expect(wires.value('active')).toBe(LINES.reduce((sum, i) => sum + (((both >> i) & 1) === 1 ? 1 : -1) * 3 ** i, 0));
      expect(wires.value('line')).toBe(both === 0 ? pins.value('priority.LINE') : facts.wins! - 4);
    }
  });

  it('passes on what the chip behind it says when none of its own lines is active', () => {
    const behind = { IRQ_IN: 1, VEC_IN: -20 };
    const own = pinsOf(cell, chip(4, 511, behind));
    expect(INTERRUPTS.derive(own, null, 'u9')).toMatchObject({ second: false, wins: 2, vector: -12, passes: false });
    expect(wiresOf(INTERRUPTS, cell, own, INTERRUPTS.derive(own, null, 'u9')).value('own_vector')).toBe(-12);
    const idle = pinsOf(cell, chip(4, 0, behind));
    const facts = INTERRUPTS.derive(idle, null, 'u9');
    expect(facts).toMatchObject({ wins: null, vector: null, passes: true });
    expect(wiresOf(INTERRUPTS, cell, idle, facts).value('any')).toBe(-1);
    expect(INTERRUPTS.faces(facts)['own_or_behind']).toMatchObject({ rows: [['tells', '  behind']] });
  });

  it('numbers the lines of the second chip from 9 and its registers from 126', () => {
    const pins = pinsOf(cell, chip(3, 2, { SECOND: 1, SELECT: 1, REG: 0, RW: 1, READY: 1, D: 0, 'access.READ0': 1 }));
    const facts = INTERRUPTS.derive(pins, null, 'u24');
    expect(facts).toMatchObject({ second: true, wins: 1, vector: -20 });
    const faces = INTERRUPTS.faces(facts);
    expect(faces['priority_encoder']).toMatchObject({ rows: [['any', 'yes'], ['first', '  10 mover']] });
    expect(faces['latches_and_switches']).toMatchObject({ mark: 1, rows: expect.arrayContaining([['9 alarm', 'waits  off    ']]) });
    expect(JSON.stringify(faces['latches_and_switches'])).toContain('"11 math"');
    expect(faces['port_decoder']).toMatchObject({ rows: [['register', '126 PENDING'], ['now', '   answers']] });
  });

  it('says which register is read or written, and lets the bus through only then', () => {
    const access = { SELECT: 1, REG: 1, READY: 1, D: 13 };
    const read = pinsOf(cell, chip(5, 1, { ...access, RW: 1, 'access.READ1': 1 }));
    const reading = INTERRUPTS.derive(read, null, 'u9');
    expect(reading).toMatchObject({ register: 1, reads: true, writes: false });
    expect(wiresOf(INTERRUPTS, cell, read, reading).value('answer')).toBe(13);
    expect(wiresOf(INTERRUPTS, cell, read, reading).value('written')).toBeNull();
    expect(['reads', 'takes'].map((name) => wiresOf(INTERRUPTS, cell, read, reading).value(name))).toEqual([1, -1]);
    const write = pinsOf(cell, chip(5, 1, { ...access, RW: -1, 'access.WRITE1': 1 }));
    const writing = INTERRUPTS.derive(write, null, 'u9');
    expect(writing).toMatchObject({ register: 1, reads: false, writes: true });
    expect(wiresOf(INTERRUPTS, cell, write, writing).value('written')).toBe(13);
    const quiet = INTERRUPTS.derive(pinsOf(cell, chip(5, 1, { ...access, SELECT: 0, RW: 1 })), null, 'u9');
    expect(quiet).toMatchObject({ register: null, reads: false, writes: false });
  });

  it('keeps the width of every value', () => {
    const widths = (pending: number, enabled: number, second = -1): number[] => {
      const faces = INTERRUPTS.faces(INTERRUPTS.derive(pinsOf(cell, chip(pending, enabled, { SECOND: second })), null, 'u9'));
      return Object.values(faces).flatMap((face) => (face.kind === 'rows' ? face.rows.map(([, value]) => value.length) : []));
    };
    expect(widths(0, 0)).toEqual(widths(511, 511));
    expect(widths(256, 511)).toEqual(widths(0, 0));
    expect(widths(1, 511, 1)).toEqual(widths(0, 0, 1));
    expect(widths(256, 511, 1)).toEqual(widths(0, 0, 1));
  });
});
