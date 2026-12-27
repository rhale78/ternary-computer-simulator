import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const DAY = 86_400_000;
let stored: Map<string, string>;
let requests: string[];

async function open(signal = false) {
  vi.resetModules();
  vi.stubGlobal('localStorage', {
    getItem: (key: string) => stored.get(key) ?? null,
    setItem: (key: string, value: string) => void stored.set(key, value),
    removeItem: (key: string) => void stored.delete(key),
  });
  vi.stubGlobal('navigator', { globalPrivacyControl: signal });
  vi.stubGlobal('window', new EventTarget());
  vi.stubGlobal('innerWidth', 1600);
  vi.stubGlobal('innerHeight', 1000);
  vi.stubGlobal('devicePixelRatio', 1);
  vi.stubGlobal('document', { visibilityState: 'visible' });
  vi.stubGlobal('requestAnimationFrame', () => 0);
  vi.stubGlobal('cancelAnimationFrame', () => undefined);
  vi.stubGlobal('fetch', (url: string) => {
    requests.push(url);
    return Promise.resolve(new Response(null, { status: 204 }));
  });
  return await import('./consent');
}

beforeEach(() => {
  vi.useFakeTimers({ now: new Date('2026-06-01T00:00:00Z') });
  stored = new Map();
  requests = [];
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('consent', () => {
  it('asks on the first visit and does nothing before the answer', async () => {
    const { startConsent, useConsent } = await open();
    startConsent();
    window.dispatchEvent(new Event('error'));
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(useConsent.getState().asking).toBe(true);
    expect(requests).toEqual([]);
    expect(stored.size).toBe(0);
  });

  it('sends nothing after Reject and keeps only the record', async () => {
    const { startConsent, decide, useConsent } = await open();
    startConsent();
    decide(false);
    window.dispatchEvent(new Event('error'));
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(useConsent.getState().asking).toBe(false);
    expect(requests).toEqual([]);
    expect([...stored.keys()]).toEqual(['ternarysim.consent']);
    expect(JSON.parse(stored.get('ternarysim.consent') ?? '')).toEqual({
      version: 1,
      decidedAt: '2026-06-01T00:00:00.000Z',
      categories: { diagnostics: false, advertising: false },
    });
  });

  it('sends diagnostics after Accept, but never turns on advertising', async () => {
    const { startConsent, decide, allows } = await open();
    startConsent();
    decide(true);
    await vi.advanceTimersByTimeAsync(1000);
    expect(requests).toEqual(['/api/diagnostics']);
    expect(allows('diagnostics')).toBe(true);
    expect(allows('advertising')).toBe(false);
  });

  it('stops at once when the user changes their mind', async () => {
    const { startConsent, decide } = await open();
    startConsent();
    decide(true);
    decide(false);
    requests = [];
    window.dispatchEvent(new Event('error'));
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(requests).toEqual([]);
  });

  it('counts the privacy signal as Reject, even against an earlier Accept', async () => {
    stored.set('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: '2026-05-01T00:00:00Z', categories: { diagnostics: true, advertising: false } }));
    const { startConsent, allows, decide, useConsent } = await open(true);
    startConsent();
    decide(true);
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(useConsent.getState().signal).toBe(true);
    expect(allows('diagnostics')).toBe(false);
    expect(requests).toEqual([]);
  });

  it.each([
    ['is a year old', 1, 365],
    ['belongs to another version', 0, 1],
  ])('asks again when the record %s', async (_, version, age) => {
    stored.set('ternarysim.consent', JSON.stringify({ version, decidedAt: new Date(Date.now() - age * DAY).toISOString(), categories: { diagnostics: true, advertising: false } }));
    const { startConsent, useConsent, allows } = await open();
    startConsent();
    expect(useConsent.getState().asking).toBe(true);
    expect(allows('diagnostics')).toBe(false);
  });

  it('remembers a recent answer', async () => {
    stored.set('ternarysim.consent', JSON.stringify({ version: 1, decidedAt: '2026-05-01T00:00:00Z', categories: { diagnostics: true, advertising: false } }));
    const { startConsent, useConsent, allows } = await open();
    startConsent();
    expect(useConsent.getState().asking).toBe(false);
    expect(allows('diagnostics')).toBe(true);
  });

  const answer = (diagnostics: boolean) => JSON.stringify({ version: 1, decidedAt: new Date().toISOString(), categories: { diagnostics, advertising: false } });
  const fromOtherTab = (newValue: string | null): void => {
    if (newValue === null) {
      stored.delete('ternarysim.consent');
    } else {
      stored.set('ternarysim.consent', newValue);
    }
    window.dispatchEvent(Object.assign(new Event('storage'), { key: 'ternarysim.consent', newValue }));
  };

  it('stops when the user rejects in another tab', async () => {
    const { startConsent, decide, allows } = await open();
    startConsent();
    decide(true);
    requests = [];
    fromOtherTab(answer(false));
    window.dispatchEvent(new Event('error'));
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(allows('diagnostics')).toBe(false);
    expect(requests).toEqual([]);
  });

  it('takes the answer given in another tab instead of asking twice', async () => {
    const { startConsent, useConsent, allows } = await open();
    startConsent();
    fromOtherTab(answer(true));
    expect(useConsent.getState().asking).toBe(false);
    expect(allows('diagnostics')).toBe(true);
  });

  it('stops and asks again when the stored data are cleared', async () => {
    const { startConsent, decide, useConsent, allows } = await open();
    startConsent();
    decide(true);
    stored.clear();
    window.dispatchEvent(Object.assign(new Event('storage'), { key: null, newValue: null }));
    expect(allows('diagnostics')).toBe(false);
    expect(useConsent.getState().asking).toBe(true);
  });

  it('stops when the year is over while the page is still open', async () => {
    const { startConsent, decide, useConsent } = await open();
    startConsent();
    decide(true);
    await vi.advanceTimersByTimeAsync(364 * DAY);
    vi.setSystemTime(Date.now() + 2 * DAY);
    await vi.advanceTimersByTimeAsync(DAY);
    requests = [];
    window.dispatchEvent(new Event('error'));
    await vi.advanceTimersByTimeAsync(5 * 60_000);
    expect(requests).toEqual([]);
    expect(useConsent.getState().asking).toBe(true);
  }, 30_000);

  it.each([
    ['has no categories', { version: 1, decidedAt: '2026-05-01T00:00:00Z' }],
    ['has no date', { version: 1, categories: { diagnostics: true, advertising: false } }],
    ['comes from the future and would never expire', { version: 1, decidedAt: '2036-05-01T00:00:00Z', categories: { diagnostics: true, advertising: false } }],
    ['says yes in another way than true', { version: 1, decidedAt: '2026-05-01T00:00:00Z', categories: { diagnostics: 'no', advertising: false } }],
  ])('asks again when the record %s', async (_, record) => {
    stored.set('ternarysim.consent', JSON.stringify(record));
    const { startConsent, useConsent, allows } = await open();
    startConsent();
    expect(useConsent.getState().asking).toBe(true);
    expect(allows('diagnostics')).toBe(false);
  });
});
