import type { LayoutStore } from './planner';
import { LAYOUT_VERSION, type CellLayout } from './types';

const DATABASE = 'ternarysim.layouts';
const TABLE = 'layouts';

/** Keeps finished drawings in the browser, so a known design opens at once. Losing it only costs time. */
export class IndexedStore implements LayoutStore {
  private readonly database: Promise<IDBDatabase | null>;
  private readonly prefix: string;

  constructor(designHash: string) {
    this.prefix = `${LAYOUT_VERSION}:${designHash}:`;
    this.database = open().then((db) => {
      if (db) {
        this.dropOthers(db);
      }
      return db;
    });
  }

  async load(name: string): Promise<CellLayout | undefined> {
    const db = await this.database;
    if (!db) {
      return undefined;
    }
    return new Promise((resolve) => {
      const request = db.transaction(TABLE).objectStore(TABLE).get(this.prefix + name);
      request.onsuccess = () => resolve(request.result as CellLayout | undefined);
      request.onerror = () => resolve(undefined);
    });
  }

  async save(name: string, layout: CellLayout): Promise<void> {
    const db = await this.database;
    db?.transaction(TABLE, 'readwrite').objectStore(TABLE).put(layout, this.prefix + name);
  }

  private dropOthers(db: IDBDatabase): void {
    const table = db.transaction(TABLE, 'readwrite').objectStore(TABLE);
    const request = table.openKeyCursor();
    request.onsuccess = () => {
      const cursor = request.result;
      if (cursor) {
        if (!String(cursor.primaryKey).startsWith(this.prefix)) {
          table.delete(cursor.primaryKey);
        }
        cursor.continue();
      }
    };
  }
}

function open(): Promise<IDBDatabase | null> {
  return new Promise((resolve) => {
    try {
      const request = indexedDB.open(DATABASE, 1);
      request.onupgradeneeded = () => request.result.createObjectStore(TABLE);
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
}
