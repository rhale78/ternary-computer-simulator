import { describe, expect, it } from 'vitest';
import { commandFor, crumbs, dosName, freeName, join, keptAs, storedAs, looksLikeText, nameProblem, parentOf, sizeText, sortEntries } from './paths';

const entry = (name: string, directory = false) => ({ name, path: `H:\\${name}`, directory, size: 1, modified: '', readOnly: false });

describe('paths', () => {
  it('go up and down', () => {
    expect(join('H:\\', 'GAMES')).toBe('H:\\GAMES');
    expect(join('H:\\GAMES', 'A.C')).toBe('H:\\GAMES\\A.C');
    expect(parentOf('H:\\GAMES\\A.C')).toBe('H:\\GAMES');
    expect(parentOf('H:\\GAMES')).toBe('H:\\');
    expect(parentOf('H:\\')).toBeNull();
  });
  it('fall apart into links', () => {
    expect(crumbs('C:\\SAMPLES\\OLD')).toEqual([
      { name: 'C:', path: 'C:\\' },
      { name: 'SAMPLES', path: 'C:\\SAMPLES' },
      { name: 'OLD', path: 'C:\\SAMPLES\\OLD' },
    ]);
    expect(crumbs('C:\\')).toEqual([{ name: 'C:', path: 'C:\\' }]);
  });
});

describe('names', () => {
  it('are checked before the server sees them', () => {
    expect(nameProblem('', [])).toBe('Give it a name.');
    expect(nameProblem('A/B', [])).toBe('A name has letters, digits, dots and signs such as _ and -, but no spaces or slashes.');
    expect(nameProblem('ABCDEFGHIJKLM.TEXT', [])).toBe('TernDOS names have at most 16 characters.');
    expect(nameProblem('..', [])).toBe('This name has a meaning of its own.');
    expect(nameProblem('a.c', [entry('A.C')])).toBe('A.C exists already.');
    expect(nameProblem('NEW.C', [entry('A.C')])).toBeNull();
  });
  it('are made unique', () => {
    expect(freeName('NEW.TXT', [])).toBe('NEW.TXT');
    expect(freeName('NEW.TXT', [entry('new.txt'), entry('NEW2.TXT')])).toBe('NEW3.TXT');
    const long = 'ABCDEFGHIJKL.TXT';
    expect(freeName(long, [entry(long)])).toBe('ABCDEFGHIJK2.TXT');
    expect(nameProblem(freeName(long, [entry(long)]), [entry(long)])).toBeNull();
  });
});

it('turns names from elsewhere into names TernDOS can read', () => {
  expect(dosName('HELLO.C')).toBe('HELLO.C');
  expect(dosName('my holiday (1).txt')).toBe('my_holiday_(.txt');
  expect(dosName('Übung.c')).toBe('_bung.c');
  expect(dosName('')).toBe('FILE');
});

it('knows what can be started, and how', () => {
  expect(commandFor(entry('BUBBLE.EXE'))).toBe('H:\\BUBBLE');
  expect(commandFor(entry('ALL.BAT'))).toBe('H:\\ALL.BAT');
  expect(commandFor(entry('BUBBLE.C'))).toBeNull();
  expect(commandFor(entry('X.EXE', true))).toBeNull();
});

it('puts folders first and sorts names', () => {
  expect(sortEntries([entry('b.c'), entry('Z', true), entry('A.C')]).map((item) => item.name)).toEqual(['Z', 'A.C', 'b.c']);
});

it('tells sizes in the unit of the drive', () => {
  expect(sizeText({ ...entry('A'), size: 1234 })).toBe('1,234 bytes');
  expect(sizeText({ ...entry('A'), path: 'C:\\A', size: 1234 })).toBe('1,234 trytes');
  expect(sizeText(entry('A', true))).toBe('folder');
});

it('guesses which files are text', () => {
  expect(['A.C', 'readme.txt', 'X.BAT', 'NOTES'].map(looksLikeText)).toEqual([true, true, true, true]);
  expect(['A.EXE', 'P.BMP', 'X.WAV', 'D.DAT'].map(looksLikeText)).toEqual([false, false, false, false]);
});

it('unpacks a .TRB file on its way to drive C, and nowhere else', () => {
  expect(storedAs('A.DAT.TRB', 'C')).toEqual({ name: 'A.DAT', form: 'trits' });
  expect(storedAs('a.trb', 'C')).toEqual({ name: 'a', form: 'trits' });
  expect(storedAs('A.TRB', 'H')).toEqual({ name: 'A.TRB', form: undefined });
  expect(storedAs('A.TRB', 'C', 'bytes')).toEqual({ name: 'A.TRB', form: 'bytes' });
  expect(storedAs('A.DAT', 'C', 'trits')).toEqual({ name: 'A.DAT', form: 'trits' });
  expect(storedAs('A.TXT', 'C')).toEqual({ name: 'A.TXT', form: undefined });
  expect(storedAs('.TRB', 'C')).toEqual({ name: '.TRB', form: 'trits' });
});

it('names a .TRB file after what is in it', () => {
  expect(keptAs('A.DAT', 'trits')).toBe('A.DAT.TRB');
  expect(keptAs('A.trb', 'trits')).toBe('A.trb');
  expect(keptAs('A.DAT', 'bytes')).toBe('A.DAT');
  expect(keptAs('A.DAT', null)).toBe('A.DAT');
  expect(dosName(keptAs('LONGNAME1234.DAT', 'trits'))).toBe('LONGNAME1234.TRB');
});
