import { describe, expect, it } from 'vitest';
import type { CellDto } from '../../net/protocol';
import { CHARACTERS, PALETTE, PICTURES, RAM_CELLS, ROM_CELLS, UPPER_RAM_CELLS, VIDEO_CELLS } from './arrays';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';

/** All wires of a group on minus but the one that a predecoder of these trits would raise. */
function oneOf(cell: CellDto, prefix: string, number: number): Levels {
  const levels: Levels = {};
  let rest = number;
  for (const port of cell.ports.filter(({ name }) => new RegExp(`^${prefix}\\d$`).test(name))) {
    const digit = rest - port.width * Math.round(rest / port.width);
    rest = Math.round((rest - digit) / port.width);
    const plus = digit + (port.width - 1) / 2;
    // -1 on every wire is -(3^width - 1) / 2; a plus instead adds twice the weight of the wire.
    levels[port.name] = -(3 ** port.width - 1) / 2 + 2 * 3 ** plus;
  }
  return levels;
}

describe('the cells behind the selecting gates', () => {
  it.each([
    [RAM_CELLS, 729, 729],
    [UPPER_RAM_CELLS, 2187, 729],
    [ROM_CELLS, 81, 81],
    [VIDEO_CELLS, 243, 243],
  ] as const)('shows in $cell the line and the column whose wires are plus', (diagram, lines, columns) => {
    const cell = PARTS[diagram.cell]!;
    const next = dice(31);
    for (let round = 0; round < 200; round++) {
      const line = next(-(lines - 1) / 2, (lines - 1) / 2);
      const column = next(-(columns - 1) / 2, (columns - 1) / 2);
      const open = next(-1, 1);
      const tryte = next(-9841, 9841);
      const pins = pinsOf(cell, { ...oneOf(cell, 'LINE', line), ...oneOf(cell, 'COLUMN', column), ...oneOf(cell, 'BEAM_LINE', column), ...oneOf(cell, 'BEAM_COLUMN', line), OPEN: open, BITS: tryte });
      const facts = diagram.derive(pins, null, 'cells');
      expect([facts.line, facts.column, facts.reads]).toEqual([line, column, open > 0]);
      const wires = wiresOf(diagram, cell, pins, facts);
      expect([wires.value('line'), wires.value('column')]).toEqual([line, column]);
      const face = diagram.faces(facts)['cells']!;
      expect(face.kind === 'cells' && face.row).toBeCloseTo((line + (lines - 1) / 2 + 0.5) / lines);
      if (diagram === VIDEO_CELLS) {
        expect([wires.value('beam_line'), wires.value('beam_column')]).toEqual([column, line]);
      }
    }
  });

  it('names no line while none or two of its wires are plus', () => {
    const cell = PARTS['RamArray']!;
    const none = pinsOf(cell, { ...oneOf(cell, 'LINE', 5), ...oneOf(cell, 'COLUMN', 5), LINE1: -9841 });
    expect(RAM_CELLS.derive(none, null, 'cells').line).toBeNull();
    const two = pinsOf(cell, { ...oneOf(cell, 'LINE', 5), ...oneOf(cell, 'COLUMN', 5), LINE1: -9841 + 2 + 6 });
    expect(RAM_CELLS.derive(two, null, 'cells').line).toBeNull();
    expect(RAM_CELLS.faces(RAM_CELLS.derive(two, null, 'cells'))['cells']).toMatchObject({ row: null, way: null });
  });
});

describe('the small memories of the video controller', () => {
  it('shows nine dots of a character from left to right', () => {
    const cell = PARTS['CharacterRom']!;
    // The leftmost dot is the highest trit.
    const facts = CHARACTERS.derive(pinsOf(cell, { CHARACTER: 65, ROW: -13, DOTS: 6561 - 2187 }), null, 'characters');
    const face = CHARACTERS.faces(facts)['shapes']!;
    expect(face.kind === 'rows' && face.rows).toContainEqual(['dots', '#.+++++++']);
    expect(face.kind === 'rows' && face.rows).toContainEqual(['row', ' 0']);
  });

  it('marks the front colour of the dot in the palette', () => {
    const cell = PARTS['PaletteMemory']!;
    const facts = PALETTE.derive(pinsOf(cell, { INDEX: 0, WRITE: -1, D: 0, Q: 0, FRONT: 13, FRONT_COLOUR: 9841, BACK: -13, BACK_COLOUR: -9841 }), DEVICES, 'palette');
    expect(PALETTE.faces(facts)['colours']).toMatchObject({ kind: 'colours', at: 26, list: DEVICES.video.palette });
  });

  it('shows the count of the pictures', () => {
    const facts = PICTURES.derive(pinsOf(PARTS['PictureCount']!, { COUNT: 1234 }), null, 'frames');
    expect(PICTURES.faces(facts)['real_time']).toMatchObject({ rows: [['pictures', '       1,234']] });
  });
});
