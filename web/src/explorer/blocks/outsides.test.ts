import { describe, expect, it } from 'vitest';
import { DISK_PLATTER, KEY_MEMORY, KEYS_AND_MOUSE, PIN_SWITCHES, SYSTEM_OUTSIDE } from './outsides';
import { DEVICES, PARTS, pinsOf, wiresOf, type Levels } from './testing';
import type { Diagram, Face } from './types';

const textOf = (face: Face | undefined): string => (face?.kind === 'rows' ? face.rows.map((row) => row.join(' ').replace(/ +/g, ' ')).join('\n') : '');

function look<F>(diagram: Diagram<F>, levels: Levels): { text: Record<string, string>; wires: ReturnType<typeof wiresOf> } {
  const cell = PARTS[diagram.cell]!;
  const pins = pinsOf(cell, levels);
  const facts = diagram.derive(pins, DEVICES, 'part');
  return { text: Object.fromEntries(Object.entries(diagram.faces(facts)).map(([name, face]) => [name, textOf(face)])), wires: wiresOf(diagram, cell, pins, facts) };
}

describe('the parts without gates', () => {
  it('the disk says what it does with the sector and the row', () => {
    const quiet: Levels = { SECTOR: 41, LOAD: -1, STORE: -1, ROW: -121, WRITE: -1, PRESENT: 1, SIZE: 19683, FAILED: -1 };
    expect(look(DISK_PLATTER, quiet).text['disk_file']).toBe('sector 41\nnow rests\nsectors in all 19,683');
    expect(look(DISK_PLATTER, { ...quiet, LOAD: 1 }).text['disk_file']).toContain('gives a sector');
    expect(look(DISK_PLATTER, { ...quiet, STORE: 1 }).text['disk_file']).toContain('takes a sector');
    expect(look(DISK_PLATTER, { ...quiet, PRESENT: -1 }).text['disk_file']).toContain('no disk');
    expect(look(DISK_PLATTER, { ...quiet, FAILED: 1 }).text['disk_file']).toContain('does not work');
    expect(look(DISK_PLATTER, { ...quiet, WRITE: 1 }).text['sector_buffer']).toBe('row -121\nnext clock takes a row');
  });

  it('a key and a movement show only in the cycle in which they are handed in', () => {
    const quiet: Levels = { KEY: -1, WORD: 77, MOVED: -1, PLACED: -1, COLUMN: 12, LINE: 3 };
    expect(look(KEYS_AND_MOUSE, quiet).text).toEqual({ keyboard: 'now silence\nevent word 0', mouse: 'now lies still\ncolumn 12\nline 3' });
    expect(look(KEYS_AND_MOUSE, { ...quiet, KEY: 1 }).text['keyboard']).toBe('now hands in a key\nevent word 77');
    expect(look(KEYS_AND_MOUSE, { ...quiet, MOVED: 1, PLACED: 1 }).text['mouse']).toContain('hands in an event');
    expect(look(KEYS_AND_MOUSE, { ...quiet, PLACED: 1 }).text['mouse']).toContain('tells its place');
  });

  it('the queue names both places and what the clock will do', () => {
    const quiet: Levels = { FILL: 5, TAKE: -3, WRITE: -1, READ: -1, D: 0, Q: 900 };
    expect(look(KEY_MEMORY, quiet).text['key_events']).toBe('next free place 5\noldest at place -3\nthe oldest event 900\nnext clock keeps all');
    expect(look(KEY_MEMORY, { ...quiet, WRITE: 1 }).text['key_events']).toContain('takes an event in');
    expect(look(KEY_MEMORY, { ...quiet, READ: 1 }).text['key_events']).toContain('lets the oldest go');
  });

  it('a random number shows when READY takes it, and a secret one never', () => {
    const quiet: Levels = { REG: 2, D: 0, WRITES_SOUND: -1, WRITES_SYSTEM: -1, RANDOM: -1, SECRET: -1, READY: -1, NUMBER: 4711, SPEED: 5000 };
    expect(look(SYSTEM_OUTSIDE, quiet).text).toEqual({ listener: 'now silence\nregister none', random_numbers: 'asked for nothing\nanswer none', clock_setting: 'kilohertz 5,000' });
    expect(look(SYSTEM_OUTSIDE, { ...quiet, RANDOM: 1 }).text['random_numbers']).toBe('asked for a random number\nanswer none');
    expect(look(SYSTEM_OUTSIDE, { ...quiet, RANDOM: 1, READY: 1 }).text['random_numbers']).toBe('asked for a random number\nanswer 4,711');
    expect(look(SYSTEM_OUTSIDE, { ...quiet, SECRET: 1, READY: 1 }).text['random_numbers']).not.toContain('4,711');
    expect(look(SYSTEM_OUTSIDE, { ...quiet, WRITES_SYSTEM: 1 }).text['listener']).toBe('now hears a word\nregister 2');
  });

  it('the bench shows the switches from the highest pin down, and a dot where nothing is plugged in', () => {
    // Pin 0 is plus, pin 1 minus, pin 2 is 0; the other pins of port A are free.
    const { text } = look(PIN_SWITCHES, { LEVEL_A: 1 - 3, PLUGGED_A: 1 + 3 + 9 - (19683 - 27) / 2, LEVEL_B: 0, PLUGGED_B: -9841, LEVEL_IN: 9, PLUGGED_IN: 13, SEEN: 1 - 9 });
    expect(text).toEqual({ switches_a: 'levels ......0-+\nplugged in yes', switches_b: 'levels .........\nplugged in no', counter_inputs: 'levels +00\nplugged in yes', lamps: 'levels -0+' });
  });
});
