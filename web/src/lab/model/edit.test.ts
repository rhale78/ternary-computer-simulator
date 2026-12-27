import { describe, expect, it } from 'vitest';
import { library } from '../fixtures';
import { complaints } from '../fixtures/sound';
import { EMPTY, JOINT, partOf, type Circuit, type End } from './circuit';
import { addPart, connect, copyParts, joinTouching, moveParts, paste, removeItems, setWidth, turnParts } from './edit';
import { pinPoint } from './geometry';
import { Netlist } from './nets';

/** Two switches left, a gate and two lamps right. */
function scene(): { circuit: Circuit; a: number; b: number; sum: number; s: number; t: number } {
  let circuit: Circuit = EMPTY;
  const put = (type: string, x: number, y: number): number => {
    circuit = addPart(circuit, library, { type, x, y });
    return circuit.parts.at(-1)!.id;
  };
  const a = put('switch', 0, 0);
  const b = put('switch', 0, 100);
  const sum = put('SUM', 200, 40);
  const s = put('lamp', 400, 0);
  const t = put('lamp', 400, 100);
  return { circuit, a, b, sum, s, t };
}

const pin = (part: number, name: string): { kind: 'pin'; end: End } => ({ kind: 'pin', end: { part, pin: name } });
const joined = (circuit: Circuit, a: End, b: End): boolean => {
  const nets = new Netlist(circuit, library);
  return nets.at(a) === nets.at(b);
};
const joints = (circuit: Circuit): number => circuit.parts.filter((part) => part.type === JOINT).length;

describe('placing', () => {
  it('names inputs A, B and outputs X, Y', () => {
    const { circuit, a, b, s, t } = scene();
    expect([a, b, s, t].map((id) => partOf(circuit, id)!.name)).toEqual(['A', 'B', 'X', 'Y']);
  });

  it('connects pins that lie on each other', () => {
    let { circuit } = scene();
    circuit = addPart(circuit, library, { type: 'STI', x: 80, y: 0 });
    const sti = circuit.parts.at(-1)!.id;
    expect(joined(circuit, { part: 1, pin: 'Y' }, { part: sti, pin: 'A' })).toBe(true);
    circuit = moveParts(circuit, library, new Set([sti]), 0, 60);
    expect(complaints(circuit, library)).toEqual([]);
    expect(joined(circuit, { part: 1, pin: 'Y' }, { part: sti, pin: 'A' })).toBe(true);
  });
});

describe('a pin that comes to lie on a wire', () => {
  it('is connected to it, as it looks', () => {
    let { circuit, a, s } = scene();
    // The wire turns upwards at x = 300 and passes the pin of the new lamp there.
    circuit = connect(circuit, library, pin(a, 'Y'), pin(s, 'A'), [[300, 20], [300, -100]]);
    circuit = addPart(circuit, library, { type: 'lamp', x: 300, y: -80 });
    const lamp = circuit.parts.filter((part) => part.type === 'lamp').at(-1)!.id;
    expect(complaints(circuit, library)).toEqual([]);
    expect(joined(circuit, { part: a, pin: 'Y' }, { part: lamp, pin: 'A' })).toBe(true);
    expect(joined(circuit, { part: a, pin: 'Y' }, { part: s, pin: 'A' })).toBe(true);
  });

  it('joins only the wire it touches when it is moved there', () => {
    let { circuit, a, b, s, t } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(s, 'A'));
    circuit = moveParts(circuit, library, new Set([t]), -100, -30);
    expect(joined(circuit, { part: a, pin: 'Y' }, { part: t, pin: 'A' })).toBe(false);
    const above = moveParts(circuit, library, new Set([b]), 160, -10);
    expect(joined(joinTouching(above, library, new Set([b])), { part: a, pin: 'Y' }, { part: b, pin: 'Y' })).toBe(false);
  });
});

describe('wiring', () => {
  it('leads a wire from pin to pin around parts', () => {
    let { circuit, a, s } = scene();
    circuit = addPart(circuit, library, { type: 'MUX3', x: 140, y: -20 });
    circuit = connect(circuit, library, pin(a, 'Y'), pin(s, 'A'));
    expect(complaints(circuit, library)).toEqual([]);
    const box = circuit.parts.at(-1)!;
    const p = circuit.wires[0]!.points;
    for (let i = 2; i < p.length; i += 2) {
      const inX = Math.max(p[i]!, p[i - 2]!) > box.x && Math.min(p[i]!, p[i - 2]!) < box.x + 60;
      const inY = Math.max(p[i + 1]!, p[i - 1]!) > box.y && Math.min(p[i + 1]!, p[i - 1]!) < box.y + 80;
      expect(inX && inY).toBe(false);
    }
  });

  it('makes a joint where a second wire leaves the first', () => {
    let { circuit, sum, s, t } = scene();
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(s, 'A'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(t, 'A'));
    expect(complaints(circuit, library)).toEqual([]);
    expect(joints(circuit)).toBe(1);
    expect(circuit.wires).toHaveLength(3);
  });

  it('branches off a wire exactly where the user began', () => {
    let { circuit, a, s, t } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(s, 'A'));
    const wire = circuit.wires[0]!;
    circuit = connect(circuit, library, { kind: 'wire', wire: wire.id, x: 300, y: 20 }, pin(t, 'A'));
    expect(complaints(circuit, library)).toEqual([]);
    const joint = circuit.parts.find((part) => part.type === JOINT)!;
    expect([joint.x, joint.y]).toEqual([300, 20]);
    expect(joined(circuit, { part: a, pin: 'Y' }, { part: t, pin: 'A' })).toBe(true);
  });

  it('does not connect what is connected', () => {
    let { circuit, a, sum } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'A'));
    expect(connect(circuit, library, pin(sum, 'A'), pin(a, 'Y'))).toBe(circuit);
  });

  it('keeps wires of different nets off each other', () => {
    let { circuit, a, b, sum } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'B'));
    circuit = connect(circuit, library, pin(b, 'Y'), pin(sum, 'A'));
    expect(complaints(circuit, library)).toEqual([]);
    const pieces = circuit.wires.map((wire) => {
      const cells = new Set<string>();
      for (let i = 2; i < wire.points.length; i += 2) {
        const [x1, y1, x2, y2] = wire.points.slice(i - 2, i + 2) as [number, number, number, number];
        const steps = (Math.abs(x2 - x1) + Math.abs(y2 - y1)) / 10;
        for (let k = 0; k < steps; k++) {
          cells.add([x1 + ((x2 - x1) * (k + 0.5)) / steps, y1 + ((y2 - y1) * (k + 0.5)) / steps].join());
        }
      }
      return cells;
    });
    expect([...pieces[0]!].filter((cell) => pieces[1]!.has(cell))).toEqual([]);
  });

  it('passes the corners that the user set', () => {
    let { circuit, a, s } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(s, 'A'), [[200, -60]]);
    const p = circuit.wires[0]!.points;
    expect(p.some((v, i) => i % 2 === 0 && v <= 200 && p[i + 1] === -60)).toBe(true);
    expect(complaints(circuit, library)).toEqual([]);
  });
});

describe('moving', () => {
  it('takes the wires along and leaves the others alone', () => {
    let { circuit, a, b, sum } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'A'));
    circuit = connect(circuit, library, pin(b, 'Y'), pin(sum, 'B'));
    const moved = moveParts(circuit, library, new Set([b]), 0, 50);
    expect(complaints(moved, library)).toEqual([]);
    expect(moved.wires[0]).toBe(circuit.wires[0]);
    expect(moved.wires[1]!.points).not.toEqual(circuit.wires[1]!.points);
  });

  it('shifts wires between moved parts without changing their shape', () => {
    let { circuit, a, sum } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'A'));
    const moved = moveParts(circuit, library, new Set([a, sum]), 30, 40);
    expect(moved.wires[0]!.points).toEqual(circuit.wires[0]!.points.map((v, i) => v + (i % 2 === 0 ? 30 : 40)));
  });

  it('stays sound through many random moves', () => {
    let { circuit, a, b, sum, s, t } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'A'));
    circuit = connect(circuit, library, pin(b, 'Y'), pin(sum, 'B'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(s, 'A'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(t, 'A'));
    circuit = connect(circuit, library, pin(a, 'Y'), pin(t, 'A'));
    const nets = (c: Circuit): string => new Netlist(c, library).nets.map((net) => net.pins.filter((p) => p.end.pin !== 'J').map((p) => `${p.end.part}.${p.end.pin}`).sort().join()).filter((x) => x).sort().join(' ');
    const before = nets(circuit);
    let seed = 7;
    const random = (n: number): number => (seed = (seed * 16807) % 2147483647) % n;
    for (let i = 0; i < 120; i++) {
      const id = [a, b, sum, s, t][random(5)]!;
      circuit = random(4) === 0 ? turnParts(circuit, library, new Set([id]), random(2) === 0 ? 'turn' : 'mirror') : moveParts(circuit, library, new Set([id]), (random(21) - 10) * 10, (random(21) - 10) * 10);
      expect(complaints(circuit, library), `step ${i}`).toEqual([]);
      const now = new Netlist(circuit, library);
      // Pins that came to lie on each other may have been joined; nothing may fall apart.
      for (const group of before.split(' ')) {
        const ends = group.split(',').map((text) => ({ part: Number(text.split('.')[0]), pin: text.split('.')[1]! }));
        expect(new Set(ends.map((end) => now.at(end))).size, `step ${i}`).toBe(1);
      }
    }
  });
});

describe('turning several parts', () => {
  const group = (): { circuit: Circuit; ids: Set<number> } => {
    let { circuit, sum, t } = scene();
    circuit = addPart(circuit, library, { type: 'STI', x: 320, y: 140 });
    const sti = circuit.parts.at(-1)!.id;
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(sti, 'A'), [[290, 300]]);
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(t, 'A'));
    return { circuit, ids: new Set([sum, sti, t]) };
  };
  const place = (circuit: Circuit, part: number): number => partOf(circuit, part)!.x + partOf(circuit, part)!.y;
  const shapes = (circuit: Circuit): string[] => circuit.wires.map((wire) => wire.points.map((v, i) => v - wire.points[i % 2]!).join());

  it('mirrors the wires between them too, so mirroring twice changes nothing', () => {
    const { circuit, ids } = group();
    const once = turnParts(circuit, library, ids, 'mirror');
    expect(complaints(once, library)).toEqual([]);
    expect(once.wires.map((wire) => wire.points.length)).toEqual(circuit.wires.map((wire) => wire.points.length));
    expect(shapes(turnParts(once, library, ids, 'mirror'))).toEqual(shapes(circuit));
  });

  it('turns the wires with them and does not wander off', () => {
    const { circuit, ids } = group();
    let turned = circuit;
    for (let i = 0; i < 8; i++) {
      turned = turnParts(turned, library, ids, 'turn');
      expect(turned.wires.map((wire) => wire.points.length)).toEqual(circuit.wires.map((wire) => wire.points.length));
      expect(complaints(turned, library)).toEqual([]);
    }
    expect(shapes(turned)).toEqual(shapes(circuit));
    expect(Math.abs(place(circuit, [...ids][0]!) - place(turned, [...ids][0]!))).toBeLessThanOrEqual(10);
  });
});

describe('removing', () => {
  it('takes the wires of a part along and closes joints', () => {
    let { circuit, sum, s, t } = scene();
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(s, 'A'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(t, 'A'));
    circuit = removeItems(circuit, library, new Set([t]), new Set());
    expect(complaints(circuit, library)).toEqual([]);
    expect(joints(circuit)).toBe(0);
    expect(circuit.wires).toHaveLength(1);
    expect(joined(circuit, { part: sum, pin: 'Y' }, { part: s, pin: 'A' })).toBe(true);
  });

  it('removes only one branch when one wire is removed', () => {
    let { circuit, sum, s, t } = scene();
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(s, 'A'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(t, 'A'));
    const branch = circuit.wires.find((wire) => wire.from.part === t || wire.to.part === t)!;
    circuit = removeItems(circuit, library, new Set(), new Set([branch.id]));
    expect(complaints(circuit, library)).toEqual([]);
    expect(joined(circuit, { part: sum, pin: 'Y' }, { part: s, pin: 'A' })).toBe(true);
    expect(joined(circuit, { part: sum, pin: 'Y' }, { part: t, pin: 'A' })).toBe(false);
  });
});

describe('copying', () => {
  it('copies parts with the wires between them and gives new names to inputs', () => {
    let { circuit, a, sum, s } = scene();
    circuit = connect(circuit, library, pin(a, 'Y'), pin(sum, 'A'));
    circuit = connect(circuit, library, pin(sum, 'Y'), pin(s, 'A'));
    const piece = copyParts(circuit, library, new Set([a, sum]));
    const { circuit: pasted, added } = paste(circuit, library, piece, 0, 300);
    expect(complaints(pasted, library)).toEqual([]);
    expect(pasted.parts).toHaveLength(circuit.parts.length + 2);
    expect(pasted.wires).toHaveLength(circuit.wires.length + 1);
    expect([...added].map((id) => partOf(pasted, id)!.name)).toContain('C');
  });
});

it('drops wires of trits that a narrower display no longer has', () => {
  let { circuit, a } = scene();
  circuit = addPart(circuit, library, { type: 'decimal', x: 300, y: 200 });
  const display = circuit.parts.at(-1)!.id;
  circuit = connect(circuit, library, pin(a, 'Y'), pin(display, 'T2'));
  circuit = setWidth(circuit, library, display, 2);
  expect(circuit.wires).toHaveLength(0);
  expect(pinPoint(library, partOf(circuit, display)!, 'T2')).toBeNull();
});
