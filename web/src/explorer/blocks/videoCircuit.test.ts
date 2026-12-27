import { describe, expect, it } from 'vitest';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';
import { VIDEO_CIRCUIT } from './videoCircuit';

const cell = PARTS['VideoChip']!;
const quiet: Levels = Object.fromEntries(cell.nets!.map(({ name }) => [name, 0]));
const rowsOf = (levels: Levels, block: string): Record<string, string> => {
  const face = VIDEO_CIRCUIT.faces(VIDEO_CIRCUIT.derive(pinsOf(cell, { ...quiet, ...levels }), DEVICES, 'u8'))[block];
  return face?.kind === 'rows' ? Object.fromEntries(face.rows) : {};
};

describe('the block view of the video controller made of gates', () => {
  it('shows on its wires what is on the wires of the circuit', () => {
    const next = dice(17);
    const pairs = {
      line: 'beam.LINE', glyph_row: 'beam.GLYPH_ROW', address: 'address.ADDRESS', character: 'address.CELL', picture: 'memory.PICTURE', trytes: 'fetched', shape_of_letter: 'characters', here: 'fetched_cursor',
      letter: 'style', window: 'window', kind: 'kind', front: 'dot.FRONT', back: 'dot.BACK', level: 'dot.LEVEL', direct: 'dot.TRYTE', front_colour: 'palette.FRONT_COLOUR', back_colour: 'palette.BACK_COLOUR',
      mixed: 'mixer', start: 'registers.START', cursor: 'registers.CURSOR', shape: 'registers.SHAPE', reads: 'access.READS', written: 'data_amplifier', answer: 'registers.Q',
    };
    for (let round = 0; round < 100; round++) {
      const levels = Object.fromEntries(cell.nets!.map(({ name, width }) => [name, next(-((3 ** Math.min(width, 18) - 1) / 2), (3 ** Math.min(width, 18) - 1) / 2)]));
      const pins = pinsOf(cell, levels);
      const wires = wiresOf(VIDEO_CIRCUIT, cell, pins, VIDEO_CIRCUIT.derive(pins, DEVICES, 'u8'));
      for (const [wire, net] of Object.entries(pairs)) {
        expect([wire, wires.value(wire)]).toEqual([wire, levels[net]]);
      }
    }
  });

  it('takes the counter of the mode that is set', () => {
    // The counters have their zero in the middle of the picture: 364 dots before it in both fine modes, 121 blocks in the other.
    const counters = { 'beam.TEXT': -364, 'beam.FINE': 0, 'beam.BLOCK': 121, 'beam.LINE': -364 };
    expect(rowsOf({ ...counters, kind: 0 }, 'beam_counter')).toMatchObject({ dot: '  0', 'line of 525': '  0' });
    expect(rowsOf({ ...counters, kind: -1 }, 'beam_counter')).toMatchObject({ dot: '364' });
    expect(rowsOf({ ...counters, kind: 1 }, 'beam_counter')).toMatchObject({ dot: '242' });
  });

  it('says when the beam is in a pause, and which way the colour comes', () => {
    expect(rowsOf({ 'dot.SEEN': -1 }, 'dot_picker')).toMatchObject({ now: 'pause' });
    expect(rowsOf({ 'dot.SEEN': 1, SLOT: 0 }, 'dot_picker')).toMatchObject({ now: 'draws' });
    expect(rowsOf({ kind: 1 }, 'path_selector')).toEqual({ colour: 'memory' });
    expect(rowsOf({ kind: 0 }, 'path_selector')).toEqual({ colour: 'palette' });
  });
});
