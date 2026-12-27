import { create } from 'zustand';
import { api, cells } from '../../net/api';
import { toast } from '../../design';
import { EMPTY } from '../model/circuit';
import { draw, type Sketch } from '../model/draw';
import { readFile, writeFile, type CircuitFile } from '../model/file';
import { CELL_NAMES, PartLibrary } from '../model/library';
import { Bench } from './bench';
import { EXERCISES, type Exercise } from './exercises';
import { EXAMPLES, type Example } from './examples';
import { Shelf, unique, type Entry, type Opened } from './shelf';
import type { Verdict } from './check';

export type PanelId = 'details' | 'table' | 'exercises';

interface Session {
  bench: Bench | null;
  problem: string | null;
  saved: readonly Entry[];
  solved: readonly string[];
  keeping: 'new' | 'waiting' | 'kept' | 'failed';
  /** The name under which the open circuit lies on the shelf. */
  origin: string | null;
  panel: PanelId;
  /** What to say about the open circuit. */
  about: string | null;
  verdict: Verdict | null;
  /** Hints shown so far. */
  hints: number;
}

export const useSession = create<Session>(() => ({
  bench: null,
  problem: null,
  saved: [],
  solved: [],
  keeping: 'new',
  origin: null,
  panel: 'details',
  about: null,
  verdict: null,
  hints: 0,
}));

const set = useSession.setState;
const shelf = new Shelf({ get: () => api.get<unknown>('/lab'), put: (value) => api.put<void>('/lab', value) });
const DELAY = 500;

let starting: Promise<void> | null = null;

/** Gets the gates from the server and prepares an empty bench. The bench then lives on while other views are open. */
export function start(): Promise<void> {
  starting ??= (async () => {
    try {
      const kept = shelf.load().catch(() => null);
      const bench = new Bench(new PartLibrary(await Promise.all(CELL_NAMES.map((name) => cells.cell(name)))));
      bench.open({ name: 'Untitled', circuit: EMPTY });
      bench.subscribe(watch);
      document.addEventListener('visibilitychange', () => void flush());
      window.addEventListener('beforeunload', (event) => {
        if (timer !== 0 || saving > 0) {
          // The browser asks before it leaves, and that is time enough to save.
          event.preventDefault();
          void flush();
        }
      });
      const contents = await kept;
      set({ bench, problem: null, ...(contents && { saved: contents.circuits, solved: contents.solved }) });
      if (contents) {
        await resume(contents.open);
      } else {
        toast({ text: 'Your saved circuits could not be read. New ones may not be kept.', level: 'warning' });
      }
    } catch (error) {
      starting = null;
      set({ problem: error instanceof Error ? error.message : String(error) });
    }
  })();
  return starting;
}

/** After a reload the learner goes on where he was. */
async function resume(open: Opened | null): Promise<void> {
  if (!open) {
    return;
  }
  if ('saved' in open) {
    const entry = useSession.getState().saved.find((other) => other.name === open.saved);
    await (entry && openSaved(entry));
  } else if ('example' in open) {
    const example = EXAMPLES.find((other) => other.id === open.example);
    await (example && openExample(example));
  } else {
    const exercise = EXERCISES.find((other) => other.id === open.exercise);
    await (exercise && openExercise(exercise, true));
  }
}

// -- Keeping ------------------------------------------------------------------------------------------------------------

let timer = 0;
/** Saves that are on their way to the server. */
let saving = 0;
let seen = { changes: 0, circuit: EMPTY };

/** Saves a moment after the last change. A mere look at an example, with a few flipped switches, is not worth a file. */
function watch(): void {
  const { bench, origin } = useSession.getState();
  if (!bench || bench.changes === seen.changes) {
    return;
  }
  const edited = bench.circuit !== seen.circuit;
  if (edited) {
    set({ verdict: null });
  }
  seen = { changes: bench.changes, circuit: bench.circuit };
  if (edited || origin !== null) {
    set({ keeping: 'waiting' });
    clearTimeout(timer);
    timer = window.setTimeout(() => void keep(), DELAY);
  }
}

const current = (bench: Bench): CircuitFile => ({ ...bench.file, circuit: bench.packed() });

async function keep(): Promise<void> {
  clearTimeout(timer);
  timer = 0;
  const { bench, origin, saved } = useSession.getState();
  if (!bench || (origin === null && bench.circuit.parts.length === 0)) {
    return;
  }
  const others = saved.map((entry) => entry.name).filter((name) => name !== origin);
  const name = unique(bench.file.name, others);
  if (name !== bench.file.name) {
    bench.file = { ...bench.file, name };
  }
  const file = current(bench);
  set({ origin: name });
  saving++;
  try {
    const contents = await shelf.keep(file, origin);
    set({ saved: contents.circuits, solved: contents.solved });
    if (timer === 0) {
      set({ keeping: 'kept' });
    }
  } catch {
    set({ keeping: 'failed', origin });
  } finally {
    saving--;
  }
}

/** Finishes a waiting save before another circuit is opened. */
async function flush(): Promise<void> {
  if (timer !== 0) {
    await keep();
  }
}

export const tryAgain = (): void => void keep();

// -- Opening ------------------------------------------------------------------------------------------------------------

/** Counts opened circuits, so that the view shows each new one as a whole. */
export const useOpened = create<{ count: number }>(() => ({ count: 0 }));

/** @param mark How a reload finds it again. */
async function open(file: CircuitFile, more: Partial<Session>, mark: Opened | null): Promise<void> {
  const { bench } = useSession.getState();
  if (!bench) {
    return;
  }
  await flush();
  seen = { changes: 0, circuit: file.circuit };
  set({ origin: null, keeping: 'new', about: null, verdict: null, hints: 0, panel: 'details', ...more });
  bench.open(file);
  // Only a convenience: without it the bench is empty after a reload, and everything else still works.
  void shelf.mark(mark).catch(() => undefined);
  useOpened.setState((state) => ({ count: state.count + 1 }));
}

const drawn = (bench: Bench, sketch: Sketch): CircuitFile['circuit'] => draw(bench.library, sketch);

export const openEmpty = (): Promise<void> => open({ name: 'Untitled', circuit: EMPTY }, {}, null);

export async function openExample(example: Example): Promise<void> {
  const { bench } = useSession.getState();
  if (bench) {
    await open({ name: example.title, circuit: drawn(bench, example.sketch) }, { about: example.about }, { example: example.id });
  }
}

/** Goes on with the learner's own try if there is one. */
export async function openExercise(exercise: Exercise, afresh = false): Promise<void> {
  const { bench, saved } = useSession.getState();
  if (!bench) {
    return;
  }
  await flush();
  const own = afresh ? undefined : saved.find((entry) => (entry.file as { exercise?: unknown }).exercise === exercise.id);
  if (own) {
    await openSaved(own);
    return;
  }
  await open({ name: exercise.title, exercise: exercise.id, circuit: drawn(bench, exercise.start) }, { panel: 'exercises' }, { exercise: exercise.id });
}

export async function openSaved(entry: Entry): Promise<void> {
  await flush();
  const { bench, saved } = useSession.getState();
  const latest = saved.find((other) => other.name === entry.name) ?? entry;
  if (!bench) {
    return;
  }
  try {
    const { file, dropped } = readFile(latest.file, bench.library);
    const exercise = EXERCISES.find((other) => other.id === file.exercise);
    await open(file, { origin: latest.name, keeping: 'kept', about: EXAMPLES.find((example) => example.title === file.name)?.about ?? null, panel: exercise ? 'exercises' : 'details' }, { saved: latest.name });
    if (dropped > 0) {
      toast({ text: `${dropped} parts are unknown here and were left out.`, level: 'warning' });
    }
  } catch (error) {
    toast({ text: error instanceof Error ? error.message : String(error), level: 'error' });
  }
}

export async function openText(text: string): Promise<void> {
  const { bench } = useSession.getState();
  if (!bench) {
    return;
  }
  try {
    const { file, dropped } = readFile(JSON.parse(text) as unknown, bench.library);
    await open(file, { panel: file.exercise ? 'exercises' : 'details' }, null);
    await keep();
    toast(dropped > 0 ? { text: `${file.name} is open. ${dropped} parts are unknown here and were left out.`, level: 'warning' } : `${file.name} is open and saved.`);
  } catch (error) {
    toast({ text: error instanceof SyntaxError ? 'This file is not a circuit from the lab.' : (error as Error).message, level: 'error' });
  }
}

export function exportText(): { name: string; text: string } | null {
  const { bench } = useSession.getState();
  return bench && { name: `${bench.file.name}.json`, text: writeFile(current(bench)) };
}

export async function removeSaved(name: string): Promise<void> {
  const { origin } = useSession.getState();
  try {
    const contents = await shelf.remove(name);
    set({ saved: contents.circuits, ...(origin === name && { origin: null, keeping: 'new' }) });
  } catch {
    toast({ text: `${name} could not be deleted. Is the server running?`, level: 'error' });
  }
}

/** Goes on with a copy; the original stays as it is. */
export async function saveCopy(): Promise<void> {
  const { bench, saved } = useSession.getState();
  if (bench) {
    await flush();
    bench.file = { ...bench.file, name: unique(bench.file.name, [...saved.map((entry) => entry.name), bench.file.name]) };
    set({ origin: null });
    await keep();
    toast(`You are now working on ${bench.file.name}.`);
  }
}

export async function markSolved(exercise: string): Promise<void> {
  if (!useSession.getState().solved.includes(exercise)) {
    set((state) => ({ solved: [...state.solved, exercise] }));
    await shelf.solve(exercise).catch(() => undefined);
  }
}
