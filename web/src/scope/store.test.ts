import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Capture, Status } from '../net/protocol';
import { useSettings } from '../app/settings';
import presets from './presets.json';

const post = vi.fn();
vi.mock('../net/api', () => ({
  api: { post: (...args: unknown[]) => post(...args) as unknown },
  ApiError: class extends Error {},
}));

const { addSignal, capture, choose, mark, moveSignal, open, removeSignal, setCursor, setRepeat, setTrigger, setWidth, usePreset, useScope, zoom } =
  await import('./store');
const { useMachine } = await import('../net/stores');

const answer = (cycles = 27, event = 0): Capture => ({
  firstCycle: 1000,
  cycles,
  event,
  eventText: 'Now',
  ahead: false,
  note: '',
  clockHz: 5e6,
  designHash: 'x',
  signals: [],
  instructions: [],
  stages: [[], [], [], [], []],
  retired: [],
  events: [],
});
const paths = (): string[] => useScope.getState().signals.map((signal) => `${signal.path}/${signal.port}`);
const settle = async (ms = 200): Promise<void> => {
  await vi.advanceTimersByTimeAsync(ms);
};

describe('the logic analyser', () => {
  let close: () => void;

  beforeEach(async () => {
    vi.useFakeTimers();
    post.mockReset();
    post.mockImplementation(() => Promise.resolve(answer()));
    usePreset('clock');
    close = open();
    await settle();
    post.mockClear();
  });
  afterEach(() => {
    close();
    vi.useRealTimers();
  });

  it('starts with a preset and captures at once', async () => {
    close();
    useScope.setState({ capture: null });
    close = open();
    await settle();
    expect(post).toHaveBeenCalledTimes(1);
    expect(post.mock.calls[0][0]).toBe('/capture');
    expect(useScope.getState().capture?.cycles).toBe(27);
    expect(useScope.getState().preset).toBe('clock');
  });

  it('captures again when a signal comes or goes, once for several changes', async () => {
    addSignal('u1', 'A');
    addSignal('u1', 'D');
    removeSignal(0);
    await settle();
    expect(post).toHaveBeenCalledTimes(1);
    expect(paths().slice(-2)).toEqual(['u1/A', 'u1/D']);
    expect(useScope.getState().preset).toBeNull();
  });

  it('refuses doubles and more than 32 signals', () => {
    expect(addSignal('u1', 'A')).toBe(true);
    expect(addSignal('u1', 'A')).toBe(false);
    for (let i = 0; i < 40; i++) {
      addSignal('u1', `X${i}`);
    }
    expect(paths()).toHaveLength(32);
  });

  it('remembers a signal that comes while the view is closed', async () => {
    close();
    addSignal('u9', 'IRQ');
    await settle();
    expect(post).not.toHaveBeenCalled();
    close = open();
    await settle();
    expect(post).toHaveBeenCalledTimes(1);
    expect(paths()).toContain('u9/IRQ');
  });

  it('changes the order without asking the server again', async () => {
    const before = paths();
    moveSignal(1, -1);
    expect(paths()).toEqual([before[1], before[0], ...before.slice(2)]);
    moveSignal(0, -1);
    expect(paths()[0]).toBe(before[1]);
    await settle();
    expect(post).not.toHaveBeenCalled();
  });

  it('keeps its choices in the settings', () => {
    addSignal('u1', 'A');
    choose({ cycles: 243, before: 27 });
    expect(useSettings.getState().scope).toMatchObject({ cycles: 243, before: 27, preset: null });
    expect(useSettings.getState().scope?.signals.at(-1)).toEqual({ path: 'u1', port: 'A' });
  });

  it('keeps fewer cycles before the event than the capture is long', () => {
    choose({ cycles: 27, before: 81 });
    expect(useScope.getState().before).toBeLessThan(27);
  });

  it('repeats about twice per second and stops with the view', async () => {
    setRepeat(true);
    await settle(3000);
    expect(post.mock.calls.length).toBeGreaterThanOrEqual(5);
    expect(post.mock.calls.length).toBeLessThanOrEqual(8);
    close();
    post.mockClear();
    await settle(3000);
    expect(post).not.toHaveBeenCalled();
  });

  it('keeps the last picture when the event did not come, and says so', async () => {
    post.mockImplementation(() => Promise.resolve({ missed: 'No interrupt was taken.' }));
    setTrigger({ kind: 'interrupt' });
    await settle();
    expect(useScope.getState().problem).toBe('No interrupt was taken.');
    expect(useScope.getState().capture).not.toBeNull();
    post.mockImplementation(() => Promise.reject(new Error('Gone')));
    setTrigger({ kind: 'now' });
    await settle();
    expect(useScope.getState().problem).toBe('Gone');
  });

  it('waits for a value or an address before it asks', async () => {
    setTrigger({ kind: 'address', address: '' });
    await settle();
    expect(post).not.toHaveBeenCalled();
    setTrigger({ kind: 'address', address: 'main' });
    await settle();
    expect(post.mock.calls[0][1]).toMatchObject({ trigger: { kind: 'address', address: 'main' } });
  });

  it('puts the cursor on the event', async () => {
    post.mockImplementation(() => Promise.resolve(answer(81, 27)));
    usePreset('interrupt');
    await settle();
    expect(useScope.getState().cursor).toBe(4 * 27);
  });

  it('moves cursor, markers and view along with the event while it repeats', async () => {
    // With the event close to the start of the machine, or found early, a picture has fewer cycles before it.
    post.mockImplementation(() => Promise.resolve(answer(81, 27)));
    setTrigger({ kind: 'interrupt' });
    await settle();
    setWidth(300);
    setCursor(4 * 27 + 8);
    mark(0);
    zoom(4);
    const before = useScope.getState();
    const onScreen = (4 * 27 - before.view!.start) * before.view!.scale;
    post.mockImplementation(() => Promise.resolve(answer(81, 20)));
    await capture();
    const after = useScope.getState();
    expect(after.cursor).toBe(4 * 20 + 8);
    expect(after.markers).toEqual([4 * 20 + 8, null]);
    expect(after.view!.scale).toBe(before.view!.scale);
    expect((4 * 20 - after.view!.start) * after.view!.scale).toBeCloseTo(onScreen);
  });

  it('drops a marker that a shorter picture no longer holds, and keeps the cursor inside', async () => {
    post.mockImplementation(() => Promise.resolve(answer(81, 0)));
    setTrigger({ kind: 'interrupt' });
    await settle();
    setCursor(300);
    mark(1);
    post.mockImplementation(() => Promise.resolve(answer(27, 0)));
    await capture();
    expect(useScope.getState().cursor).toBe(4 * 27 - 1);
    expect(useScope.getState().markers).toEqual([null, null]);
  });

  it('goes to the event when the question is a new one', async () => {
    post.mockImplementation(() => Promise.resolve(answer(81, 27)));
    setTrigger({ kind: 'interrupt' });
    await settle();
    setCursor(5);
    mark(0);
    setTrigger({ kind: 'cacheMiss' });
    await settle();
    expect(useScope.getState().cursor).toBe(4 * 27);
    expect(useScope.getState().markers).toEqual([null, null]);
  });

  it('shows the carries of the adder that is built in, and follows when it is exchanged', async () => {
    const build = (fastAdder: boolean): void => useMachine.setState({ status: { features: { fastAdder } } as unknown as Status });
    build(false);
    usePreset('carry');
    expect(paths().some((path) => path.includes('/fa3/'))).toBe(true);
    build(true);
    expect(paths().some((path) => path.includes('/fa3/'))).toBe(false);
    expect(paths().some((path) => path.includes('/block1/'))).toBe(true);
    expect(useScope.getState().preset).toBe('carry');
    await settle();
    expect(post.mock.calls.at(-1)?.[1]).toMatchObject({ trigger: { path: 'u1/core/execute/alu/adder/block0' } });
    addSignal('u1', 'A');
    const own = paths();
    build(false);
    expect(paths()).toEqual(own);
  });

  it('has six presets, each with a sentence that says what to look for', () => {
    expect(presets).toHaveLength(6);
    for (const preset of presets) {
      expect(preset.hint).toMatch(/\.$/);
      expect(preset.signals.length).toBeLessThanOrEqual(32);
    }
  });
});
