import { describe, expect, it } from 'vitest';
import { bySector, DriveSaver, openDrive, wholeDrive, type Aside, type Base, type DriveStore } from './drive';
import { ENTRY } from './keep';

const entry = (sector: number, value: number): Uint8Array => {
  const bytes = new Uint8Array(ENTRY).fill(value);
  new DataView(bytes.buffer).setInt32(0, sector, true);
  return bytes;
};
const join = (...parts: Uint8Array[]): Uint8Array => new Uint8Array(parts.flatMap((part) => [...part]));
const base = (version: string): Base => ({ version, disk: new Uint8Array([1]) });

/** Keeps things in memory, and refuses when it is told to. */
class Shelf implements DriveStore {
  base: Base | null = null;
  sectors = new Map<number, Uint8Array>();
  asides: Aside[] = [];
  refuses = '';

  private step<T>(work: () => T): Promise<T> {
    return this.refuses ? Promise.reject(new Error(this.refuses)) : Promise.resolve(work());
  }

  read = (): ReturnType<DriveStore['read']> => this.step(() => ({ base: this.base, written: join(...this.sectors.values()) }));

  write = (sectors: ReadonlyMap<number, Uint8Array>, given?: Base): Promise<void> =>
    this.step(() => {
      if (given) {
        this.base = given;
        this.sectors.clear();
      }
      sectors.forEach((bytes, sector) => this.sectors.set(sector, bytes));
    });

  setAside = (aside: Aside): Promise<void> =>
    this.step(() => {
      this.asides.push(aside);
      this.base = null;
      this.sectors.clear();
    });
}

const shelfWith = (version: string, ...sectors: [number, number][]): Shelf => {
  const shelf = new Shelf();
  shelf.base = base(version);
  sectors.forEach(([sector, value]) => shelf.sectors.set(sector, entry(sector, value)));
  return shelf;
};
const never = (): Promise<Uint8Array> => Promise.reject(new Error('The drive is full.'));

const yes = (): boolean => true;

describe('drive C from one visit to the next', () => {
  it('begins fresh, and the first save brings the drive with it', async () => {
    const shelf = new Shelf();
    const opened = await openDrive(shelf, base('1'), true, yes, never);
    expect(opened).toMatchObject({ saves: true, fresh: true, problem: null });
    const saver = new DriveSaver(shelf, base('1'), opened.fresh, () => undefined);
    saver.add(join(entry(5, 1), entry(6, 1)));
    await saver.save();
    expect([shelf.base?.version, shelf.sectors.size]).toEqual(['1', 2]);
    expect((await openDrive(shelf, base('1'), true, yes, never)).written).toHaveLength(2 * ENTRY);
  });

  it('tries again what the browser did not take, and says so until it has', async () => {
    const shelf = shelfWith('1', [5, 1]);
    const told: (string | null)[] = [];
    const saver = new DriveSaver(shelf, base('1'), false, (problem) => told.push(problem));
    shelf.refuses = 'The disk is full';
    saver.add(join(entry(5, 2), entry(7, 2)));
    await saver.save();
    saver.add(entry(7, 3));
    await saver.save();
    expect(told.every((problem) => problem?.includes('The disk is full'))).toBe(true);
    expect(shelf.sectors.get(5)![10]).toBe(1);
    shelf.refuses = '';
    await saver.save();
    expect([told.at(-1), shelf.sectors.get(5)![10], shelf.sectors.get(7)![10]]).toEqual([null, 2, 3]);
  });

  it('does not lose what is written while a save is under way', async () => {
    const shelf = shelfWith('1');
    const saver = new DriveSaver(shelf, base('1'), false, () => undefined);
    saver.add(entry(5, 1));
    const first = saver.save();
    saver.add(entry(5, 2));
    await first;
    await saver.save();
    expect(shelf.sectors.get(5)![10]).toBe(2);
  });

  it('moves the files to a new version, in one step', async () => {
    const shelf = shelfWith('1', [5, 1], [9, 1]);
    const opened = await openDrive(shelf, base('2'), true, yes, () => Promise.resolve(entry(30, 7)));
    expect([opened.saves, opened.fresh, opened.written.length]).toEqual([true, false, ENTRY]);
    expect([shelf.base?.version, [...shelf.sectors.keys()]]).toEqual(['2', [30]]);
  });

  it('moves them, too, when a moment has brought an old system back', async () => {
    const shelf = shelfWith('2', [5, 1]);
    const opened = await openDrive(shelf, base('2'), true, () => false, () => Promise.resolve(entry(30, 7)));
    expect([opened.saves, opened.written.length, [...shelf.sectors.keys()]]).toEqual([true, ENTRY, [30]]);
  });

  it('sets a drive aside whose files do not fit, so that no save can touch it', async () => {
    const shelf = shelfWith('1', [5, 1]);
    const opened = await openDrive(shelf, base('2'), true, yes, never);
    expect(opened).toMatchObject({ saves: true, fresh: true });
    const saver = new DriveSaver(shelf, base('2'), opened.fresh, () => undefined);
    saver.add(entry(1, 4));
    await saver.save();
    expect(shelf.asides).toHaveLength(1);
    expect([shelf.asides[0]!.version, bySector(shelf.asides[0]!.written).get(5)![10]]).toEqual(['1', 1]);
  });

  it('writes nothing in a second tab, and nothing over what it cannot read', async () => {
    const shelf = shelfWith('1', [5, 1]);
    expect(await openDrive(shelf, base('1'), false, yes, never)).toMatchObject({ saves: false });
    expect(await openDrive(shelf, base('2'), false, yes, () => Promise.resolve(entry(30, 7)))).toMatchObject({ saves: false });
    expect(await openDrive(shelf, base('2'), false, yes, never)).toMatchObject({ saves: false });
    expect([shelf.base?.version, [...shelf.sectors.keys()], shelf.asides.length]).toEqual(['1', [5], 0]);
    shelf.refuses = 'No access';
    expect(await openDrive(shelf, base('1'), true, yes, never)).toMatchObject({ saves: false, problem: expect.stringContaining('No access') as string });
  });

  it('puts a whole drive together', () => {
    const whole = wholeDrive(new Uint8Array(3 * (ENTRY - 4)), entry(1, 9));
    expect([whole[0], whole[ENTRY - 4], whole[2 * (ENTRY - 4) - 1], whole[2 * (ENTRY - 4)]]).toEqual([0, 9, 9, 0]);
  });
});
