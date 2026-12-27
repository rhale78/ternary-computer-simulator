import { connection } from '../../net/client';
import { asBytes } from '../../net/frames';
import { useMachine } from '../../net/stores';
import type { Part } from '../scene/part';
import type { Shown } from './index';

/** Frames a second for the registers of the chips. */
const RATE = 60;

/**
 * Follows a part that shows its block diagram: the levels of its pins and what the chips with registers hold, both of
 * the same frame. The inner blocks exist only here; the server never hears of them.
 */
export function followBlocks(part: Part, changed: () => void): (() => void)[] {
  return [
    watchBlocks(part, (shown) => {
      part.faces = shown.faces;
      part.setLevels(shown.levels, performance.now());
      changed();
    }),
  ];
}

/** The same for text beside the drawing. */
export function watchBlocks(part: Part, take: (shown: Shown) => void): () => void {
  const { blocks } = part.kit;
  let sent: Uint8Array | null = null;
  let devices = useMachine.getState().devices;
  let waiting = false;
  const show = (): void => {
    waiting = false;
    const shown = sent && blocks!.show(sent, devices, part.name);
    if (shown) {
      take(shown);
    }
  };
  // Both messages of a frame arrive one after the other; one drawing serves both.
  const soon = (): void => {
    if (!waiting) {
      waiting = true;
      queueMicrotask(show);
    }
  };
  const stops = [
    connection.watch(part.path, 'nets', (block) => {
      sent = asBytes(block).slice();
      soon();
    }),
    connection.subscribe(['devices'], RATE),
    useMachine.subscribe((now, before) => {
      if (now.devices !== before.devices) {
        devices = now.devices;
        soon();
      }
    }),
  ];
  return () => stops.forEach((stop) => stop());
}
