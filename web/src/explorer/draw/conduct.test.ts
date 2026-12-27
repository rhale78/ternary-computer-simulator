import { expect, it } from 'vitest';
import { LEVEL_CONFLICT, LEVEL_FLOATING, LEVEL_MINUS, LEVEL_PLUS, LEVEL_ZERO } from '../../net/protocol';
import { channelsOf, passing, tally } from './conduct';

it('names the level that both ends of a conducting transistor have', () => {
  expect([LEVEL_PLUS, LEVEL_ZERO, LEVEL_MINUS].map((level) => passing(level, level))).toEqual(['+', '0', '-']);
});

it('claims no level while the ends differ, or while one of them has none', () => {
  expect(passing(LEVEL_PLUS, LEVEL_ZERO)).toBe('between');
  expect(passing(LEVEL_MINUS, LEVEL_PLUS)).toBe('between');
  expect(passing(LEVEL_FLOATING, LEVEL_PLUS)).toBe('floating');
  expect(passing(LEVEL_CONFLICT, LEVEL_CONFLICT)).toBe('floating');
});

it('reads the levels at the ends of every transistor from a block of the server and counts them', () => {
  const nodes = 4;
  const devices = [
    { drain: 0, source: 0 },
    { drain: 1, source: 2 },
    { drain: 2, source: 3 },
    { drain: 3, source: 2 },
  ];
  // Nodes -, 0, + and +; the first transistor is off.
  const bytes = Uint8Array.from([LEVEL_MINUS, LEVEL_ZERO, LEVEL_PLUS, LEVEL_PLUS, 0, 1, 1, 1]);
  const channels = channelsOf(devices, nodes, bytes);
  expect(channels.map(({ passes }) => passes)).toEqual([null, 'between', '+', '+']);
  expect(channels[1]).toMatchObject({ drain: LEVEL_ZERO, source: LEVEL_PLUS });
  expect(tally(channels)).toEqual({ all: 4, on: 3, plus: 2, zero: 0, minus: 0, other: 1 });
});
