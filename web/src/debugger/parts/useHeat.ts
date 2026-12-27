import { useEffect, useState } from 'react';
import { useMachine } from '../../net/stores';

const COOLING = 0.75;
const PER_SECOND = 3;

/** How often each address ran lately. Old visits fade away. */
export function useHeat(): ReadonlyMap<number, number> {
  const [heat, setHeat] = useState<ReadonlyMap<number, number>>(new Map());
  useEffect(() => {
    let now = new Map<number, number>();
    let timer = 0;
    const stop = useMachine.subscribe((state, before) => {
      if (!state.trace || state.trace === before.trace) {
        return;
      }
      const next = new Map<number, number>();
      for (const [address, count] of now) {
        if (count > 0.05) {
          next.set(address, count * COOLING);
        }
      }
      for (const { address, count } of state.trace.heat) {
        next.set(address, (next.get(address) ?? 0) + count);
      }
      now = next;
      // The last trace before a stop has to be shown too.
      timer ||= window.setTimeout(() => {
        timer = 0;
        setHeat(now);
      }, 1000 / PER_SECOND);
    });
    return () => {
      stop();
      clearTimeout(timer);
    };
  }, []);
  return heat;
}
