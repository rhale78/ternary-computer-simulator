import { create } from 'zustand';
import { connection } from '../../net/client';
import { useMachine } from '../../net/stores';
import { osEvents } from '../model/system';

const MOST = 200;

export interface LogEntry {
  id: number;
  /** Milliseconds since the operating system started, if that is known. */
  uptime: number | null;
  text: string;
  /** Written by the kernel itself. */
  kernel: boolean;
}

/** What the operating system did since this page was opened. */
export const useEventLog = create<{ entries: LogEntry[] }>(() => ({ entries: [] }));

let nextId = 1;
const add = (texts: string[], kernel: boolean): void => {
  if (texts.length > 0) {
    const uptime = useMachine.getState().os?.uptimeMs ?? null;
    useEventLog.setState(({ entries }) => ({ entries: [...entries, ...texts.map((text) => ({ id: nextId++, uptime, text, kernel }))].slice(-MOST) }));
  }
};

let partial = '';
connection.onEvent((event) => {
  if (event.t === 'debugText') {
    // The kernel writes character by character. A line counts when it is complete.
    const lines = (partial + event.text).split(/\r?\n/);
    partial = lines.pop() ?? '';
    add(lines.filter((line) => line.trim() !== ''), true);
  }
});
useMachine.subscribe((state, old) => {
  if (state.os !== old.os && state.os?.ready) {
    add(osEvents(old.os?.ready ? old.os : null, state.os), false);
  }
});
