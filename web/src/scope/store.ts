import { create } from 'zustand';
import { changeSettings, useSettings } from '../app/settings';
import { api } from '../net/api';
import type { Capture, CapturedSignal, CaptureMissed, CaptureRequest, CaptureSignal, CaptureTrigger } from '../net/protocol';
import { useMachine } from '../net/stores';
import { clampView, moveCursor, pan, QUARTERS, reveal, whole, zoomAt, type View } from './model';
import presetList from './presets.json';

export interface Preset {
  id: string;
  title: string;
  /** What to look for. */
  hint: string;
  signals: CaptureSignal[];
  trigger: CaptureTrigger;
  cycles: number;
  before: number;
  /** What is different while the CPU has the fast adder, which consists of other parts. */
  fastAdder?: Pick<Preset, 'hint' | 'signals' | 'trigger'>;
}

export const presets = presetList as Preset[];
export const MAX_SIGNALS = 32;
export const LENGTHS = [27, 81, 243, 729];
export const BEFORE = [0, 9, 27, 81];

/** What the user chose. Kept in the settings. */
export interface ScopeChoice {
  signals: CaptureSignal[];
  trigger: CaptureTrigger;
  cycles: number;
  before: number;
  /** Preset that this is, unless something was changed. */
  preset: string | null;
}

interface Scope extends ScopeChoice {
  capture: Capture | null;
  /** Why there is no newer picture. */
  problem: string | null;
  busy: boolean;
  repeat: boolean;
  /** Quarter of a cycle since the start of the capture. */
  cursor: number;
  markers: [number | null, number | null];
  /** What is in sight; null shows everything. */
  view: View | null;
  /** Width of the waves in pixels. */
  width: number;
}

const choiceOf = ({ signals, trigger, cycles, before, preset }: ScopeChoice): ScopeChoice => ({ signals, trigger, cycles, before, preset });
const hasFastAdder = (): boolean => useMachine.getState().status?.features.fastAdder ?? false;
/** The preset as it fits the CPU. */
export const fitted = (preset: Preset, fastAdder: boolean): Preset => (fastAdder ? { ...preset, ...preset.fastAdder } : preset);
const choiceFrom = (preset: Preset): ScopeChoice => choiceOf({ ...fitted(preset, hasFastAdder()), preset: preset.id });

export const useScope = create<Scope>(() => ({
  ...(useSettings.getState().scope ?? choiceFrom(presets[0])),
  capture: null,
  problem: null,
  busy: false,
  repeat: false,
  cursor: 0,
  markers: [null, null],
  view: null,
  width: 600,
}));

/** Several changes in a row, such as typing, ask the server once. */
const SETTLE = 120;
const PERIOD = 500;

let views = 0;
/** The picture does not show what is chosen now. */
let stale = true;
let timer: ReturnType<typeof setTimeout> | undefined;
let running: AbortController | null = null;
/** What the picture is an answer to, apart from the choice of signals. */
let answered = '';

function schedule(delay: number): void {
  clearTimeout(timer);
  timer = views > 0 ? setTimeout(() => void capture(), delay) : undefined;
}

/** A trigger that still misses its address or its signal would only get an error for an answer. */
function isComplete(trigger: CaptureTrigger): boolean {
  return trigger.kind === 'address' ? trigger.address.trim() !== '' : trigger.kind === 'value' || trigger.kind === 'change' ? trigger.port !== '' : true;
}

function change(next: Partial<ScopeChoice>, again = true): void {
  useScope.setState(next);
  changeSettings({ scope: choiceOf(useScope.getState()) });
  if (again) {
    stale = true;
    // An answer to the old question would only flash by.
    running?.abort();
    running = null;
    useScope.setState({ busy: false });
    schedule(SETTLE);
  }
}

/** The wave of a signal. A picture may be older than the list of signals. */
export function waveOf(capture: Capture | null, signal: CaptureSignal): CapturedSignal | undefined {
  return capture?.signals.find((wave) => wave.path === signal.path && wave.port === signal.port);
}

/** Takes a new picture now. */
export async function capture(): Promise<void> {
  clearTimeout(timer);
  const { signals, trigger, cycles, before } = useScope.getState();
  if (!isComplete(trigger) || signals.length === 0) {
    return;
  }
  running?.abort();
  const mine = new AbortController();
  running = mine;
  stale = false;
  const began = Date.now();
  const question = JSON.stringify([trigger, cycles, before]);
  useScope.setState({ busy: true });
  try {
    const request: CaptureRequest = { signals, trigger, cycles, before };
    const answer = await api.post<Capture | CaptureMissed>('/capture', request, mine.signal);
    if (running !== mine) {
      return;
    }
    if ('missed' in answer) {
      useScope.setState({ problem: answer.missed });
    } else {
      const again = question === answered;
      answered = question;
      useScope.setState((old) => ({ problem: null, capture: answer, ...place(old, answer, again) }));
    }
  } catch (error) {
    if (running !== mine || mine.signal.aborted) {
      return;
    }
    useScope.setState({ problem: error instanceof Error ? error.message : String(error) });
  }
  running = null;
  useScope.setState({ busy: false });
  if (useScope.getState().repeat) {
    schedule(Math.max(0, PERIOD - (Date.now() - began)));
  }
}

/**
 * The cursor goes to the event of the first answer to a question. After that cursor, markers and view stay where the user put them, counted
 * from the event: it does not always come equally far from the start of the picture.
 */
function place(old: Scope, next: Capture, again: boolean): Pick<Scope, 'cursor' | 'markers' | 'view'> {
  if (!again || !old.capture) {
    return { cursor: next.event * QUARTERS, markers: [null, null], view: null };
  }
  const by = (next.event - old.capture.event) * QUARTERS;
  const total = next.cycles * QUARTERS;
  const moved = (marker: number | null): number | null => (marker !== null && marker + by >= 0 && marker + by < total ? marker + by : null);
  return {
    cursor: Math.min(Math.max(old.cursor + by, 0), total - 1),
    markers: [moved(old.markers[0]), moved(old.markers[1])],
    view: old.view && clampView({ scale: old.view.scale, start: old.view.start + by }, total, old.width),
  };
}

/** Call when the view appears; the result ends it. Without a view nothing is captured. */
export function open(): () => void {
  views++;
  if (stale || !useScope.getState().capture || useScope.getState().repeat) {
    schedule(0);
  }
  let closed = false;
  return () => {
    if (closed) {
      return;
    }
    closed = true;
    views--;
    if (views === 0) {
      clearTimeout(timer);
      if (running) {
        running.abort();
        running = null;
        stale = true;
        useScope.setState({ busy: false });
      }
    }
  };
}

/** Adds a signal to the picture. Any part of the application may call this. False when it is there already or there is no room. */
export function addSignal(path: string, port: string): boolean {
  const { signals } = useScope.getState();
  if (signals.length >= MAX_SIGNALS || signals.some((signal) => signal.path === path && signal.port === port)) {
    return false;
  }
  change({ signals: [...signals, { path, port }], preset: null });
  return true;
}

export function removeSignal(index: number): void {
  change({ signals: useScope.getState().signals.filter((_, i) => i !== index), preset: null });
}

export function moveSignal(index: number, by: 1 | -1): void {
  const { signals } = useScope.getState();
  const to = index + by;
  if (to < 0 || to >= signals.length) {
    return;
  }
  // The waves are found by name, so the picture stays good.
  change({ signals: signals.map((item, i) => (i === index ? signals[to] : i === to ? signals[index] : item)) }, false);
}

export function setTrigger(trigger: CaptureTrigger): void {
  change({ trigger, preset: null });
}

export function choose({ cycles = useScope.getState().cycles, before = useScope.getState().before }: { cycles?: number; before?: number }): void {
  // The cycles before the event count toward the length, and most of the picture should be about what follows.
  const room = BEFORE.filter((choice) => choice < cycles && choice <= before);
  change({ cycles, before: room[room.length - 1], preset: null });
}

export function usePreset(id: string): void {
  const preset = presets.find((candidate) => candidate.id === id);
  if (preset) {
    change(choiceFrom(preset));
  }
}

// Exchanging the adder takes the parts away that an example shows.
useMachine.subscribe((now, old) => {
  const { preset, signals } = useScope.getState();
  if (preset && now.status && now.status.features.fastAdder !== old.status?.features.fastAdder) {
    const next = presets.find((candidate) => candidate.id === preset);
    if (next?.fastAdder && JSON.stringify(signals) !== JSON.stringify(fitted(next, now.status.features.fastAdder).signals)) {
      change(choiceFrom(next));
    }
  }
});

export function setRepeat(repeat: boolean): void {
  useScope.setState({ repeat });
  if (repeat) {
    schedule(0);
  }
}

const totalOf = (state: Scope): number => (state.capture?.cycles ?? 1) * QUARTERS;
export const viewOf = (state: Scope): View => state.view ?? whole(totalOf(state), state.width);

/** Moves the cursor and brings it into sight. */
export function setCursor(cursor: number): void {
  useScope.setState((state) => {
    const total = totalOf(state);
    const place = Math.min(Math.max(Math.floor(cursor), 0), total - 1);
    const view = viewOf(state);
    const next = reveal(view, place, total, state.width);
    return next === view ? { cursor: place } : { cursor: place, view: next };
  });
}

export function stepCursor(by: 1 | -1, unit: 'phase' | 'cycle'): void {
  const state = useScope.getState();
  setCursor(moveCursor(state.cursor, by, unit, totalOf(state)));
}

/** Zooms around a place in the picture, or around the cursor when that is in sight. */
export function zoom(factor: number, x?: number): void {
  useScope.setState((state) => {
    const view = viewOf(state);
    const cursor = (state.cursor + 0.5 - view.start) * view.scale;
    const place = x ?? (cursor >= 0 && cursor <= state.width ? cursor : state.width / 2);
    return { view: zoomAt(view, factor, place, totalOf(state), state.width) };
  });
}

export function drag(pixels: number): void {
  useScope.setState((state) => ({ view: pan(viewOf(state), pixels, totalOf(state), state.width) }));
}

export const showAll = (): void => useScope.setState({ view: null });

/** The picture keeps its scale when the pane changes its size. */
export function setWidth(width: number): void {
  useScope.setState((state) => ({ width, view: state.view && pan(state.view, 0, totalOf(state), width) }));
}

/** Puts a marker at the cursor, or takes it away when it is there already. */
export function mark(which: 0 | 1): void {
  const { cursor, markers } = useScope.getState();
  const next: [number | null, number | null] = [...markers];
  next[which] = markers[which] === cursor ? null : cursor;
  useScope.setState({ markers: next });
}

export const clearMarkers = (): void => useScope.setState({ markers: [null, null] });
