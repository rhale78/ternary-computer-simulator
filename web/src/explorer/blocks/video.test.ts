import { describe, expect, it } from 'vitest';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';
import { VIDEO } from './video';

const cell = PARTS['VideoController']!;
const quiet: Levels = { BANK_SELECT: 0, READ: 0, WRITE: 0, SELECT: 0, REG: 0, RW: 1, READY: 1 };

describe('the inside of the video controller', () => {
  it('opens for the processor the same tryte of each bank as the chip', () => {
    const next = dice(21);
    for (let round = 0; round < 300; round++) {
      const rows = [0, 1, 2].map(() => next(-29524, 29524));
      const chosen = [0, 1, 2].map(() => next(-1, 1));
      const [read, write] = [next(-1, 1), next(-1, 1)];
      const given = [0, 1, 2].map(() => next(-9841, 9841));
      const stored = chosen.map((trit) => (trit > 0 && read > 0 ? next(-9841, 9841) : null));
      const levels: Levels = { ...quiet, BANK_SELECT: chosen[0]! + 3 * chosen[1]! + 9 * chosen[2]!, READ: read, WRITE: write, BANK_D: given[0]! + 19683 * given[1]! + 19683 ** 2 * given[2]! };
      rows.forEach((row, i) => {
        levels[`ROW${i}`] = row;
        levels[`Q${i}`] = stored[i]!;
      });
      const pins = pinsOf(cell, levels);
      const facts = VIDEO.derive(pins, DEVICES, 'u8');
      const wires = wiresOf(VIDEO, cell, pins, facts);
      facts.banks.forEach((bank, i) => {
        // BankedArray and VideoBehavior in ChipBehaviors.cs; the centre of the video memory is 1,594,323.
        expect(bank.address).toBe(1594323 + 3 * rows[i]! + i - 1);
        expect(bank.reads).toBe(chosen[i]! > 0 && read > 0);
        expect(bank.writes).toBe(chosen[i]! > 0 && write > 0);
        expect(wires.value(`place_${i}`)).toBe(bank.reads || bank.writes ? rows[i] : null);
        expect(wires.value(`data_${i}`)).toBe(bank.reads ? stored[i] : bank.writes ? given[i] : null);
      });
    }
  });

  const at = (mode: 0 | 1 | 2, line: number, along: number, start = 0) => {
    const devices = structuredClone(DEVICES);
    Object.assign(devices.video, { mode, start, beam: { ...devices.video.beam, line, along } });
    return VIDEO.derive(pinsOf(cell, quiet), devices, 'u8').beam!;
  };

  it('finds the tryte under the beam in every mode', () => {
    expect(at(0, 0, 0)).toMatchObject({ seen: true, x: 0, y: 0, offset: 0, inside: 0 });
    // Text line 24, cell 79: the last cell of 2000, its last dot.
    expect(at(0, 485, 0.7999)).toMatchObject({ x: 719, y: 399, offset: 2 * 1999, inside: 9 * 15 + 8 });
    expect(at(1, 485, 0.7999)).toMatchObject({ x: 242, y: 161, offset: 243 * 162 - 1, inside: 0 });
    expect(at(2, 485, 0.7999, -88573)).toMatchObject({ x: 647, y: 485, offset: -88573 + 216 * 486 - 1, inside: 2 });
    expect(at(2, 1, 0, -50000).offset).toBe(-50000 + 216);
    expect(at(1, 0, 0, 88573 + 1).offset).toBe(-88573);
  });

  it('names the same dot as the beam of the machine all through a frame', () => {
    // VideoBeam.At in VideoBeam.cs: a line lasts 3969/25 cycles, and four fifths of it are picture. Whole numbers, so no rounding.
    const wrong: number[] = [];
    for (const [mode, dots] of [[0, 720], [1, 243], [2, 648]] as const) {
      for (let cycle = 0; cycle < 486 * 159; cycle += 7) {
        const line = Math.floor((cycle * 25) / 3969);
        const parts = cycle * 25 - line * 3969;
        if (line < 486 && parts * 5 < 3969 * 4 && at(mode, line, parts / 3969).x !== Math.floor((parts * 5 * dots) / (3969 * 4))) {
          wrong.push(cycle);
        }
      }
    }
    expect(wrong).toEqual([]);
  });

  it('rests in the pauses', () => {
    expect(at(0, 10, 0.8)).toMatchObject({ seen: false, pause: -1 });
    expect(at(0, 486, 0.1)).toMatchObject({ seen: false, pause: 1 });
    expect(at(0, 485, 0.1)).toMatchObject({ seen: true, pause: 0 });
  });

  it('says what the beam does in words that fit beside their label', () => {
    for (const [line, along] of [[10, 0.1], [10, 0.9], [500, 0.1]] as const) {
      const devices = structuredClone(DEVICES);
      Object.assign(devices.video.beam, { line, along });
      const face = VIDEO.faces(VIDEO.derive(pinsOf(cell, quiet), devices, 'u8')).beam_counter!;
      // In a block of this width, label and value touch at about 20 characters.
      expect(face.kind === 'rows' && face.rows.every(([label, value]) => label.length + 1 + value.length <= 16)).toBe(true);
    }
  });

  it('opens only the path of the mode', () => {
    for (const mode of [0, 1, 2] as const) {
      const devices = structuredClone(DEVICES);
      devices.video.mode = mode;
      const facts = VIDEO.derive(pinsOf(cell, quiet), devices, 'u8');
      const faces = VIDEO.faces(facts);
      const now = (name: string): string => {
        const face = faces[name]!;
        return face.kind === 'rows' ? face.rows.at(-1)![1] : '';
      };
      expect([now('character_generator') !== 'rests', now('pixel_splitter') !== 'rests', now('path_selector').includes('memory')]).toEqual([mode === 0, mode === 2, mode === 1]);
    }
  });
});
