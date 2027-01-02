import { describe, expect, it } from 'vitest';
import { answer, toBase64, type Machine } from './answers';
import { ENTRY, sectorsIn, type Keep } from './keep';

function bench(): { asked: string[]; kept: Map<string, unknown>; ask: (url: string, init?: RequestInit) => Promise<Response> } {
  const asked: string[] = [];
  const kept = new Map<string, unknown>();
  const machine = {
    ask: (method, address, body) => {
      asked.push(`${method} ${address} ${body}`);
      return Promise.resolve(address === '/network' ? { status: 501, body: { error: 'Not here.' } } : method === 'GET' ? { status: 200, body: [1] } : { status: 204, body: null });
    },
    download: (path, form) => (path === 'C:\\A.EXE' ? Promise.resolve({ trits: form === 'trits', bytes: new Uint8Array([7, 8]).buffer }) : Promise.reject(new Error('There is no such file.'))),
  } as Machine;
  Object.assign(machine, {
    takeMoment: () => Promise.resolve(new Uint8Array([2, 0, 0, 0, 79, 107, 1, 2, 3])),
    loadMoment: (moment: Uint8Array, run: boolean) => {
      asked.push(`load ${moment.length} ${run}`);
      return asked.includes('broken') ? Promise.reject(new Error('It is damaged.')) : Promise.resolve();
    },
  });
  const keep: Keep = {
    get: (key) => Promise.resolve(kept.get(key)),
    put: (key, value) => {
      kept.set(key, value);
      return Promise.resolve();
    },
  };
  return { asked, kept, ask: (url, init) => answer(url, init, machine, keep) };
}

describe('a page without a server', () => {
  it('hands on what the machine can answer', async () => {
    const { ask, asked } = bench();
    expect(await (await ask('/api/cells?names=SUM')).json()).toEqual([1]);
    expect((await ask('/api/breakpoints', { method: 'PUT', body: '[]' })).status).toBe(204);
    const refused = await ask('/api/network');
    expect([refused.ok, refused.status, await refused.json()]).toEqual([false, 501, { error: 'Not here.' }]);
    expect(asked).toEqual(['GET /cells?names=SUM ', 'PUT /breakpoints []', 'GET /network ']);
  });

  it('keeps settings, circuits and progress itself', async () => {
    const { ask, asked } = bench();
    expect(await (await ask('/api/lab')).json()).toBeNull();
    expect(await (await ask('/api/progress')).json()).toEqual({});
    await ask('/api/lab', { method: 'PUT', body: '{"circuits":[]}' });
    await ask('/api/settings/map.A', { method: 'PUT', body: '3' });
    expect(await (await ask('/api/lab')).json()).toEqual({ circuits: [] });
    expect(await (await ask('/api/settings/map.A')).json()).toBe(3);
    expect(asked).toEqual([]);
  });

  it('sends files as text, and gives them back as bytes', async () => {
    const { ask, asked } = bench();
    await ask('/api/file?path=C%3A%5CB.BIN', { method: 'PUT', body: new Blob([new Uint8Array([0, 255, 16])]) });
    expect(asked).toEqual(['PUT /file?path=C%3A%5CB.BIN {"base64":"AP8Q"}']);
    const file = await ask('/api/file?path=C%3A%5CA.EXE&form=trits&download=1');
    expect([file.headers.get('X-File-Form'), [...new Uint8Array(await file.arrayBuffer())]]).toEqual(['trits', [7, 8]]);
    expect(await (await ask('/api/file?path=C%3A%5CNO&download=1')).json()).toEqual({ error: 'There is no such file.' });
    expect(atob(toBase64(new Uint8Array(100_000).fill(65))).length).toBe(100_000);
  });

  it('keeps only the newest reports, and sends none', async () => {
    const { ask, asked, kept } = bench();
    for (let i = 0; i < 60; i++) {
      await ask('/api/diagnostics', { method: 'POST', body: JSON.stringify({ kind: 'error', value: i }) });
    }
    const reports = kept.get('diagnostics') as { value: number }[];
    expect([reports.length, reports[0]!.value, asked.length]).toEqual([50, 10, 0]);
  });

  it('saves moments, goes back to them, and keeps the last three ways back', async () => {
    const { ask, asked, kept } = bench();
    const send = async (method: string, path: string, body?: object): Promise<unknown> => {
      const response = await ask(`/api/snapshots${path}`, { method, body: body && JSON.stringify(body) });
      return response.status === 204 ? 204 : response.json();
    };
    expect(await send('POST', '', { name: ' First ' })).toMatchObject({ id: 1, name: 'First', preview: 'Ok', size: 9, automatic: false });
    for (let i = 0; i < 5; i++) {
      expect(await send('POST', '/1/load', { keep: `Before ${i}`, run: false })).toMatchObject({ automatic: true, name: `Before ${i}` });
    }
    const list = (await send('GET', '')) as { name: string; id: number }[];
    expect(list.map(({ name }) => name)).toEqual(['First', 'Before 2', 'Before 3', 'Before 4']);
    expect([...kept.keys()].filter((key) => key.startsWith('moment/') && kept.get(key))).toHaveLength(4);
    expect(await send('PUT', `/${list[1]!.id}`, { name: 'Mine' })).toMatchObject({ name: 'Mine', automatic: false });
    expect(await send('DELETE', '/1')).toBe(204);
    expect(await send('POST', '/1/load', {})).toEqual({ error: 'This snapshot does not exist any more.' });
    asked.push('broken');
    expect(await send('POST', `/${list[1]!.id}/load`, { keep: 'x' })).toEqual({ error: 'It is damaged.' });
    expect((await send('GET', '')) as unknown[]).toHaveLength(3);
  });

  it('takes sectors apart', () => {
    const written = new Uint8Array(2 * ENTRY);
    new DataView(written.buffer).setInt32(0, 70_000, true);
    new DataView(written.buffer).setInt32(ENTRY, 3, true);
    written[2 * ENTRY - 1] = 9;
    expect(sectorsIn(written).map(({ sector, bytes }) => [sector, bytes.length, bytes[ENTRY - 1]])).toEqual([[70_000, ENTRY, 0], [3, ENTRY, 9]]);
  });
});
