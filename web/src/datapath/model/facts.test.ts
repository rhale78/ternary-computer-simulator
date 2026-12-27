import { describe, expect, it } from 'vitest';
import { BARS, BLOCKS, SELECTORS, signalOf, WIRES } from './drawing';
import { factsOf, spoken, type Spot } from './facts';
import { film } from './film';
import { num, occupied, STAGE_TITLES, writer, type Moment, type Stage } from './moment';
import { LINES } from './names';

const FILMS = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'interrupt', 'waiting', 'corners', 'late'] as const;
const everywhere = (check: (moment: Moment, where: string, before: Moment | null) => void): void =>
  FILMS.forEach((name) => film(name).forEach((moment, i, all) => check(moment, `${name} ${i}`, all[i - 1] ?? null)));
const write = writer('decimal');
const holding = (name: (typeof FILMS)[number], stage: Stage, text: string): Moment => film(name).find((moment) => moment.pipeline.stages[stage]!.text === text)!;
const card = (moment: Moment, spot: Spot, before: Moment | null = null) => factsOf(spot, { now: moment, before, write, images: [] })!;
const line = (id: string): Spot => ({ kind: 'line', id });
const row = (moment: Moment, spot: Spot, label: string): string | undefined => card(moment, spot).rows!.find((entry) => entry.label === label)?.text;
const cycle = (moment: Moment, id: string): string => row(moment, line(id), 'In this cycle')!;

describe('the card of a line', () => {
  it('has name, path, true value, both ends and a reason, for every line in every recorded cycle', () => {
    // One list instead of an expectation for each of 150,000 statements, which would take ten seconds.
    const wrong = new Set<string>();
    everywhere((moment, where, before) => {
      for (const wire of WIRES) {
        const signal = signalOf(wire.signal, moment);
        const facts = card(moment, line(wire.id), before);
        const check = (holds: boolean, what: string): void => void (holds || wrong.add(`${where} ${wire.id}: ${what}`));
        check(facts.name === LINES[wire.id]!.name, 'name');
        check(facts.own === signal, 'path');
        const value = facts.values![0]!.facts!;
        const number = num(moment, signal);
        check(value.signs === moment.levels[signal], 'levels');
        check(value.signs.length === 1 || value.decimal === (number === null ? null : number.toLocaleString('en-US')), 'number');
        check(Boolean(facts.before) === (before !== null && before.levels[signal] !== moment.levels[signal]), 'value before the step');
        const [from, to, state] = facts.rows!;
        check([from, to, state].map((entry) => entry!.label).join() === 'Comes from,Goes to,In this cycle' && Boolean(from!.text && to!.text), 'ends');
        check((wire.used(moment) ? /^Used: \S.{8,}\.$/ : /^Not used: \S.{8,}\.$/).test(state!.text) && !/undefined|null|\?/.test(state!.text), state!.text);
      }
    });
    expect([...wrong].slice(0, 10)).toEqual([]);
  });

  it('calls a stage empty only when it is', () => {
    everywhere((moment, where) => {
      for (const wire of WIRES) {
        const empty = /(Fetch|Decode|Execute|Memory|Writeback) is empty/.exec(cycle(moment, wire.id))?.[1];
        if (empty) {
          expect(occupied(moment, STAGE_TITLES.indexOf(empty as 'Fetch') as Stage), `${where} ${wire.id}`).toBe(false);
        }
      }
    });
  });

  it('says why in an addition with a forwarded operand', () => {
    const add = holding('arithmetic', 2, 'ADD A, 1');
    expect(cycle(add, 'constant')).toBe('Used: it is the second input for ADD A, 1.');
    expect(cycle(add, 'forward-memory1')).toBe('Used: the instruction in Memory, ADD A, B, has the newest value of A.');
    expect(cycle(add, 'a')).toBe('Not used: a newer value of A comes from Memory.');
    expect(cycle(add, 'second')).toBe('Not used: the second input is the constant.');
    expect(cycle(add, 'left-address')).toBe('Not used: ADD A, 1 does not go to memory.');
    expect(cycle(add, 'right-multiplier')).toBe('Not used: ADD A, 1 needs no multiplier.');
    expect(cycle(add, 'constant-branch')).toBe('Not used: ADD A, 1 is no jump.');
    expect(cycle(add, 'jump')).toBe('Not used: Execute does not change the way of the PC.');
  });

  it('says why on the way of a load', () => {
    const wanted = holding('memory', 3, 'LD C, [A]');
    expect(cycle(wanted, 'memory-address')).toBe('Used: LD C, [A] reads there.');
    expect(cycle(wanted, 'memory-store')).toBe('Not used: LD C, [A] reads, so there is nothing to store.');
    const arrived = holding('memory', 4, 'LD C, [A]');
    expect(cycle(arrived, 'writeback-loaded')).toBe('Used: LD C, [A] puts it into a register.');
    expect(cycle(arrived, 'writeback-result')).toBe('Not used: the loaded value counts instead.');
    expect(cycle(arrived, 'write')).toBe('Used: C takes it at the next clock edge.');
  });

  it('names what a level of a control line orders, and lists the lines that leave the decoder', () => {
    const add = holding('arithmetic', 1, 'ADD A, 1');
    expect(card(add, line('length')).order).toMatch(/trytes? long/);
    expect(card(add, line('control-bar')).order).toBe('ALU_OP: add');
    expect(row(add, line('control-bar'), 'Lines set')).toContain('WRITES_RD');
  });
});

describe('the cards of parts', () => {
  it('shows for every selector what it lets through', () => {
    everywhere((moment, where) => {
      for (const selector of SELECTORS) {
        const facts = card(moment, { kind: 'selector', id: selector.id });
        expect(facts.own, where).toBe(selector.output);
        expect(facts.values![0]!.facts!.signs).toBe(moment.levels[selector.output]);
        const chosen = facts.rows!.filter((entry) => entry.text.endsWith('← let through'));
        expect(chosen.map((entry) => entry.label), `${where} ${selector.id}`).toEqual([selector.inputs.find((input) => input.chosen(moment))!.name]);
        expect(facts.rows!.at(-1)!.text).toMatch(selector.used(moment) ? /^Used/ : /^Not used/);
      }
    });
    const add = holding('arithmetic', 2, 'ADD A, 1');
    expect(card(add, { kind: 'selector', id: 'operandB' }).order).toBe('OPERAND_B 0: the constant in the instruction');
  });

  it('shows contents, ends and work of every register bar and block', () => {
    everywhere((moment, where, before) => {
      const spots: Spot[] = [...BARS.map((bar): Spot => ({ kind: 'bar', id: bar.part })), ...BLOCKS.map((block): Spot => ({ kind: 'block', id: block.id }))];
      for (const spot of spots) {
        const facts = card(moment, spot, before);
        expect(facts.name && facts.own && facts.about, `${where} ${spot.id}`).toBeTruthy();
        expect(facts.rows!.map((entry) => entry.label), `${where} ${spot.id}`).toEqual(expect.arrayContaining(['Comes from', 'Goes to', 'In this cycle']));
        facts.rows!.forEach((entry) => expect(entry.text, `${where} ${spot.id} ${entry.label}`).not.toMatch(/undefined|null|^$/));
      }
    });
  });

  it('shows a control line of a stage with what its level orders', () => {
    const load = holding('memory', 3, 'LD C, [A]');
    const facts = card(load, { kind: 'control', id: '3:ACCESS' });
    expect(facts).toMatchObject({ own: 'core/executeMemory.ACCESS', order: 'ACCESS +: read' });
    expect(facts.values![0]!.facts!.note).toBe('+5 V');
    expect(factsOf({ kind: 'control', id: '3:NONSENSE' }, { now: load, before: null, write, images: [] })).toBeNull();
  });
});

describe('what a screen reader hears', () => {
  it('is the content of the card as sentences', () => {
    const [first, add] = film('arithmetic').slice(-14).filter((_, i, all) => all[i + 1]?.pipeline.stages[2]!.text === 'ADD A, 1' || all[i]!.pipeline.stages[2]!.text === 'ADD A, 1');
    const text = spoken(card(add!, line('constant'), first!));
    const old = write(num(first!, 'core/decodeExecute.IMM'));
    expect(old).not.toBe('1');
    expect(text).toBe(`constant. Value 1, before the step ${old}. The constant of the instruction. Comes from the register between Decode and Execute. Goes to the selector of the second input. Used: it is the second input for ADD A, 1.`);
  });

  it('says the instruction on a wire instead of a number of 13 digits', () => {
    const text = spoken(card(holding('arithmetic', 1, 'ADD A, 1'), line('to-decoder')));
    expect(text).toMatch(/^instruction\. ADD A, 1\./);
    expect(text).not.toMatch(/\d,\d{3},\d{3},/);
  });

  it('does not explain a name with the same words', () => {
    const add = holding('arithmetic', 2, 'ADD A, 1');
    for (const wire of WIRES) {
      const { name, about } = card(add, line(wire.id));
      expect((about ?? '').toLowerCase().replace(/^the |\.$/g, ''), wire.id).not.toBe(name.toLowerCase());
    }
  });

  it('says a level, and that nobody drives a wire', () => {
    const load = holding('memory', 3, 'LD C, [A]');
    expect(spoken(card(load, { kind: 'control', id: '3:ACCESS' }))).toContain('Level plus.');
    const levels = { ...load.levels, 'core/fetch.PC': '~'.repeat(18) };
    expect(spoken(card({ ...load, levels }, line('pc-bar')))).toContain('floating: nobody drives it');
  });
});
