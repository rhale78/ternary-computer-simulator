import { expect, it } from 'vitest';
import { library } from '../fixtures';
import { EMPTY } from '../model/circuit';
import { addPart, moveParts } from '../model/edit';
import { begin, change, redo, undo } from './history';

it('goes back and forth through every change', () => {
  const one = addPart(EMPTY, library, { type: 'SUM', x: 0, y: 0 });
  const two = addPart(one, library, { type: 'CONS', x: 0, y: 100 });
  let history = change(change(begin(EMPTY), one), two);
  history = undo(history);
  expect(history.now).toBe(one);
  history = undo(undo(history));
  expect(history.now).toBe(EMPTY);
  history = redo(redo(redo(history)));
  expect(history.now).toBe(two);
});

it('forgets the undone when something new is done, and keeps nothing for no change', () => {
  const one = addPart(EMPTY, library, { type: 'SUM', x: 0, y: 0 });
  let history = undo(change(begin(EMPTY), one));
  history = change(history, addPart(EMPTY, library, { type: 'MIN', x: 0, y: 0 }));
  expect(history.future).toEqual([]);
  expect(change(history, history.now)).toBe(history);
});

it('counts pushes with the same tag as one step', () => {
  const one = addPart(EMPTY, library, { type: 'SUM', x: 0, y: 0 });
  let history = change(begin(EMPTY), one);
  for (let i = 0; i < 5; i++) {
    history = change(history, moveParts(history.now, library, new Set([1]), 10, 0), 'push');
  }
  expect(history.now.parts[0]!.x).toBe(50);
  expect(undo(history).now).toBe(one);
});
