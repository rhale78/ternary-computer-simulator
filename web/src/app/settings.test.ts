import { afterEach, beforeEach, expect, it, vi } from 'vitest';

let stored: Map<string, string>;

async function open() {
  vi.resetModules();
  vi.stubGlobal('localStorage', {
    getItem: (key: string) => stored.get(key) ?? null,
    setItem: (key: string, value: string) => void stored.set(key, value),
  });
  vi.stubGlobal('window', new EventTarget());
  return await import('./settings');
}
const savedElsewhere = (change: object): void => {
  const newValue = JSON.stringify({ ...(JSON.parse(stored.get('ternarysim.settings') ?? '{}') as object), ...change });
  stored.set('ternarysim.settings', newValue);
  window.dispatchEvent(Object.assign(new Event('storage'), { key: 'ternarysim.settings', newValue }));
};

beforeEach(() => {
  stored = new Map();
});
afterEach(() => vi.unstubAllGlobals());

it('keeps what another tab changed when this tab saves something else', async () => {
  const { changeSettings, useSettings } = await open();
  savedElsewhere({ tube: true });
  expect(useSettings.getState().tube).toBe(true);
  changeSettings({ railOpen: false });
  expect(JSON.parse(stored.get('ternarysim.settings') ?? '{}')).toMatchObject({ tube: true, railOpen: false });
});

it.each(['null', '[]', '"text"', '{"paneSizes":null,"volume":"loud","scaling":7}', '{"volume":40}', '{broken'])('survives damaged settings: %s', async (text) => {
  stored.set('ternarysim.settings', text);
  const { useSettings } = await open();
  const { paneSizes, volume, scaling } = useSettings.getState();
  expect(paneSizes).toEqual({});
  expect(volume).toBe(0.5);
  expect(scaling).toBe('auto');
});
