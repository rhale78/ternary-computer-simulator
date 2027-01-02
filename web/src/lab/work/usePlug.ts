import { useEffect } from 'react';
import { connection } from '../../net/client';
import { useBlocks, useMachine } from '../../net/stores';
import { isContact } from '../model/contacts';
import type { Bench } from './bench';
import { Plug } from './plug';

/** While the lab is open and its circuit has a pin of the computer, the two are joined. Somebody who only looks on has no wires. */
export function usePlug(bench: Bench): void {
  const wanted = bench.circuit.parts.some((part) => isContact(part.type));
  const viewer = useMachine((state) => state.viewer);
  const open = wanted && !viewer;
  useBlocks(['devices'], 30, wanted);
  useEffect(() => {
    if (!wanted) {
      return undefined;
    }
    const plug = new Plug(bench, (contact, level) => {
      if (open) {
        connection.send({ t: 'pins', first: contact, levels: [level], held: true });
      }
    });
    // What the store holds may be old: nobody may have asked for the pins since the lab was open last.
    let fresh = false;
    const read = (): void => {
      const { devices } = useMachine.getState();
      if (devices) {
        fresh = true;
        plug.read(devices);
      }
    };
    const stop = useMachine.subscribe((state, last) => {
      if (state.devices !== last.devices) {
        read();
      }
    });
    const stopState = connection.onState((connected) => connected && plug.again());
    const timer = setInterval(() => {
      if (!fresh) {
        read(); // Another view had asked already, and nothing has changed since.
      }
      plug.mend();
    }, 500);
    return () => {
      clearInterval(timer);
      stopState();
      stop();
      plug.close();
    };
  }, [bench, wanted, open]);
}
