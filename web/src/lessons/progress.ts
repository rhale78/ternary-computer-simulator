import { create } from 'zustand';
import { api } from '../net/api';
import { LESSONS } from './content';
import type { Lesson } from './model';

export interface LessonProgress {
  /** Index of the step to go on with. */
  step: number;
  done: boolean;
  updated: string;
}

interface Lessons {
  progress: Record<string, LessonProgress>;
  /** The open lesson, or null for the overview. */
  open: Lesson | null;
  step: number;
  /** Tasks solved since the page was opened, as lesson/step. */
  solved: ReadonlySet<string>;
}

export const useLessons = create<Lessons>(() => ({ progress: {}, open: null, step: 0, solved: new Set() }));

let loaded = false;

/** The server keeps the progress, so it is there in every browser on this computer. */
export async function loadProgress(): Promise<void> {
  if (loaded) {
    return;
  }
  loaded = true;
  try {
    const saved = await api.get<Record<string, LessonProgress>>('/progress');
    useLessons.setState((state) => ({ progress: { ...saved, ...state.progress } }));
  } catch {
    // Without a server there is no machine either; the lessons can still be read.
    loaded = false;
  }
}

function remember(lesson: Lesson, step: number, done: boolean): void {
  const { progress } = useLessons.getState();
  const next = { ...progress, [lesson.id]: { step, done: done || (progress[lesson.id]?.done ?? false), updated: new Date().toISOString() } };
  useLessons.setState({ progress: next });
  api.put('/progress', next).catch(() => undefined);
}

export function openLesson(lesson: Lesson): void {
  const saved = useLessons.getState().progress[lesson.id];
  const step = saved && !saved.done ? Math.min(saved.step, lesson.steps.length - 1) : 0;
  useLessons.setState({ open: lesson, step });
}

export function goTo(step: number): void {
  const { open } = useLessons.getState();
  if (open && open.steps[step]) {
    useLessons.setState({ step });
    remember(open, step, false);
  }
}

export function finish(): void {
  const { open } = useLessons.getState();
  if (open) {
    remember(open, 0, true);
    useLessons.setState({ open: null, step: 0 });
  }
}

export const closeLesson = (): void => useLessons.setState({ open: null });

export const taskKey = (lesson: Lesson, step: number): string => `${lesson.id}/${step}`;

export const markSolved = (key: string): void =>
  useLessons.setState((state) => (state.solved.has(key) ? state : { solved: new Set([...state.solved, key]) }));

/** The lesson to go on with: one that was begun, or the first that is not done. */
export function nextLesson(progress: Record<string, LessonProgress>): Lesson | null {
  const open = LESSONS.filter((lesson) => !progress[lesson.id]?.done);
  const begun = open.filter((lesson) => progress[lesson.id]).sort((a, b) => progress[b.id].updated.localeCompare(progress[a.id].updated));
  return begun[0] ?? open[0] ?? null;
}
