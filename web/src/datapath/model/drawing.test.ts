import { describe, expect, it } from 'vitest';
import { BARS, multiplierState, SELECTORS, SHEET, signalOf, WIRES } from './drawing';
import { film } from './film';
import { num, occupied, shown, writer, type Moment } from './moment';

const FILMS = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'interrupt', 'waiting', 'corners', 'late', 'unknown', 'readonly', 'forbidden'] as const;
const everywhere = (check: (moment: Moment, where: string) => void): void => FILMS.forEach((name) => film(name).forEach((moment, i) => check(moment, `${name} ${i}`)));
const used = (moment: Moment): string[] => WIRES.filter((wire) => wire.used(moment)).map((wire) => wire.id);
const holding = (name: (typeof FILMS)[number], stage: number, text: string): Moment => film(name).find((moment) => moment.pipeline.stages[stage]!.text === text)!;

describe('the drawing', () => {
  it('connects exactly one input of every selector, and that input has the value at the output', () => {
    everywhere((moment, where) => {
      for (const selector of SELECTORS) {
        const chosen = selector.inputs.filter((input) => input.chosen(moment));
        expect(chosen, `${where} ${selector.id}`).toHaveLength(1);
        if (selector.used(moment)) {
          expect(num(moment, signalOf(chosen[0]!.signal, moment)), `${where} ${selector.id} ${chosen[0]!.name}`).toBe(num(moment, selector.output));
        }
      }
    });
  });

  it('never leads a value into a selector that is not looking at it', () => {
    everywhere((moment, where) => {
      for (const selector of SELECTORS) {
        for (const input of selector.inputs) {
          const [x, y] = input.at;
          const leads = WIRES.filter((wire) => wire.used(moment) && wire.points.at(-1)![0] === x && wire.points.at(-1)![1] === y);
          if (!input.chosen(moment) && selector.id !== 'pc') {
            expect(leads.map((wire) => wire.id), `${where} ${selector.id} ${input.name}`).toEqual([]);
          }
          leads.forEach((wire) => expect(num(moment, signalOf(wire.signal, moment)), `${where} ${wire.id}`).toBe(num(moment, signalOf(input.signal, moment))));
        }
      }
    });
  });

  it('shows the ways of an addition with a forwarded operand', () => {
    expect(used(holding('arithmetic', 2, 'ADD A, 1'))).toEqual(expect.arrayContaining(['forward-memory1', 'left', 'constant', 'right', 'alu-result', 'result']));
    expect(used(holding('arithmetic', 2, 'ADD A, 1'))).not.toContain('a');
  });

  it('shows load, store, call, return, guess and correction', () => {
    expect(used(holding('memory', 2, 'ST [A], B'))).toEqual(expect.arrayContaining(['alu-address', 'address', 'store']));
    expect(used(holding('memory', 3, 'ST [A], B'))).toEqual(expect.arrayContaining(['memory-address', 'memory-store', 'cache-bus']));
    expect(used(holding('memory', 4, 'LD C, [A]'))).toEqual(expect.arrayContaining(['writeback-loaded', 'write', 'forward-writeback1', 'forward-writeback2']));
    expect(used(holding('calls', 1, 'CALL 30008'))).toEqual(expect.arrayContaining(['guess', 'constant-predictor']));
    expect(used(holding('calls', 3, 'RET'))).toContain('return');
    expect(used(holding('special', 2, 'INT 7'))).toContain('jump');
    expect(used(holding('memory', 4, 'LD E, [X]+'))).toEqual(expect.arrayContaining(['write', 'write-step']));
  });

  it('stays on the sheet and draws every wire straight', () => {
    for (const wire of WIRES) {
      for (const [i, [x, y]] of wire.points.entries()) {
        expect(x >= 0 && x <= SHEET.width && y >= 0 && y <= SHEET.height, wire.id).toBe(true);
        const next = wire.points[i + 1];
        expect(!next || next[0] === x || next[1] === y, wire.id).toBe(true);
      }
    }
    expect(BARS).toHaveLength(4);
  });

  it('shows the multiplier waiting, starting and counting', () => {
    const states = film('waiting').filter((moment) => moment.pipeline.stages[2]!.text === 'MUL A, 6').map(multiplierState);
    expect(states.slice(0, states.indexOf('starts')).every((state) => state === 'waits')).toBe(true);
    expect(states[0]).toBe('waits');
    expect(states.slice(states.indexOf('starts'))).toEqual(['starts', ...states.slice(states.indexOf('starts') + 1).map((_, i) => `${i + 1} of 19`)]);
    expect(multiplierState(film('arithmetic')[4]!)).toBe('rests');
  });

  it('writes the constant of a three-way branch as the two distances it is', () => {
    const branch = holding('corners', 1, film('corners').map((moment) => moment.pipeline.stages[1]!.text).find((text) => text.startsWith('BR3'))!);
    expect(shown(branch, 'core/decode.IMM', writer('decimal'))).toBe('1 | 5');
    expect(shown(holding('arithmetic', 1, 'ADD A, 1'), 'core/decode.IMM', writer('decimal'))).toBe('1');
  });

  it('uses no way for a stage that holds nothing', () => {
    everywhere((moment, where) => {
      const idle = WIRES.filter((wire) => wire.stage > 0 && wire.used(moment) && !occupied(moment, wire.stage)).map((wire) => wire.id);
      expect(idle, where).toEqual([]);
      const resting = SELECTORS.filter((selector) => selector.stage > 0 && selector.used(moment) && !occupied(moment, selector.stage)).map((selector) => selector.id);
      expect(resting, where).toEqual([]);
    });
  });
});
