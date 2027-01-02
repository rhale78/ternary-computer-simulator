import { describe, expect, it } from 'vitest';
import type { DevicesBlock } from '../../net/protocol';
import { DISK, INPUT, SYSTEM, type PortFacts } from './ports';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';
import type { Diagram, Face } from './types';

const CHIPS: [Diagram<PortFacts>, [select: string, base: number][]][] = [
  [DISK, [['SELECT', 54]]],
  [INPUT, [['SEL_KEYBOARD', 27], ['SEL_MOUSE', 36]]],
  [SYSTEM, [['SEL_SOUND', 81], ['SEL_SYSTEM', 99]]],
];

/** Labels of the marked rows of all register blocks. */
const marked = (faces: Record<string, Face>): string[] =>
  Object.entries(faces).flatMap(([name, face]) => (/registers$/.test(name) && face.kind === 'rows' && face.mark !== undefined && face.mark >= 0 ? [face.rows[face.mark]![0]] : []));

describe.each(CHIPS.map(([diagram, selects]) => [diagram.cell, diagram, selects] as const))('the ports of %s', (name, diagram, selects) => {
  const cell = PARTS[name]!;
  const next = dice(3);

  it('chooses the register, drives the bus and takes a word exactly when the chip does', () => {
    for (const chosen of [null, ...selects]) {
      for (let reg = -4; reg <= 4; reg++) {
        for (const rw of [-1, 0, 1]) {
          for (const ready of [-1, 0, 1]) {
            // The function of PortBehavior: D is driven while the chip is read; the answer comes with READY.
            const answer = next(-193710244, 193710244);
            const drives = chosen !== null && rw > 0;
            const levels: Levels = { REG: reg, RW: rw, READY: ready, D: drives ? (ready > 0 ? answer : 0) : answer };
            for (const [select] of selects) {
              levels[select] = select === chosen?.[0] ? 1 : -1;
            }
            const pins = pinsOf(cell, levels);
            const facts = diagram.derive(pins, DEVICES, 'u12');
            const wires = wiresOf(diagram, cell, pins, facts);
            expect(facts.port).toBe(chosen === null ? null : chosen[1] + reg);
            expect(facts.reads).toBe(drives);
            expect(facts.answers).toBe(drives && ready > 0);
            expect(facts.writes).toBe(chosen !== null && rw < 0 && ready > 0);
            expect(wires.on('reads')).toBe(drives);
            expect(wires.on('takes')).toBe(facts.writes);
            expect(wires.value('answer')).toBe(drives ? levels['D'] : null);
            expect(wires.value('written')).toBe(facts.writes ? answer : null);
            const rows = marked(diagram.faces(facts));
            expect(rows.length).toBeLessThanOrEqual(1);
            rows.forEach((row) => expect(row).toMatch(new RegExp(`^${facts.port} `)));
          }
        }
      }
    }
  });

  it('shows nothing but question marks before the registers are known', () => {
    const facts = diagram.derive(pinsOf(cell, {}), null, 'u12');
    expect(JSON.stringify(diagram.faces(facts))).not.toMatch(/undefined|NaN/);
  });
});

const quiet: Levels = { REG: 0, RW: 0, READY: 0, D: 0 };
const facesWith = <F>(diagram: Diagram<F>, levels: Levels, change: (devices: DevicesBlock) => void): { faces: Record<string, Face>; wires: ReturnType<typeof wiresOf> } => {
  const devices = structuredClone(DEVICES);
  change(devices);
  const pins = pinsOf(PARTS[diagram.cell]!, { ...quiet, ...levels });
  const facts = diagram.derive(pins, devices, 'u12');
  return { faces: diagram.faces(facts), wires: wiresOf(diagram, PARTS[diagram.cell]!, pins, facts) };
};
const text = (face: Face | undefined): string => (face?.kind === 'rows' ? face.rows.map((row) => row.join(' ')).join('\n') : '');

describe('the chips with registers', () => {
  it('counts the trytes of a disk transfer down and says who has the bus', () => {
    const at = (trytesLeft: number, bus: Levels = {}) =>
      facesWith(DISK, { SELECT: -1, IRQ: -1, DROP: -1, ACTIVE: 1, HOLD_IN: -1, HOLD_OUT: -1, HLDA_IN: -1, HLDA_OUT: -1, LENT: -1, ...bus }, (d) =>
        Object.assign(d.disk, { status: 1, command: 1, count: 2, sector: 41, address: 1729, trytesLeft }),
      );
    // The bar is the sector that is moving, because the chip does not remember how many there were.
    expect(at(1458).faces['transfer_counter']).toMatchObject({ share: 0 });
    expect(at(1458 - 243).faces['transfer_counter']).toMatchObject({ share: 1 / 3 });
    expect(text(at(1215).faces['transfer_counter'])).toMatch(/reads the disk[\s\S]*1,215[\s\S]*2/);
    expect(at(1215).wires.on('from_disk')).toBe(true);
    expect(at(1215).wires.on('to_disk')).toBe(false);
    const bus = (levels: Levels): string => text(at(1215, levels).faces['bus_master']);
    expect(bus({})).toMatch(/waits its turn/);
    expect(bus({ HOLD_OUT: 1 })).toMatch(/asks for the bus/);
    expect(bus({ HOLD_OUT: 1, HLDA_IN: 1, LENT: 1 })).toMatch(/has the bus/);
    // The debug connector stands in front of it in the chain: the answer goes past.
    expect(bus({ HOLD_IN: 1, HOLD_OUT: 1, HLDA_IN: 1, HLDA_OUT: 1, LENT: 1 })).toMatch(/lets others go first/);
    expect(bus({ HOLD_OUT: 1, HLDA_IN: 1, LENT: 1, HALTED: 1 })).toMatch(/has the bus.*sleeps/s);
    // A copy on the disk goes past the main memory and past the bus.
    const copy = facesWith(DISK, { SELECT: -1, ACTIVE: 1, LENT: -1 }, (d) => Object.assign(d.disk, { status: 1, command: 3, count: 2, trytesLeft: 1215 }));
    expect(text(copy.faces['transfer_counter'])).toMatch(/copies on the disk/);
    expect(text(copy.faces['bus_master'])).toMatch(/does not need the bus/);
    expect([copy.wires.on('from_disk'), copy.wires.on('to_disk')]).toEqual([false, false]);
    const idle = facesWith(DISK, { SELECT: -1 }, (d) => Object.assign(d.disk, { status: 0, command: 1, count: 0, trytesLeft: 0 }));
    expect(idle.wires.on('from_disk')).toBe(false);
    expect(idle.faces['transfer_counter']).toMatchObject({ share: 0 });
    expect(text(idle.faces['bus_master'])).toMatch(/rests/);
  });

  it('spells the event that waits in the keyboard queue', () => {
    // Character in the low tryte; key code + 243 shift + 729 ctrl + 2187 alt + 6561 released in the high one.
    const { faces } = facesWith(INPUT, { SEL_KEYBOARD: -1, SEL_MOUSE: -1 }, (d) => Object.assign(d.keyboard, { waiting: 2, next: 65 + 19683 * (65 + 243), modifiers: 1 }));
    expect(text(faces['next_event'])).toMatch(/character\s+A[\s\S]*key\s+65[\s\S]*with\s+shift[\s\S]*pressed/);
  });

  it('names what a read changes, in the cycle in which it does', () => {
    const read = (select: string, reg: number, ready: number) => {
      const face = facesWith(INPUT, { SEL_KEYBOARD: -1, SEL_MOUSE: -1, [select]: 1, REG: reg, RW: 1, READY: ready }, () => undefined).faces['read_clears']!;
      return face.kind === 'rows' && face.mark !== undefined ? face.rows[face.mark]?.[0] : undefined;
    };
    expect(read('SEL_KEYBOARD', 0, 1)).toBe('27 data');
    expect(read('SEL_KEYBOARD', 0, 0)).toBeUndefined();
    expect(read('SEL_KEYBOARD', 1, 1)).toBeUndefined();
    expect(read('SEL_MOUSE', 3, 1)).toBe('39 wheel');
    expect(read('SEL_MOUSE', 4, 1)).toBe('40 events');
  });

  it('closes the switch of the last block for DROP as well as for the interrupt', () => {
    const closed = (diagram: Diagram<PortFacts>, irq: number, flush: number) => {
      const face = facesWith(diagram, { SELECT: -1, IRQ: irq, DROP: flush }, () => undefined).faces['finish'];
      return face?.kind === 'driver' && face.on;
    };
    expect([closed(DISK, -1, -1), closed(DISK, 1, -1), closed(DISK, -1, 1)]).toEqual([false, true, true]);
  });
});
