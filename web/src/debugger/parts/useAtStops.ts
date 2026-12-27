import { useEffect, useRef, useState } from 'react';
import { useMachine } from '../../net/stores';
import { isFast, useCalm, useStops } from '../calm';

/**
 * Asks the server again whenever the machine stops or steps, and once per second while it runs. Answers that arrive
 * too late are dropped. With `onlyStops` the answer of the last stop stays while the machine runs, unless it runs so
 * slowly that every step can be followed.
 */
export function useAtStops<T>(ask: () => Promise<T>, key: string, onlyStops = false): T | null {
  const [answer, setAnswer] = useState<T | null>(null);
  const stops = useStops((state) => state.count);
  const running = useCalm((state) => state.status?.running ?? false);
  // An edit of memory or registers moves nothing, but the server reports its status anew.
  const edited = useMachine((state) => (state.status?.running ? null : state.status));
  const latest = useRef(ask);
  latest.current = ask;
  // In the first moments the speed is not known yet and reads 0.
  const creeps = useCalm((state) => (state.status?.instructionsPerSecond ?? 0) > 0 && !isFast(state.status));
  const waits = onlyStops && running && !creeps;
  useEffect(() => {
    if (waits) {
      return undefined;
    }
    let current = true;
    const fetchIt = (): void => {
      latest.current().then(
        (next) => current && setAnswer(next),
        () => undefined,
      );
    };
    fetchIt();
    const timer = running && !onlyStops ? window.setInterval(fetchIt, 1000) : 0;
    return () => {
      current = false;
      clearInterval(timer);
    };
  }, [stops, running, edited, key, onlyStops, waits]);
  return answer;
}
