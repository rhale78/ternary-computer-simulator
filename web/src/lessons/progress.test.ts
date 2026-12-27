import { describe, expect, it, vi } from 'vitest';
import { LESSONS } from './content';
import { finish, goTo, nextLesson, openLesson, useLessons } from './progress';
import { programName } from './run';

vi.mock('../net/api', () => ({ api: { get: vi.fn(async () => ({})), put: vi.fn(async () => undefined) } }));
vi.mock('../net/client', () => ({ connection: { send: vi.fn(), onEvent: vi.fn(), onBlock: vi.fn(), onState: vi.fn(), subscribe: vi.fn() } }));

describe('progress', () => {
  it('goes on with the lesson that was touched last, then with the first open one', () => {
    expect(nextLesson({})?.id).toBe(LESSONS[0].id);
    const begun = { step: 2, done: false, updated: '2026-12-24T01:00:00Z' };
    expect(nextLesson({ gates: begun, board: { ...begun, updated: '2026-12-24T02:00:00Z' } })?.id).toBe('board');
    expect(nextLesson({ [LESSONS[0].id]: { ...begun, done: true } })?.id).toBe(LESSONS[1].id);
    expect(nextLesson(Object.fromEntries(LESSONS.map((lesson) => [lesson.id, { ...begun, done: true }])))).toBeNull();
  });

  it('opens a lesson at the step where it was left and keeps it done once it is done', () => {
    const lesson = LESSONS[2];
    openLesson(lesson);
    goTo(3);
    useLessons.setState({ open: null });
    openLesson(lesson);
    expect(useLessons.getState().step).toBe(3);
    goTo(99);
    expect(useLessons.getState().step).toBe(3);
    finish();
    expect(useLessons.getState().open).toBeNull();
    openLesson(lesson);
    expect(useLessons.getState().step).toBe(0);
    goTo(1);
    expect(useLessons.getState().progress[lesson.id].done).toBe(true);
  });

  it('knows programs by their bare names', () => {
    expect(programName('C:\\SAMPLES\\LOCKS.EXE')).toBe('LOCKS');
    expect(programName('edit')).toBe('EDIT');
  });
});
