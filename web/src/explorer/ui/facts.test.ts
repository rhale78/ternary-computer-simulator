import { describe, expect, it } from 'vitest';
import { ALL, DATAPATH, DFF, DFF_9, FULL_ADDER, RIPPLE9, SUM } from '../layout/fixtures';
import { Facts } from './facts';

const facts = new Facts(DATAPATH.name, new Map(ALL.map((c) => [c.name, c])));

describe('facts about parts', () => {
  it('knows the longest chain of gates through a part', () => {
    expect(facts.chain(SUM.name)).toBe(1);
    // Two sums in a row, or a sum, a carry and the gate that joins the carries.
    expect(facts.chain(FULL_ADDER.name)).toBe(3);
    // The carry walks through all nine digits: three gates in the first, two in each of the others.
    expect(facts.chain(RIPPLE9.name)).toBe(3 + 8 * 2);
  });

  it('stops the chain at a register', () => {
    expect(facts.chain(DFF.name)).toBe(0);
    expect(facts.chain(DFF_9.name)).toBe(0);
  });

  it('lists where a part is used, with a way to get there', () => {
    const uses = facts.uses(FULL_ADDER.name);
    expect(uses.total).toBeGreaterThanOrEqual(9);
    const first = uses.places.find((p) => p.cell.name === RIPPLE9.name)!;
    expect(first.count).toBe(9);
    const steps = first.path.split('/');
    let at = DATAPATH;
    for (const step of steps) {
      const instance = at.instances!.find((i) => i.name === step)!;
      at = ALL.find((c) => c.name === instance.cell)!;
    }
    expect(at.name).toBe(FULL_ADDER.name);
  });

  it('counts nothing for the whole machine', () => {
    expect(facts.uses(DATAPATH.name)).toEqual({ total: 0, places: [] });
  });
});
