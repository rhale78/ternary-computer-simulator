import { useEffect, useReducer } from 'react';
import { connection } from '../../net/client';
import { disassemble } from '../programs';

const texts = new Map<number, string>();
const asked = new Set<number>();
const AHEAD = 24;
const MOST = 5000;

const forget = (): void => {
  texts.clear();
  asked.clear();
};
// Another program may now lie at the same place.
connection.onEvent((event) => event.t === 'program' && event.kind !== 'current' && forget());
connection.onState(forget);

/** The assembly text at each of these addresses, read once and kept. */
export function useInstructionTexts(addresses: number[]): (address: number) => string {
  const [, redraw] = useReducer((count: number) => count + 1, 0);
  const missing = addresses.filter((address) => !asked.has(address)).sort((a, b) => a - b);
  useEffect(() => {
    if (texts.size > MOST) {
      forget();
    }
    for (const address of missing) {
      if (asked.has(address)) {
        continue;
      }
      asked.add(address);
      disassemble(address, AHEAD).then(
        (lines) => {
          for (const line of lines) {
            texts.set(line.address, line.text);
            asked.add(line.address);
          }
          redraw();
        },
        () => asked.delete(address),
      );
    }
  }, [missing.join()]);
  return (address) => texts.get(address) ?? '';
}
