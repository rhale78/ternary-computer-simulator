import { describe, expect, it } from 'vitest';
import { BAR_WIDTH, BARS, BLOCKS, SELECTORS, SHEET, signalOf, WIRES, type Point } from './drawing';
import { cell, design, film } from './film';
import { writer, type Moment } from './moment';
import { boxOf, LINES, namesShown, type Area } from './names';
import { findPlaces } from './signals';

const FILMS = ['arithmetic', 'memory', 'jumps', 'calls', 'multiply', 'special', 'noforward', 'unpiped', 'interrupt', 'waiting', 'corners', 'late'] as const;
const moments = FILMS.flatMap((name) => film(name).map((moment, i) => ({ moment, where: `${name} ${i}` })));
const write = writer('decimal');
/** Pixels of the screen per unit of the drawing: the whole sheet in a window of 1600, and as near as the wheel goes. */
const WHOLE = 1600 / SHEET.width;
const NEAREST = WHOLE * 6;

const segments = (points: readonly Point[]): Area[] =>
  points.slice(1).map(([x, y], i) => {
    const [px, py] = points[i]!;
    return { x: Math.min(x, px), y: Math.min(y, py), width: Math.abs(x - px), height: Math.abs(y - py) };
  });
const cross = (a: Area, b: Area): boolean => a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;
const wide = ({ x, y, width, height }: Area): Area => ({ x: x - 0.5, y: y - 0.5, width: width + 1, height: height + 1 });
const drawn = (moment: Moment) => WIRES.filter((wire) => !wire.shy || wire.used(moment));

describe('the names of the lines', () => {
  it('gives every line a name in plain words, both ends and a signal that the design has', async () => {
    const places = await findPlaces(design.top, design.cpu, cell);
    expect(Object.keys(LINES).sort()).toEqual(WIRES.map((wire) => wire.id).sort());
    for (const wire of WIRES) {
      const { name, from, to } = LINES[wire.id]!;
      expect(name, wire.id).toMatch(/^[A-Za-z][A-Za-z ]{2,29}$/);
      expect(name, wire.id).not.toMatch(/[A-Z]{4,}/);
      expect(from.length > 2 && to.length > 2 && from !== to, wire.id).toBe(true);
      moments.forEach(({ moment }) => expect(places.has(signalOf(wire.signal, moment)), wire.id).toBe(true));
    }
  });

  it.each(['decimal', 'trits', 'base27'] as const)('leaves no line without a name on the screen when the camera is near, with numbers as %s', (format) => {
    for (const { moment, where } of moments) {
      const shown = namesShown(moment, NEAREST, writer(format)).filter((name) => name.text !== '');
      const missing = drawn(moment).filter((wire) => !shown.some((name) => name.wires.includes(wire.id)));
      // 18 trits fill all the room there is on the way of a value to store. Its card has the name.
      expect(missing.map((wire) => wire.id).filter((id) => format !== 'trits' || id !== 'store'), where).toEqual([]);
    }
  });

  it('names most lines on the whole sheet, and none where the letters would be too small', () => {
    for (const { moment, where } of moments) {
      const names = new Set(namesShown(moment, WHOLE, write).filter((name) => name.text !== '').flatMap((name) => name.wires));
      expect(names.size, where).toBeGreaterThanOrEqual(38);
    }
    expect(namesShown(moments[0]!.moment, 700 / SHEET.width, write).filter((name) => !name.value)).toEqual([]);
  });

  it.each(['decimal', 'trits', 'base27'] as const)('writes no name or value across another text, a line or a part, with numbers as %s', (format) => {
    const each = writer(format);
    const parts: Area[] = [
      ...BLOCKS,
      ...BARS.flatMap(({ x }) => [{ x, y: 52, width: BAR_WIDTH, height: 88 }, { x, y: 186, width: BAR_WIDTH, height: 324 }]),
      // The slanted sides leave room at the corners, so only the narrow side counts.
      ...SELECTORS.map(({ shape }) => {
        const xs = shape.map(([x]) => x);
        const ys = shape.map(([, y]) => y).sort((a, b) => a - b);
        return shape[0]![1] === shape[1]![1]
          ? { x: shape[3]![0], y: ys[0]!, width: shape[2]![0] - shape[3]![0], height: ys[3]! - ys[0]! }
          : { x: Math.min(...xs), y: ys[1]!, width: Math.max(...xs) - Math.min(...xs), height: ys[2]! - ys[1]! };
      }),
    ];
    const crossings = new Set<string>();
    for (const { moment, where } of moments) {
      const lines = drawn(moment).flatMap((wire) => segments(wire.points).map((segment) => ({ id: wire.id, area: wide(segment) })));
      for (const scale of [WHOLE, WHOLE * 2, NEAREST]) {
        const shown = namesShown(moment, scale, each).map((name) => ({ what: `${name.wires[0]!} "${name.text}"`, box: boxOf(name) }));
        shown.forEach(({ what, box }, i) => {
          shown.slice(i + 1).filter((other) => cross(box, other.box)).forEach((other) => crossings.add(`${where}: ${what} and ${other.what}`));
          lines.filter(({ area }) => cross(box, area)).forEach(({ id }) => crossings.add(`${where}: ${what} on ${id}`));
          parts.filter((part) => cross(box, part)).forEach((part) => crossings.add(`${where}: ${what} on the part at ${part.x}, ${part.y}`));
        });
      }
    }
    expect([...crossings].slice(0, 60)).toEqual([]);
  });
});
