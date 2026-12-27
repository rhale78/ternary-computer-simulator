import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { EMPTY, JOINT, type Circuit } from './circuit';
import { addPart, connect, moveParts, movePiece, paste, copyParts, removeItems, turnParts } from './edit';
import { Netlist } from './nets';

/** A repeatable source of chance. */
const chance = (seed: number) => (): number => {
  seed = (seed * 1103515245 + 12345) & 0x7fffffff;
  return seed / 0x7fffffff;
};

/** Which pins are connected, written down so that two circuits can be compared. */
function connections(circuit: Circuit): string[] {
  return new Netlist(circuit, library).nets
    .map((net) => net.pins.filter(({ end }) => end.pin !== 'J').map(({ end }) => `${end.part}.${end.pin}`).sort())
    .filter((pins) => pins.length > 1)
    .map((pins) => pins.join(' '))
    .sort();
}

describe('any sequence of edits', () => {
  it.each(Array.from({ length: 40 }, (_, i) => i + 1))('keeps the drawing sound and the connections, seed %i', (seed) => {
    const random = chance(seed);
    const pick = <T>(items: readonly T[]): T => items[Math.floor(random() * items.length)]!;
    const types = ['switch', 'number', 'SUM', 'CONS', 'MUX3', 'DFFERZ', 'lamp', 'decimal', 'TBUF', 'clock'];
    let circuit = EMPTY;
    for (let i = 0; i < 9; i++) {
      circuit = addPart(circuit, library, { type: pick(types), x: 140 * (i % 3), y: 140 * Math.floor(i / 3) });
    }
    for (let step = 0; step < 45; step++) {
      const real = circuit.parts.filter((part) => part.type !== JOINT);
      const before = connections(circuit);
      const what = random();
      const steps = (): number => 10 * Math.round((random() - 0.5) * 30);
      if (what < 0.4) {
        const pins = real.flatMap((part) => library.shape(part).pins.map((pin) => ({ part: part.id, pin: pin.name })));
        const [a, b] = [pick(pins), pick(pins)];
        const wire = random() < 0.3 && circuit.wires.length > 0 ? pick(circuit.wires) : null;
        const corners: [number, number][] = random() < 0.3 ? [[steps() + 200, steps() + 200]] : [];
        const to = wire ? ({ kind: 'wire', wire: wire.id, x: wire.points[0]!, y: wire.points[1]! } as const) : ({ kind: 'pin', end: b } as const);
        const goal = wire ? wire.from : b;
        circuit = connect(circuit, library, { kind: 'pin', end: a }, to, corners);
        const nets = new Netlist(circuit, library);
        if (circuit.parts.some((part) => part.id === goal.part)) {
          expect(nets.at(a)).toBe(nets.at(goal));
        }
      } else if (what < 0.6) {
        circuit = moveParts(circuit, library, new Set([pick(real).id, pick(real).id]), steps(), steps());
        expect(connections(circuit)).toEqual(before);
      } else if (what < 0.7) {
        circuit = turnParts(circuit, library, new Set([pick(real).id]), random() < 0.5 ? 'turn' : 'mirror');
        expect(connections(circuit)).toEqual(before);
      } else if (what < 0.85 && circuit.wires.length > 0) {
        const wire = pick(circuit.wires);
        circuit = movePiece(circuit, library, wire.id, Math.floor(random() * (wire.points.length / 2 - 1)), steps());
        expect(connections(circuit)).toEqual(before);
      } else if (what < 0.92) {
        const piece = copyParts(circuit, library, new Set([pick(real).id, pick(real).id]));
        circuit = paste(circuit, library, piece, 30, 30).circuit;
      } else if (circuit.wires.length > 0) {
        circuit = removeItems(circuit, library, new Set(real.length > 6 ? [pick(real).id] : []), new Set([pick(circuit.wires).id]));
      }
      expect(complaints(circuit, library), `seed ${seed} step ${step}`).toEqual([]);
    }
  });
});

describe('a large circuit', () => {
  // Before the search had a good guess of what lies ahead, turning this took 48 seconds. The limits leave room for a busy computer.
  it('of 200 parts can still be moved and turned at once', { timeout: 60_000 }, () => {
    let circuit = EMPTY;
    for (let i = 0; i < 200; i++) {
      circuit = addPart(circuit, library, { type: i < 10 ? 'switch' : i % 7 === 0 ? 'CONS' : 'SUM', x: 160 * (i % 20), y: 120 * Math.floor(i / 20) });
    }
    const ids = circuit.parts.map((part) => part.id);
    for (let i = 10; i < 200; i++) {
      for (const [back, pin] of [[1, 'A'], [9, 'B']] as const) {
        circuit = connect(circuit, library, { kind: 'pin', end: { part: ids[i - back]!, pin: 'Y' } }, { kind: 'pin', end: { part: ids[i]!, pin } });
      }
    }
    expect(complaints(circuit, library)).toEqual([]);
    const time = (act: () => Circuit): number => {
      const begun = performance.now();
      const next = act();
      const spent = performance.now() - begun;
      expect(complaints(next, library)).toEqual([]);
      expect(connections(next)).toEqual(connections(circuit));
      return spent;
    };
    expect(time(() => moveParts(circuit, library, new Set(ids.slice(100, 110)), 30, 20))).toBeLessThan(1500);
    expect(time(() => turnParts(circuit, library, new Set(ids), 'turn'))).toBeLessThan(15_000);
  });
});
