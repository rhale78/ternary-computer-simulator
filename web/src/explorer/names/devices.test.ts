import { describe, expect, it } from 'vitest';
import type { TransistorDto } from '../../net/protocol';
import dff from '../scene/dff.fixture.json';
import sti from '../scene/sti.fixture.json';
import { wholeDesign } from './design';
import { DEVICE_LETTER, DEVICE_SIZE, nameDevices } from './devices';
import { nameNodes } from './nodes';

/** Names that lie on a wire, on the channel of another transistor or on each other. */
function troubles(drawing: TransistorDto): string[] {
  const names = nameDevices(drawing, nameNodes(drawing));
  expect(names.map((name) => name.text)).toEqual(drawing.devices.map((d) => d.name));
  const boxes = names.map(({ text, x, y }) => ({ text, x1: x, y1: y - DEVICE_SIZE * 0.36, x2: x + text.length * DEVICE_LETTER, y2: y + DEVICE_SIZE * 0.36 }));
  return boxes.flatMap((a, i) => [
    ...drawing.wires.flatMap(({ points: p }) =>
      p.slice(2).flatMap((_, j) => {
        if (j % 2 === 1) {
          return [];
        }
        const [x1, y1, x2, y2] = [Math.min(p[j]!, p[j + 2]!), Math.min(p[j + 1]!, p[j + 3]!), Math.max(p[j]!, p[j + 2]!), Math.max(p[j + 1]!, p[j + 3]!)];
        return x1 < a.x2 && a.x1 < x2 && y1 < a.y2 && a.y1 < y2 ? [`${drawing.cell}: ${a.text} on a wire`] : x1 === x2 && x1 > a.x1 && x1 < a.x2 && y1 < a.y2 && a.y1 < y2 ? [`${drawing.cell}: ${a.text} on an upright wire`] : y1 === y2 && y1 > a.y1 && y1 < a.y2 && x1 < a.x2 && a.x1 < x2 ? [`${drawing.cell}: ${a.text} on a level wire`] : [];
      }),
    ),
    ...boxes.slice(i + 1).filter((b) => a.x1 < b.x2 && b.x1 < a.x2 && a.y1 < b.y2 && b.y1 < a.y2).map((b) => `${drawing.cell}: ${a.text} on ${b.text}`),
  ]);
}

describe('names of the transistors', () => {
  it('stand beside each of them, on no wire and on no other name', () => {
    expect([dff, sti].flatMap((drawing) => troubles(drawing as unknown as TransistorDto))).toEqual([]);
  });

  it.runIf(import.meta.env['VITE_TERN_DESIGN'])('do so in the whole design', async () => {
    const { transistors } = await wholeDesign(import.meta.env['VITE_TERN_DESIGN'] as string);
    expect([...transistors.values()].flatMap(troubles)).toEqual([]);
  }, 60_000);

  it('stay near their transistor', () => {
    const drawing = dff as unknown as TransistorDto;
    nameDevices(drawing).forEach((name, i) => {
      const d = drawing.devices[i]!;
      expect(Math.hypot(name.x - d.x, name.y - d.y), name.text).toBeLessThan(7);
    });
  });
});
