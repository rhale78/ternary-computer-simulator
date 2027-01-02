import type { SnapshotDto } from '../net/protocol';
import type { Keep } from './keep';

/** What the machine can do with moments: Program.cs of TernarySim.Web. */
export interface MomentMachine {
  /** The length of the text on the screen in four bytes, that text, and the packed computer. */
  takeMoment(): Promise<Uint8Array>;
  loadMoment(moment: Uint8Array, run: boolean): Promise<void>;
}

const LIST = 'moments';
const dataOf = (id: number): string => `moment/${id}`;
const MOST_NAME = 60;
/** So many ways back stay, as on the server. */
const MOST_AUTOMATIC = 3;

export class Refused extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

const gone = (): Refused => new Refused(404, 'This snapshot does not exist any more.');

export function screenOf(moment: Uint8Array): string {
  const length = new DataView(moment.buffer, moment.byteOffset, 4).getInt32(0, true);
  return new TextDecoder().decode(moment.subarray(4, 4 + length));
}

async function save(name: string, automatic: boolean, machine: MomentMachine, keep: Keep): Promise<SnapshotDto> {
  const moment = await machine.takeMoment();
  const list = await listed(keep);
  const id = Math.max(0, ...list.map((one) => one.id)) + 1;
  const made: SnapshotDto = { id, name: name.slice(0, MOST_NAME), created: new Date().toISOString(), size: moment.length, preview: screenOf(moment), automatic };
  await keep.put(dataOf(id), moment);
  await keep.put(LIST, [...list, made]);
  return made;
}

const listed = async (keep: Keep): Promise<SnapshotDto[]> => ((await keep.get(LIST)) ?? []) as SnapshotDto[];

async function drop(ids: readonly number[], keep: Keep): Promise<void> {
  await keep.put(LIST, (await listed(keep)).filter(({ id }) => !ids.includes(id)));
  await Promise.all(ids.map((id) => keep.put(dataOf(id), undefined)));
}

/** The requests below /snapshots, as SnapshotApi of the server answers them. */
export async function answerMoments(method: string, path: string, body: string, machine: MomentMachine, keep: Keep): Promise<unknown> {
  const given = (body ? JSON.parse(body) : {}) as { name?: string; keep?: string; run?: boolean };
  const list = await listed(keep);
  if (path === '/snapshots') {
    return method === 'GET' ? list : save(given.name?.trim() || 'Snapshot', false, machine, keep);
  }
  const id = Number(path.split('/')[2]);
  const found = list.find((one) => one.id === id);
  if (!found) {
    throw gone();
  }
  if (path.endsWith('/load')) {
    const moment = (await keep.get(dataOf(id))) as Uint8Array | undefined;
    if (!moment) {
      throw gone();
    }
    // Safely kept before anything changes, because this is the only way back.
    const way = given.keep ? await save(given.keep, true, machine, keep) : null;
    try {
      await machine.loadMoment(moment, given.run ?? true);
    } catch (error) {
      if (way) {
        await drop([way.id], keep);
      }
      throw new Refused(409, error instanceof Error ? error.message : String(error));
    }
    const old = (await listed(keep)).filter((one) => one.automatic).slice(0, -MOST_AUTOMATIC);
    await drop(old.map((one) => one.id), keep);
    return way;
  }
  if (method === 'PUT') {
    const name = given.name?.trim();
    if (!name) {
      throw new Refused(400, 'A snapshot needs a name.');
    }
    // A name of its own makes an automatic one the user's.
    const renamed = { ...found, name: name.slice(0, MOST_NAME), automatic: false };
    await keep.put(LIST, list.map((one) => (one.id === id ? renamed : one)));
    return renamed;
  }
  await drop([id], keep);
  return null;
}
