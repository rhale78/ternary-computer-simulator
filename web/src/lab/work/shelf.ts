import { packed, type CircuitFile } from '../model/file';

/** A saved circuit as it lies in the store. It is read with readFile when it is opened. */
export interface Entry {
  name: string;
  saved: string;
  file: unknown;
}

/** What lies on the bench: a saved circuit by its name, or an untouched example or exercise by its id. */
export type Opened = { saved: string } | { example: string } | { exercise: string };

export interface Contents {
  circuits: Entry[];
  solved: string[];
  /** What was open last, or null for an empty bench. */
  open: Opened | null;
}

export interface ShelfStore {
  get(): Promise<unknown>;
  put(value: unknown): Promise<void>;
}

export function readShelf(value: unknown): Contents {
  const { circuits, solved, open } = (typeof value === 'object' && value !== null ? value : {}) as { circuits?: unknown; solved?: unknown; open?: unknown };
  const last = typeof open === 'object' && open !== null ? Object.entries(open).find(([kind, name]) => ['saved', 'example', 'exercise'].includes(kind) && typeof name === 'string') : undefined;
  return {
    circuits: (Array.isArray(circuits) ? (circuits as Partial<Entry>[]) : []).filter((entry): entry is Entry => typeof entry?.name === 'string' && typeof entry.file === 'object' && entry.file !== null),
    solved: (Array.isArray(solved) ? (solved as unknown[]) : []).filter((id): id is string => typeof id === 'string'),
    open: last ? ({ [last[0]]: last[1] as string } as Opened) : null,
  };
}

/** The user's circuits. The store holds them all as one value, so each change reads it first and nothing gets lost. */
export class Shelf {
  private queue: Promise<unknown> = Promise.resolve();

  constructor(private readonly store: ShelfStore) {}

  async load(): Promise<Contents> {
    return readShelf(await this.store.get());
  }

  /** @param before The name it was saved under until now. */
  keep(file: CircuitFile, before: string | null): Promise<Contents> {
    return this.change((contents) => ({
      ...contents,
      circuits: [{ name: file.name, saved: new Date().toISOString(), file: packed(file) }, ...contents.circuits.filter((entry) => entry.name !== before && entry.name !== file.name)],
      open: { saved: file.name },
    }));
  }

  remove(name: string): Promise<Contents> {
    return this.change((contents) => ({
      ...contents,
      circuits: contents.circuits.filter((entry) => entry.name !== name),
      open: contents.open && 'saved' in contents.open && contents.open.saved === name ? null : contents.open,
    }));
  }

  /** Remembers what lies on the bench. */
  mark(open: Opened | null): Promise<Contents> {
    return this.change((contents) => ({ ...contents, open }));
  }

  solve(exercise: string): Promise<Contents> {
    return this.change((contents) => ({ ...contents, solved: [...new Set([...contents.solved, exercise])] }));
  }

  private change(edit: (contents: Contents) => Contents): Promise<Contents> {
    const run = async (): Promise<Contents> => {
      const next = edit(await this.load());
      await this.store.put({ version: 1, ...next });
      return next;
    };
    const result = this.queue.then(run, run);
    this.queue = result.catch(() => undefined);
    return result;
  }
}

export function unique(name: string, taken: readonly string[]): string {
  const stem = name.replace(/ \d+$/, '');
  let free = name;
  for (let i = 2; taken.includes(free); i++) {
    free = `${stem} ${i}`;
  }
  return free;
}
