import type { Aside, Base, DriveStore } from './drive';

/** What stays in this browser from one visit to the next: values under names, and the sectors of drive C that have changed. */
export interface Keep {
  get(key: string): Promise<unknown>;
  put(key: string, value: unknown): Promise<void>;
}

const NAME = 'ternarysim';
const VALUES = 'values';
const SECTORS = 'sectors';

const finished = <T>(request: IDBRequest<T>): Promise<T> =>
  new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error('The browser has kept nothing.'));
  });

const done = (work: IDBTransaction): Promise<void> =>
  new Promise((resolve, reject) => {
    work.oncomplete = () => resolve();
    work.onerror = () => reject(work.error ?? new Error('The browser did not keep it.'));
    work.onabort = () => reject(work.error ?? new Error('The browser did not keep it.'));
  });

let opened: Promise<IDBDatabase> | null = null;

function database(): Promise<IDBDatabase> {
  opened ??= new Promise((resolve, reject) => {
    const request = indexedDB.open(NAME, 1);
    request.onupgradeneeded = () => {
      request.result.createObjectStore(VALUES);
      request.result.createObjectStore(SECTORS);
    };
    request.onsuccess = () => {
      // A later version of the page may need the database in another form. An old tab must not stand in its way.
      request.result.onversionchange = () => request.result.close();
      resolve(request.result);
    };
    request.onerror = () => reject(request.error ?? new Error('This browser keeps nothing.'));
  });
  return opened;
}

export const browserKeep: Keep = {
  get: async (key) => finished((await database()).transaction(VALUES).objectStore(VALUES).get(key)),
  put: async (key, value) => {
    const work = (await database()).transaction(VALUES, 'readwrite');
    work.objectStore(VALUES).put(value, key);
    await done(work);
  },
};

/** Bytes of one entry: the number of the sector, then 729 trytes. The machine writes and reads it, see BufferedDisk.TakeWritten. */
export const ENTRY = 4 + 2 * 729;

/** @returns For each entry its sector. */
export function sectorsIn(written: Uint8Array): { sector: number; bytes: Uint8Array }[] {
  const view = new DataView(written.buffer, written.byteOffset, written.byteLength);
  return Array.from({ length: Math.floor(written.length / ENTRY) }, (_, i) => ({ sector: view.getInt32(i * ENTRY, true), bytes: written.slice(i * ENTRY, (i + 1) * ENTRY) }));
}

const BASE = 'drive';
const ASIDE = 'aside';

function together(entries: readonly Uint8Array[]): Uint8Array {
  const all = new Uint8Array(entries.length * ENTRY);
  entries.forEach((entry, i) => all.set(entry, i * ENTRY));
  return all;
}

/** Drive C in the database. Every step is one transaction over both stores. */
export const browserDrive: DriveStore = {
  read: async () => {
    const work = (await database()).transaction([VALUES, SECTORS]);
    const base = finished<unknown>(work.objectStore(VALUES).get(BASE));
    const entries = finished<unknown[]>(work.objectStore(SECTORS).getAll());
    const [kept, sectors] = await Promise.all([base, entries]);
    if (!sectors.every((entry): entry is Uint8Array => entry instanceof Uint8Array && entry.length === ENTRY) || (kept !== undefined && !isBase(kept))) {
      throw new Error('it was written by another version of this page');
    }
    return { base: kept ?? null, written: together(sectors) };
  },
  write: async (sectors, base) => {
    const work = (await database()).transaction([VALUES, SECTORS], 'readwrite');
    const over = done(work);
    if (base) {
      work.objectStore(VALUES).put(base, BASE);
      work.objectStore(SECTORS).clear();
    }
    sectors.forEach((bytes, sector) => work.objectStore(SECTORS).put(bytes, sector));
    await over;
  },
  setAside: async (aside) => {
    const before = await asides();
    const work = (await database()).transaction([VALUES, SECTORS], 'readwrite');
    const over = done(work);
    work.objectStore(VALUES).put([...before, aside], ASIDE);
    work.objectStore(VALUES).delete(BASE);
    work.objectStore(SECTORS).clear();
    await over;
  },
};

const isBase = (value: unknown): value is Base => typeof value === 'object' && value !== null && 'version' in value && typeof value.version === 'string' && 'disk' in value && value.disk instanceof Uint8Array;

/** Drives that did not fit onto a new version. The visitor can take them home as a file. */
export const asides = async (): Promise<Aside[]> => ((await browserKeep.get(ASIDE)) ?? []) as Aside[];
export const forgetAsides = (): Promise<void> => browserKeep.put(ASIDE, []);
