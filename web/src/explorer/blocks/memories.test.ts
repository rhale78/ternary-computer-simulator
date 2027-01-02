import { describe, expect, it } from 'vitest';
import { CACHE, SMALL_CACHE, NETWORK_MEMORY, ROM, TAG_COPY } from './memories';
import { DEVICES, dice, PARTS, pinsOf, wiresOf, type Levels } from './testing';
import type { BlockPlan } from './types';

const rom = PARTS['Rom']!;

describe('the inside of the ROM', () => {
  it('opens each bank exactly when the chip drives it, at the same tryte', () => {
    const next = dice(11);
    for (let round = 0; round < 300; round++) {
      const rows = [0, 1, 2].map(() => next(-3280, 3280));
      const chosen = [0, 1, 2].map(() => next(-1, 1));
      const read = next(-1, 1);
      const select = chosen[0]! + 3 * chosen[1]! + 9 * chosen[2]!;
      // BankedArray: a bank drives its output while READ and its trit of SELECT are +.
      const trytes = chosen.map((trit) => (trit > 0 && read > 0 ? next(-9841, 9841) : null));
      const levels: Levels = { SELECT: select, READ: read };
      rows.forEach((row, i) => {
        levels[`ROW${i}`] = row;
        levels[`Q${i}`] = trytes[i]!;
      });
      const pins = pinsOf(rom, levels);
      const facts = ROM.derive(pins, null, 'u7');
      const faces = ROM.faces(facts);
      const wires = wiresOf(ROM, rom, pins, facts);
      facts.banks.forEach((bank, i) => {
        expect(bank.row! * 81 + bank.column!).toBe(rows[i]);
        // The ROM is the lowest memory: its centre is -(3^13).
        expect(bank.address).toBe(-1594323 + 3 * rows[i]! + i - 1);
        expect(bank.reads).toBe(trytes[i] !== null);
        expect(wires.on(`open_${i}`)).toBe(trytes[i] !== null);
        expect(wires.value(`from_cells_${i}`)).toBe(trytes[i]);
        const cells = faces[`cells_${i}`]!;
        expect(cells.kind === 'cells' && cells.row !== null).toBe(trytes[i] !== null);
      });
    }
  });
});

describe.each([[CACHE, 364], [SMALL_CACHE, 121]] as const)('the inside of a cache memory, $cell', (diagram, last) => {
  it('shows entry, tag and data as the memory gives them', () => {
    const next = dice(5);
    for (let round = 0; round < 300; round++) {
      const [index, data, tag, inUse, write, clear, drop] = [next(-last, last), next(-9841, 9841), next(-3280, 3280), next(0, 1), next(-1, 1), next(-1, 1), next(-1, 1)];
      const pins = pinsOf(PARTS[diagram.cell]!, { INDEX: index, DATA_IN: 7, TAG_IN: -5, WRITE: write, CLEAR: clear, LOOK: 3, DROP: drop, DATA: data, TAG: tag + 6561 * inUse });
      const facts = diagram.derive(pins, null, 'sram');
      expect(facts.line! * 9 + facts.place!).toBe(index);
      expect(facts.inUse).toBe(inUse === 1);
      expect(facts.tag).toBe(tag);
      expect(facts.data).toBe(data);
      // CacheSram.ClockEdge: clearing wins over writing.
      expect(facts.clears).toBe(clear > 0);
      expect(facts.writes).toBe(write > 0 && clear <= 0);
      expect(facts.drops).toBe(drop > 0 && clear <= 0);
      expect(diagram.faces(facts)['data_cells']).toMatchObject({ kind: 'cells', way: facts.writes ? 'write' : 'read' });
    }
  });
});

describe('the inside of the second copy of the tags', () => {
  it('shows the tag that the bus listener asks for, and what the clock edge will do', () => {
    const at = (levels: Record<string, number>) => {
      const facts = TAG_COPY.derive(pinsOf(PARTS['CacheTagCopy']!, { INDEX: 0, TAG_IN: 0, WRITE: -1, CLEAR: -1, DROP: -1, LOOK: -50, TAG: 6561 - 12, ...levels }), null, 'tag_copy');
      const face = TAG_COPY.faces(facts)['tag_cells']!;
      return { facts, text: face.kind === 'cells' ? face.text : '' };
    };
    expect(at({}).facts).toMatchObject({ inUse: true, tag: -12 });
    expect(at({}).facts.line! * 9 + at({}).facts.place!).toBe(-50);
    expect(at({ DROP: 1 }).text).toBe('this entry goes');
    expect(at({ DROP: 1, CLEAR: 1 }).text).toBe('all entries go');
    expect(at({ WRITE: 1 }).text).toBe('takes a new tag');
    expect(at({ TAG: -12 }).text).toBe('not in use');
  });
});

describe('the inside of the frame memory', () => {
  it('names the places by what the pins ask for', () => {
    const cell = PARTS['NetworkMemory']!;
    for (const place of [-1, 0, 1]) {
      const pins = pinsOf(cell, { ROW: 7, WRITE: 1, D: 0, SENT: 3, FILL: -place, GOT: 4, TRYTE: 77, TAKE: place, OUTGOING: 5, WAITING: 9, PUT: 1, KEEP: 0 });
      const devices = structuredClone(DEVICES);
      devices.network.lengths = [0, 0, 0].map((_, i) => (i === place + 1 ? 9 : 0));
      const faces = NETWORK_MEMORY.faces(NETWORK_MEMORY.derive(pins, devices, 'memory'));
      const face = faces['received_frames']!;
      expect(face.kind === 'rows' && face.mark).toBe(place + 1);
      expect(face.kind === 'rows' && face.rows.map((row) => row[1].trim().replace(/ +/g, ' '))).toEqual([...[-1, 0, 1].map((p) => (p === place ? '9 trytes' : 'free')), 'tryte 4']);
      expect(face.kind === 'rows' && face.rows[3]![0]).toBe(`fills place ${-place || 0}`);
    }
  });
});

describe('the selectors of the memories', () => {
  it('leave the words in them free of the way to the chosen column', () => {
    // The name is written from x 9 on, 5.2 for a letter as measured in a picture, and the way comes up from the pins below.
    for (const diagram of [ROM, CACHE, SMALL_CACHE] as { blocks: Record<string, BlockPlan> }[]) {
      for (const [name, plan] of Object.entries(diagram.blocks).filter(([key]) => /(column|data|tag)_selector/.test(key))) {
        const words = 9 + name.replace(/_\d$/, '').length * 6;
        for (const [side, x] of Object.values(plan.pins)) {
          expect(side !== 'S' || x > words, `${name} at ${x}, words to ${words}`).toBe(true);
        }
      }
    }
  });
});
