import { useEffect, useRef, useState } from 'react';
import { create } from 'zustand';
import type { CpuBlock, Status } from '../net/protocol';
import { useMachine, type MachineState } from '../net/stores';
import { describeChanges } from './model/changes';

/** Faster than this and single instructions can no longer be followed by eye. */
const READABLE_PER_SECOND = 8;

export const isFast = (status: Status | null): boolean => (status?.running ?? false) && (status?.instructionsPerSecond ?? 0) > READABLE_PER_SECOND;

/**
 * A value from the machine that a person can read: every change while the machine stands still or creeps, a few per
 * second while it runs.
 */
export function useCalm<T>(select: (state: MachineState) => T, perSecond = 4): T {
  const [shown, setShown] = useState(() => ({ value: select(useMachine.getState()) }));
  const latest = useRef(select);
  latest.current = select;
  useEffect(() => {
    let timer = 0;
    let last = 0;
    const take = (): void => {
      clearTimeout(timer);
      timer = 0;
      last = performance.now();
      const value = latest.current(useMachine.getState());
      setShown((old) => (Object.is(old.value, value) ? old : { value }));
    };
    const stop = useMachine.subscribe((state) => {
      if (!isFast(state.status)) {
        // One frame sets several blocks one after the other. Take them together.
        clearTimeout(timer);
        timer = window.setTimeout(take, 0);
      } else if (timer === 0) {
        timer = window.setTimeout(take, Math.max(0, 1000 / perSecond - (performance.now() - last)));
      }
    });
    take();
    return () => {
      stop();
      clearTimeout(timer);
    };
  }, [perSecond]);
  return shown.value;
}

interface Moment {
  cpu: CpuBlock;
  instructions: number;
}

/**
 * The registers at the last two moments worth comparing: the two latest stops, or the two latest steps of a very slow
 * clock. While the machine runs fast there is nothing to compare, because everything has changed many times.
 */
export const useStops = create<{ now: Moment | null; before: Moment | null; count: number }>(() => ({ now: null, before: null, count: 0 }));

let waiting = false;
useMachine.subscribe(() => {
  if (!waiting) {
    waiting = true;
    queueMicrotask(() => {
      waiting = false;
      const { cpu, status } = useMachine.getState();
      const { now, count } = useStops.getState();
      if (cpu && status && !isFast(status) && now?.cpu !== cpu) {
        const same = now !== null && now.cpu.pc === cpu.pc && now.instructions === status.instructions && describeChanges(now.cpu, cpu) === '';
        useStops.setState(same ? { now: { cpu, instructions: status.instructions } } : { now: { cpu, instructions: status.instructions }, before: now, count: count + 1 });
      }
    });
  }
});
