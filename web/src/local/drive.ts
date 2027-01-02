import { ENTRY, sectorsIn } from './keep';

/** Drive C as a version of the page brought it, packed. Sectors mean something only together with the drive that they belong to. */
export interface Base {
  version: string;
  disk: Uint8Array;
}

/** A drive whose files did not fit onto the one of a new version. */
export interface Aside extends Base {
  at: string;
  written: Uint8Array;
}

/** What the browser keeps of drive C. Each call is one step: all of it happens, or nothing. */
export interface DriveStore {
  read(): Promise<{ base: Base | null; written: Uint8Array }>;
  /** @param base Given: this drive takes the place of the one before, and all its sectors are forgotten. */
  write(sectors: ReadonlyMap<number, Uint8Array>, base?: Base): Promise<void>;
  /** Moves the drive and its sectors out of the way. */
  setAside(aside: Aside): Promise<void>;
}

const reason = (error: unknown): string => (error instanceof Error ? error.message : String(error));

export const bySector = (written: Uint8Array): Map<number, Uint8Array> => new Map(sectorsIn(written).map(({ sector, bytes }) => [sector, bytes]));

/** The whole drive as one file, as the server keeps it. */
export function wholeDrive(disk: Uint8Array, written: Uint8Array): Uint8Array<ArrayBuffer> {
  const whole = new Uint8Array(disk);
  bySector(written).forEach((bytes, sector) => whole.set(bytes.subarray(4), sector * (ENTRY - 4)));
  return whole;
}

export interface Opened {
  /** What the machine puts onto the drive of this version. */
  written: Uint8Array;
  /** Nobody else saves, and what is kept is understood. Otherwise nothing is ever written. */
  saves: boolean;
  /** Nothing is kept that belongs to this version, so the first save brings the drive, too. */
  fresh: boolean;
  /** What the visitor must know as long as the page is open. */
  problem: string | null;
}

/**
 * What the visitor had written to drive C. When the system is a new one since then, their files move onto its drive.
 * @param owner False: another tab saves. This one reads, and writes nothing.
 * @param isCurrent False: the drive has another system on it although it was kept with this version, because a moment from before was loaded.
 * @param renew Moves the files; throws when that does not work.
 */
export async function openDrive(store: DriveStore, now: Base, owner: boolean, isCurrent: (written: Uint8Array) => boolean, renew: (before: Base, written: Uint8Array) => Promise<Uint8Array>): Promise<Opened> {
  let kept: { base: Base | null; written: Uint8Array };
  try {
    kept = await store.read();
  } catch (error) {
    // Perhaps the files are still there and only cannot be read today. So nothing may be written over them.
    return { written: new Uint8Array(), saves: false, fresh: false, problem: `This browser cannot read what it has kept: ${reason(error)}. Files of this visit are gone when you close the page.` };
  }
  const { base, written } = kept;
  if (!base || written.length === 0) {
    return { written: new Uint8Array(), saves: owner, fresh: true, problem: null };
  }
  try {
    if (base.version === now.version && isCurrent(written)) {
      return { written, saves: owner, fresh: false, problem: null };
    }
    const renewed = await renew(base, written);
    if (owner) {
      await store.write(bySector(renewed), now);
    }
    return { written: renewed, saves: owner, fresh: false, problem: null };
  } catch (error) {
    const why = `Your files could not move onto drive C of the new version: ${reason(error)}`;
    if (!owner) {
      return { written: new Uint8Array(), saves: false, fresh: false, problem: why };
    }
    try {
      await store.setAside({ ...base, written, at: new Date().toISOString() });
      return { written: new Uint8Array(), saves: true, fresh: true, problem: null };
    } catch {
      return { written: new Uint8Array(), saves: false, fresh: false, problem: `${why} They are still kept, so this visit saves nothing.` };
    }
  }
}

/** Saves sectors. One counts as saved only when the browser has said so; until then it is tried again. */
export class DriveSaver {
  private readonly pending = new Map<number, Uint8Array>();
  private busy = false;
  private failed = false;

  /** @param tell What does not work, or null when it works again. */
  constructor(
    private readonly store: DriveStore,
    private readonly now: Base,
    private fresh: boolean,
    private readonly tell: (problem: string | null) => void,
  ) {}

  add(written: Uint8Array): void {
    bySector(written).forEach((bytes, sector) => this.pending.set(sector, bytes));
  }

  /** All that waits goes in one step, so that no half of a file can stay. */
  async save(): Promise<void> {
    if (this.busy || this.pending.size === 0) {
      return;
    }
    this.busy = true;
    const batch = new Map(this.pending);
    try {
      await this.store.write(batch, this.fresh ? this.now : undefined);
      this.fresh = false;
      batch.forEach((bytes, sector) => {
        if (this.pending.get(sector) === bytes) {
          this.pending.delete(sector);
        }
      });
      if (this.failed) {
        this.failed = false;
        this.tell(null);
      }
    } catch (error) {
      this.failed = true;
      this.tell(`This browser does not save your files: ${reason(error)}. It is tried again. Until this line is gone, files of this visit are lost when you close the page.`);
    } finally {
      this.busy = false;
    }
  }
}
