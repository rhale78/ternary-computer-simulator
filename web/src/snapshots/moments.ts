import { programOnScreen } from '../app/moment';
import { api, ApiError } from '../net/api';
import type { OsBlock, SnapshotDto, Status } from '../net/protocol';
import { COLUMNS, ROWS } from '../screen/feed';

/** What the server writes instead of the text when the machine showed graphics. The next line is the picture. */
const GRAPHICS = '(graphics)';
const PICTURE = 'data:image/png;base64,';
const DAY = 86_400_000;

export function programOf(status: Status | null, os: OsBlock | null): string {
  return (status && programOnScreen(status, os)?.name.replace(/\.(exe|com)$/i, '')) || 'Starting up';
}

export function freeName(wanted: string, taken: readonly string[]): string {
  let name = wanted;
  for (let i = 2; taken.includes(name); i++) {
    name = `${wanted} (${i})`;
  }
  return name;
}

const timeOf = (date: Date, locale?: string): string => date.toLocaleTimeString(locale, { timeStyle: 'short' });

/** The program on the screen and the time, for example "QUEENS, 04:05". */
export function suggestName(status: Status | null, os: OsBlock | null, moments: readonly SnapshotDto[], now: Date, locale?: string): string {
  return freeName(
    `${programOf(status, os)}, ${timeOf(now, locale)}`,
    moments.map(({ name }) => name),
  );
}

export function whenOf(created: string, now: Date, locale?: string): string {
  const date = new Date(created);
  const midnight = (day: Date): number => new Date(day.getFullYear(), day.getMonth(), day.getDate()).getTime();
  // Rounded, because a day on which the clocks change has 23 or 25 hours.
  const days = Math.round((midnight(now) - midnight(date)) / DAY);
  const day = days === 0 ? 'Today' : days === 1 ? 'Yesterday' : date.toLocaleDateString(locale, { dateStyle: 'long' });
  return `${day}, ${timeOf(date, locale)}`;
}

export function sizeOf(bytes: number): string {
  return bytes < 999_500 ? `${Math.max(1, Math.round(bytes / 1000))} KB` : `${(bytes / 1_000_000).toFixed(1)} MB`;
}

/** A text screen has 25 lines, so its first line cannot be taken for this. */
export const isGraphics = (preview: string): boolean => preview === GRAPHICS || preview.startsWith(`${GRAPHICS}\n${PICTURE}`);

/** The address of the picture. Null for moments that were saved before there were pictures. */
export const graphicsOf = (preview: string): string | null => (isGraphics(preview) && preview !== GRAPHICS ? preview.slice(GRAPHICS.length + 1) : null);

/** Every character of a text screen that leaves a mark, with its place. */
export function screenCells(preview: string): { column: number; row: number; code: number }[] {
  return preview
    .split('\n')
    .slice(0, ROWS)
    .flatMap((line, row) => [...line].slice(0, COLUMNS).map((character, column) => ({ column, row, code: character.codePointAt(0) ?? 32 })))
    .filter(({ code }) => code !== 32);
}

/** The picture for those who cannot see it. The last lines say best what was going on. */
export function screenInWords(preview: string): string {
  if (isGraphics(preview)) {
    return 'Graphics were on the screen';
  }
  const lines = preview
    .split('\n')
    .map((line) => line.trim().replace(/\s+/g, ' '))
    .filter((line) => line !== '');
  return lines.length === 0 ? 'The screen was empty' : `On the screen, last lines: ${lines.slice(-2).join('; ')}`;
}

/** The way back comes first, then the newest. */
export function sortMoments(moments: readonly SnapshotDto[]): SnapshotDto[] {
  return [...moments].sort((a, b) => Number(b.automatic) - Number(a.automatic) || b.id - a.id);
}

export const listMoments = async (): Promise<SnapshotDto[]> => sortMoments(await api.get<SnapshotDto[]>('/snapshots'));
export const saveMoment = (name: string): Promise<SnapshotDto> => api.post('/snapshots', { name });
export const renameMoment = (moment: SnapshotDto, name: string): Promise<SnapshotDto> => api.put(`/snapshots/${moment.id}`, { name });
export const deleteMoment = (moment: SnapshotDto): Promise<void> => api.delete(`/snapshots/${moment.id}`);

/** The server speaks of snapshots, the dialog of moments. What is no answer of the server is a connection that failed. */
export function reasonOf(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return 'The simulator does not answer.';
  }
  return error.status === 404 ? 'This moment does not exist any more.' : error.message;
}

/** Where the machine was before another moment was loaded, and whether it ran. */
export interface WayBack {
  moment: SnapshotDto;
  ran: boolean;
}

/** The server saves the present moment first and answers with it. A computer that is off has none. */
async function replaceBy(moment: SnapshotDto, keep: string, run: boolean, status: Status | null): Promise<SnapshotDto | undefined> {
  return api.post(`/snapshots/${moment.id}/load`, status?.powered ? { keep, run } : { run });
}

/** Goes to a moment and stands still there. Null: there is no way back. */
export async function loadMoment(moment: SnapshotDto, status: Status | null): Promise<WayBack | null> {
  const kept = await replaceBy(moment, moment.automatic ? BEFORE_BACK : `Before loading "${moment.name}"`, false, status);
  return kept ? { moment: kept, ran: status?.running ?? false } : null;
}

const BEFORE_BACK = 'Before going back';

/** Where one was includes that the machine ran. */
export async function backTo({ moment, ran }: WayBack, status: Status | null): Promise<void> {
  await replaceBy(moment, BEFORE_BACK, ran, status);
}
