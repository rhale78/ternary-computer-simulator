import type { FileEntry, FileForm } from '../../net/protocol';

/** TernDOS allows no other characters in a name, and no longer names. See docs/spec/04-os.md. */
const FORBIDDEN = /[^A-Za-z0-9_.~!#$%&()@^{}-]/;
const LONGEST = 16;
const BINARY = /\.(EXE|BIN|DAT|BMP|PNG|WAV|SYM)$/i;

export const join = (folder: string, name: string): string => (folder.endsWith('\\') ? folder + name : `${folder}\\${name}`);

export function parentOf(path: string): string | null {
  const at = path.lastIndexOf('\\');
  return path.length <= 3 ? null : at === 2 ? path.slice(0, 3) : path.slice(0, at);
}

/** The folders on the way to this one, the drive first. */
export function crumbs(path: string): { name: string; path: string }[] {
  const parent = parentOf(path);
  return parent === null ? [{ name: path.slice(0, 2), path }] : [...crumbs(parent), { name: path.slice(path.lastIndexOf('\\') + 1), path }];
}

const has = (entries: readonly FileEntry[], name: string): FileEntry | undefined => entries.find((entry) => entry.name.toUpperCase() === name.toUpperCase());

export function nameProblem(name: string, entries: readonly FileEntry[]): string | null {
  if (name.trim() === '') {
    return 'Give it a name.';
  }
  if (FORBIDDEN.test(name)) {
    return 'A name has letters, digits, dots and signs such as _ and -, but no spaces or slashes.';
  }
  if (name.length > LONGEST) {
    return `TernDOS names have at most ${LONGEST} characters.`;
  }
  if (/^\.+$/.test(name)) {
    return 'This name has a meaning of its own.';
  }
  const there = has(entries, name);
  return there ? `${there.name} exists already.` : null;
}

/** A name from another computer, made fit for TernDOS. The ending stays, because it says what the file is. */
export function dosName(name: string): string {
  const clean = name.replace(new RegExp(FORBIDDEN, 'g'), '_') || 'FILE';
  const dot = clean.lastIndexOf('.');
  const end = dot > 0 ? clean.slice(dot).slice(0, LONGEST - 1) : '';
  return clean.slice(0, clean.length - end.length).slice(0, LONGEST - end.length) + end;
}

export function freeName(name: string, entries: readonly FileEntry[]): string {
  const dot = name.lastIndexOf('.');
  const [stem, end] = dot > 0 ? [name.slice(0, dot), name.slice(dot)] : [name, ''];
  let candidate = name;
  for (let i = 2; has(entries, candidate); i++) {
    candidate = `${stem.slice(0, LONGEST - end.length - String(i).length)}${i}${end}`;
  }
  return candidate;
}

/** What to type at the prompt to start this file, or null when it is not a program. */
export const commandFor = (entry: FileEntry): string | null =>
  entry.directory ? null : /\.EXE$/i.test(entry.name) ? entry.path.slice(0, -4) : /\.BAT$/i.test(entry.name) ? entry.path : null;

export const sortEntries = (entries: readonly FileEntry[]): FileEntry[] =>
  [...entries].sort((a, b) => Number(b.directory) - Number(a.directory) || a.name.localeCompare(b.name, 'en', { sensitivity: 'base' }));

export const sizeText = (entry: FileEntry): string =>
  entry.directory ? 'folder' : `${entry.size.toLocaleString('en')} ${entry.path.startsWith('C') ? 'trytes' : 'bytes'}`;

export const looksLikeText = (name: string): boolean => !BINARY.test(name);

const TRITS = /\.TRB$/i;

/** Drive C keeps the trytes that are in a .TRB file, not the file around them. Drive H is a real folder and keeps the file. */
export function storedAs(name: string, drive: 'C' | 'H', form?: FileForm): { name: string; form: FileForm | undefined } {
  const unpacked = drive === 'C' && TRITS.test(name) && (form === undefined || form === 'trits');
  return unpacked ? { name: name.replace(TRITS, '') || name, form: 'trits' } : { name, form };
}

/** The name on the real computer. A drive cannot always send a file as its name says; then it sends a .TRB file. */
export const keptAs = (name: string, form: string | null | undefined): string => (form === 'trits' && !TRITS.test(name) ? `${name}.TRB` : name);
