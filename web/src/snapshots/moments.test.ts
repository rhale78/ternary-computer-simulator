import { afterEach, describe, expect, it, vi } from 'vitest';
import type { OsBlock, SnapshotDto, Status } from '../net/protocol';
import { ApiError } from '../net/api';
import { backTo, freeName, graphicsOf, isGraphics, loadMoment, programOf, reasonOf, screenCells, screenInWords, sizeOf, sortMoments, suggestName, whenOf } from './moments';

const status = { powered: true, running: true, program: { pid: 1, name: 'KERNEL', path: '', console: 0 } } as Status;
const os = {
  ready: true,
  processes: [
    { pid: 3, name: 'COMMAND.EXE' },
    { pid: 7, name: 'QUEENS.EXE' },
  ],
  consoles: [
    { index: 0, foreground: 3, visible: false },
    { index: 1, foreground: 7, visible: true },
  ],
} as OsBlock;
const moment = (change: Partial<SnapshotDto>): SnapshotDto => ({ id: 1, name: 'a', created: '2026-12-24T09:00:00Z', size: 1000, preview: '', automatic: false, ...change });
const at = (hour: number, minute: number, day = 24): Date => new Date(2026, 11, day, hour, minute);

describe('the suggested name', () => {
  it('is the program on the visible console and the time', () => {
    expect(suggestName(status, os, [], at(4, 5), 'en-GB')).toBe('QUEENS, 04:05');
  });
  it('is the program that has the processor when the system says nothing', () => {
    expect(programOf(status, null)).toBe('KERNEL');
    expect(programOf(status, { ...os, ready: false })).toBe('KERNEL');
    expect(programOf({ ...status, program: null }, null)).toBe('Starting up');
    expect(programOf(null, null)).toBe('Starting up');
  });
  it('is new, so that two moments of one minute can be told apart', () => {
    expect(freeName('QUEENS, 04:05', ['QUEENS, 04:05', 'QUEENS, 04:05 (2)'])).toBe('QUEENS, 04:05 (3)');
    expect(suggestName(status, os, [moment({ name: 'QUEENS, 04:05' })], at(4, 5), 'en-GB')).toBe('QUEENS, 04:05 (2)');
  });
});

describe('date and size', () => {
  it('says today, yesterday, or the date', () => {
    expect(whenOf(at(4, 5).toISOString(), at(23, 0), 'en-GB')).toBe('Today, 04:05');
    expect(whenOf(at(23, 59, 23).toISOString(), at(0, 1), 'en-GB')).toBe('Yesterday, 23:59');
    expect(whenOf(at(14, 30, 2).toISOString(), at(4, 0), 'en-GB')).toBe('2 December 2026, 14:30');
  });
  it('is a round number', () => {
    expect(sizeOf(500)).toBe('1 KB');
    expect(sizeOf(834_539)).toBe('835 KB');
    expect(sizeOf(1_260_000)).toBe('1.3 MB');
  });
});

describe('the picture of the screen', () => {
  it('has the place and the code of every character that is not a space', () => {
    expect(screenCells('A b\n\n  é\n')).toEqual([
      { column: 0, row: 0, code: 65 },
      { column: 2, row: 0, code: 98 },
      { column: 2, row: 2, code: 233 },
    ]);
  });
  it('stays inside 80 by 25', () => {
    expect(screenCells(`${'x'.repeat(90)}\n${'\n'.repeat(24)}y`)).toHaveLength(80);
  });
  it('is told in words by its last lines, for those who cannot see it', () => {
    expect(screenInWords('TernDOS 1.0\n\nC:\\>DIR\n  HELLO    C\n\n')).toBe('On the screen, last lines: C:\\>DIR; HELLO C');
    expect(screenInWords('\n\n')).toBe('The screen was empty');
    expect(screenInWords('(graphics)')).toBe('Graphics were on the screen');
    expect(screenInWords('(graphics)\ndata:image/png;base64,AAAA')).toBe('Graphics were on the screen');
    expect(graphicsOf('(graphics)\ndata:image/png;base64,AAAA')).toBe('data:image/png;base64,AAAA');
    // Moments from before the server made pictures, and a text screen that says the same.
    expect(graphicsOf('(graphics)')).toBeNull();
    expect(isGraphics('(graphics) are fun\n')).toBe(false);
    expect(graphicsOf('data:image/png;base64,AAAA\n')).toBeNull();
  });
});

it('puts the automatic moment first and then the newest', () => {
  expect(sortMoments([moment({ id: 1 }), moment({ id: 4 }), moment({ id: 3, automatic: true })]).map(({ id }) => id)).toEqual([3, 4, 1]);
});

it('says in plain words why something did not work', () => {
  expect(reasonOf(new ApiError(404, 'This snapshot does not exist any more.'))).toBe('This moment does not exist any more.');
  expect(reasonOf(new ApiError(409, 'The system is still being prepared.'))).toBe('The system is still being prepared.');
  expect(reasonOf(new TypeError('Failed to fetch'))).toBe('The simulator does not answer.');
});

describe('loading', () => {
  const calls: { method: string; url: string; body: unknown }[] = [];
  const answer = (value: unknown, code = 200): void => {
    vi.stubGlobal('fetch', (url: string, init: RequestInit) => {
      calls.push({ method: init.method ?? '', url, body: init.body ? JSON.parse(init.body as string) : undefined });
      return Promise.resolve(new Response(code === 204 ? null : JSON.stringify(value), { status: code }));
    });
  };
  afterEach(() => {
    calls.length = 0;
    vi.unstubAllGlobals();
  });

  it('keeps the present moment, stands still, and knows the way back', async () => {
    const kept = moment({ id: 9, automatic: true });
    answer(kept);
    expect(await loadMoment(moment({ id: 5, name: 'Queens' }), { ...status, running: true })).toEqual({ moment: kept, ran: true });
    expect(calls).toEqual([{ method: 'POST', url: '/api/snapshots/5/load', body: { keep: 'Before loading "Queens"', run: false } }]);
  });
  it('has nothing to keep when the computer is off', async () => {
    answer(null, 204);
    expect(await loadMoment(moment({ id: 5 }), { ...status, powered: false })).toBeNull();
    expect(calls[0].body).toEqual({ run: false });
  });
  it('goes back to a machine that runs when it ran before, and keeps that moment too', async () => {
    answer(moment({ id: 10, automatic: true }));
    const kept = moment({ id: 9, automatic: true });
    await backTo({ moment: kept, ran: true }, status);
    await backTo({ moment: kept, ran: false }, status);
    await backTo({ moment: kept, ran: true }, { ...status, powered: false });
    await loadMoment(kept, status);
    expect(calls.map(({ body }) => body)).toEqual([
      { keep: 'Before going back', run: true },
      { keep: 'Before going back', run: false },
      { run: true },
      { keep: 'Before going back', run: false },
    ]);
  });
  it('passes on the reason of the server', async () => {
    answer({ error: 'This snapshot does not exist any more.' }, 404);
    await expect(loadMoment(moment({}), status)).rejects.toThrow('This snapshot does not exist any more.');
  });
});
