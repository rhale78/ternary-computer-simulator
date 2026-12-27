import { describe, expect, it } from 'vitest';
import { film } from '../../datapath/model/film';
import { coloursFor } from './colours';
import { followInstructions, withPresent } from './pipeline';

const FILMS = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'interrupt'] as const;

describe('the colours of instructions', () => {
  it('differ between all instructions that are in the pipeline together, whatever ran before', () => {
    // The films all start at the same address but have instructions of different lengths, so that old colours get in the way.
    for (const name of [...FILMS, ...[...FILMS].reverse()]) {
      film(name).forEach((moment, i) => {
        const { history } = withPresent({ live: true, cacheUses: [], ...moment.pipeline }, moment.cycle);
        const colours = coloursFor(followInstructions(history), history.at(-1)!.slots);
        const here = [...new Set(history.at(-1)!.slots.filter((address) => address !== null))];
        expect(new Set(here.map((address) => colours.get(address))).size, `${name} ${i}`).toBe(here.length);
      });
    }
  });

  it('stay while an instruction goes through the stages', () => {
    let last: { addresses: (number | null)[]; painted: Map<number, number> } | null = null;
    for (const moment of film('memory')) {
      const { history } = withPresent({ live: true, cacheUses: [], ...moment.pipeline }, moment.cycle);
      const slots = history.at(-1)!.slots;
      const colours = coloursFor(followInstructions(history), slots);
      for (const address of slots) {
        if (address !== null && last?.addresses.includes(address)) {
          expect(colours.get(address), String(address)).toBe(last.painted.get(address));
        }
      }
      last = { addresses: slots, painted: new Map(colours) };
    }
  });
});
