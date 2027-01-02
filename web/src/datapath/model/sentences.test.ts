import { describe, expect, it } from 'vitest';
import { film } from './film';
import { fateOf } from './flow';
import { num, occupied, on, textIn, writer, type Moment, type Stage } from './moment';
import { controlText, hazardText, sentence } from './sentences';

const write = writer('decimal');
const say = (moment: Moment, stage: Stage): string => sentence(moment, stage, write);
/** What was said about an instruction in one stage, cycle by cycle. */
const about = (frames: Moment[], text: string, stage: Stage): string[] => frames.filter((moment) => textIn(moment, stage) === text).map((moment) => say(moment, stage));

describe('sentences', () => {
  it('follow an ADD with a constant', () => {
    const frames = film('arithmetic');
    const [fetched] = frames.filter((moment) => textIn(moment, 0) === 'ADD A, 1');
    expect(say(fetched!, 0)).toMatch(/^Fetch reads 3 trytes at 30,\d+; the instruction cache has them\. This instruction is 2 trytes long, so the next address is 30,\d+ \+ 2 = 30,\d+\.$/);
    expect(about(frames, 'ADD A, 1', 1)).toEqual(['Decode opens register A; the constant is 1.']);
    expect(about(frames, 'ADD A, 1', 2)).toEqual(['Execute: 1,003 + 1 = 1,004. A comes straight from the Memory stage.']);
    expect(about(frames, 'ADD A, 1', 3)).toEqual(['No access needed; 1,004 passes through.']);
    expect(about(frames, 'ADD A, 1', 4)).toEqual(['A becomes 1,004. The instruction is finished.']);
  });

  it('name both forwarding stages', () => {
    expect(about(film('arithmetic'), 'ADD A, B', 2)).toEqual(['Execute: 1,000 + 3 = 1,003. A comes straight from the Writeback stage. B comes straight from the Memory stage.']);
  });

  it('say who keeps the bus while another chip has it, and that the rest goes on', () => {
    const lent = film('lent').filter((moment) => on(moment, 'bus.LENT'));
    expect(lent.length).toBeGreaterThan(20);
    // The instructions after the order are in the cache or not, but what is on its way goes on.
    expect(lent.some((moment) => occupied(moment, 2))).toBe(true);
    const waits = lent.filter((moment) => on(moment, 'core/memory.WAITS'));
    expect(waits.length).toBeGreaterThan(0);
    for (const moment of waits) {
      expect(say(moment, 3)).toMatch(/Another chip has the bus, so this and everything behind it waits\.$/);
    }
    const fetches = lent.filter((moment) => on(moment, 'core/fetch.READ') && !on(moment, 'core/fetch.READY') && !on(moment, 'core/fetch/unwanted.Y'));
    for (const moment of fetches) {
      expect(say(moment, 0)).toMatch(/Another chip has the bus, and they have to wait for it/);
    }
  });

  it('agree with the server about every bubble', () => {
    for (const name of ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped'] as const) {
      for (const moment of film(name)) {
        for (const stage of [1, 2, 3, 4] as const) {
          expect(occupied(moment, stage)).toBe(moment.pipeline.stages[stage]!.valid);
        }
      }
    }
  });

  const ALL = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'lent', 'interrupt', 'waiting', 'corners', 'late', 'unknown', 'readonly', 'forbidden'] as const;
  const number = (text: string): number => Number(text.replaceAll(',', ''));

  it('come true in the next cycle', () => {
    for (const name of ALL) {
      const frames = film(name);
      frames.slice(0, -1).forEach((moment, i) => {
        const next = frames[i + 1]!;
        for (const [, register, value] of say(moment, 4).matchAll(/\b([A-EXY]|SP|FP) becomes (-?[\d,]+)/g)) {
          expect(num(next, `core/registers/${register!.toLowerCase()}.Q` as Parameters<typeof num>[1]), `${name} ${i}: ${say(moment, 4)}`).toBe(number(value!));
        }
        const [, address] = /the next address is .* = (-?[\d,]+)\./.exec(say(moment, 0)) ?? [];
        if (address) {
          expect(num(next, 'core/fetch.PC'), `${name} ${i}`).toBe(number(address));
        }
        expect(say(moment, 1).startsWith('An interrupt takes the place'), `${name} ${i}: ${say(moment, 1)}`).toBe(fateOf(moment, 1) === 'replaced');
      });
    }
  });

  it('tell what happens when the page guard refuses an access', () => {
    const unknown = film('unknown');
    const refused = unknown.find((moment) => on(moment, 'core/guard.REFUSED'))!;
    expect(textIn(refused, 3)).toBe('LD C, [A]');
    expect(say(refused, 3)).toBe('The page guard refuses address 62,000: it does not know this page. The access never reaches the bus, and this instruction ends here with a trap.');
    expect(fateOf(refused, 3)).toBe('trapped');
    // The instruction behind it has done nothing wrong.
    expect(textIn(refused, 2)).toBe('ADD B, 1');
    expect(say(refused, 2)).toMatch(/^The access in Memory was refused: trap -4, with its handler at 45,8\d\d\. This instruction is thrown away\.$/);
    expect(fateOf(refused, 2)).toBe('dropped');
    const readonly = film('readonly').find((moment) => on(moment, 'core/guard.REFUSED'))!;
    expect(textIn(readonly, 3)).toBe('ST [A], B');
    expect(say(readonly, 3)).toBe('The page guard refuses address 60,000: this page is only for reading. The access never reaches the bus, and this instruction ends here with a trap.');
    expect(say(readonly, 2)).toContain('trap -5');
  });

  it('do not call a forbidden instruction unknown', () => {
    const [said] = about(film('forbidden'), 'HLT', 2);
    expect(said).toMatch(/^An ordinary program must not do this: trap -3, with its handler at 45,\d+\.$/);
  });

  it('do not claim that a multiplication runs before it has begun', () => {
    const [first, ...others] = about(film('waiting'), 'MUL A, 6', 2);
    expect(first).toBe('Will multiply 7 × 6 as soon as Memory is done.');
    expect(others.some((text) => text.startsWith('Starts to multiply 7 × 6, one trit per cycle.'))).toBe(true);
  });

  it('say what a tryte store, a three-way branch, a carry and a special register really hold', () => {
    const frames = film('corners');
    expect(about(frames, 'STT [X], D', 2)[0]).toContain('The value to store is -3,833, the low tryte of 1,000,000.');
    expect(about(frames, 'STT [X], D', 3)[0]).toContain('Writes -3,833 to the tryte at 60,901.');
    expect(about(frames, 'LD X, [X]+', 4).at(-1)).toMatch(/^X becomes -?[\d,]+\. The stepped address 60,903 is dropped, because the loaded value goes into the same register\./);
    const branch = frames.find((moment) => textIn(moment, 1).startsWith('BR3'))!;
    expect(say(branch, 1)).toBe('Decode opens no register; the two distances are 1 and 5.');
    expect(about(frames, 'ADC A, 4', 2)[0]).toMatch(/^Execute: -5 \+ 4 \+ carry (-1|0|1) = -[012]\./);
    expect(about(frames, 'MFS B, CFG', 2)[0]).toContain('Reads 121 from the special register CFG.');
    expect(about(frames, 'MTS CFG, B', 2)[0]).toContain('121 goes into the special register CFG. What was fetched behind it is thrown away and fetched again under the new settings.');
  });

  it('give the true reason when an instruction is thrown away', () => {
    const lost = (name: (typeof ALL)[number], cause: string): string => say(film(name).find((moment) => textIn(moment, 2) === cause && fateOf(moment, 1) === 'dropped')!, 1);
    expect(lost('corners', 'MTS CFG, B')).toBe('New settings come into force. This instruction is thrown away and fetched again under them.');
    expect(lost('special', 'INT 7')).toBe('A trap comes first. This instruction is thrown away, and fetched again if the program comes back to it.');
    expect(lost('interrupt', 'interrupt')).toBe(lost('special', 'INT 7'));
    expect(lost('calls', 'HLT')).toBe('HLT puts the processor to sleep first. This instruction is thrown away and fetched again later.');
    expect(lost('calls', 'RET')).toBe('This instruction was fetched before it was known where the program goes on. It is thrown away.');
    expect(lost('corners', 'BR3 30016, 30020')).toBe('This instruction was fetched on a path the program does not take. It is thrown away.');
  });

  it('explain why Fetch stands still while one instruction is shown alone', () => {
    const [held, next] = film('held');
    expect(textIn(held!, 2)).toBe('MOV SP, 61000');
    expect(occupied(next!, 1)).toBe(true);
    expect(say(held!, 0)).toBe('Fetch reads nothing yet: the processor is held, so that MOV SP, 61000 can be seen alone. The next step lets go, and Fetch then still reads in this cycle.');
  });

  it('keep the two control blocks true', () => {
    for (const name of ALL) {
      film(name).forEach((moment, i) => {
        const where = `${name} ${i}: ${controlText(moment)}, ${hazardText(moment)}`;
        expect(hazardText(moment) === 'Decode has to wait', where).toBe(occupied(moment, 1) && on(moment, 'core/hazards.STALL') && fateOf(moment, 1) === 'stays');
        if (/\bD wait|F and D wait/.test(controlText(moment))) {
          expect(fateOf(moment, 1), where).toBe('stays');
        }
        if (controlText(moment) === 'all stages go on') {
          expect([1, 2, 3, 4].map((stage) => fateOf(moment, stage as Stage)).filter((fate) => fate === 'stays' || fate === 'dropped' || fate === 'replaced'), where).toEqual([]);
          expect(on(moment, 'core/fetch.PREDICT'), where).toBe(false);
        }
        if (/passes/.test(hazardText(moment))) {
          expect(on(moment, 'core/execute.LIVE'), where).toBe(true);
        }
      });
    }
  });

  it('count trytes in plain numbers, whatever notation the values have', () => {
    expect(sentence(film('held')[1]!, 0, writer('trits'))).toContain('This instruction is 1 tryte long');
  });

  it('write trits with a minus as wide as the plus', () => {
    expect(writer('trits')(-1, 3)).toBe('00−');
    expect(writer('decimal')(-1000)).toBe('-1,000');
  });
});
