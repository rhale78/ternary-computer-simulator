import { expect, it } from 'vitest';
import { assignLanes } from './lanes';

it('keeps short jumps close to the code and overlapping ones apart', () => {
  const lanes = assignLanes(
    [
      { from: 10, to: 0 },
      { from: 5, to: 3 },
      { from: 20, to: 22 },
    ],
    { first: 0, last: 30 },
    4,
  );
  expect(lanes).toEqual([
    { from: 5, to: 3, lane: 0 },
    { from: 20, to: 22, lane: 0 },
    { from: 10, to: 0, lane: 1 },
  ]);
});

it('shows jumps with one end in view only, and no more than there are lanes', () => {
  const all = [
    { from: 1, to: 100 },
    { from: 2, to: 90 },
    { from: 3, to: 80 },
    { from: -5, to: 60 },
  ];
  expect(assignLanes(all, { first: 0, last: 30 }, 2).map((jump) => jump.from)).toEqual([3, 2]);
});
