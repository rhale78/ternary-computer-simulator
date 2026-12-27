import type { Circuit } from '../model/circuit';

/** The circuits that undo and redo go through. */
export interface History {
  past: readonly Circuit[];
  now: Circuit;
  future: readonly Circuit[];
  /** Changes with the same tag that follow each other count as one step, such as pushing with an arrow key. */
  tag: string | null;
}

const MOST = 300;

export const begin = (circuit: Circuit): History => ({ past: [], now: circuit, future: [], tag: null });

export function change(history: History, next: Circuit, tag: string | null = null): History {
  if (next === history.now) {
    return history;
  }
  const same = tag !== null && tag === history.tag;
  return { past: same ? history.past : [...history.past, history.now].slice(-MOST), now: next, future: [], tag };
}

export function undo(history: History): History {
  const last = history.past.at(-1);
  return last ? { past: history.past.slice(0, -1), now: last, future: [history.now, ...history.future], tag: null } : history;
}

export function redo(history: History): History {
  const [next, ...rest] = history.future;
  return next ? { past: [...history.past, history.now], now: next, future: rest, tag: null } : history;
}
