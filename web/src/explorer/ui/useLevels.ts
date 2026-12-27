import { useEffect, useState } from 'react';
import { watchBlocks } from '../blocks/live';
import { connection } from '../../net/client';
import { asBytes } from '../../net/frames';
import type { Part } from '../scene/part';

/** Numbers that change more often than this cannot be read anyway. */
const PAUSE = 120;

/** The present levels of one part, for text. The canvas has its own, faster way. */
export function useLevels(part: Part | null): Uint8Array | null {
  const path = part && part.path;
  const [state, setState] = useState<{ path: string; levels: Uint8Array } | null>(null);
  useEffect(() => {
    if (path === null) {
      return undefined;
    }
    let latest: Uint8Array | null = null;
    let timer = 0;
    const show = (): void => {
      timer = 0;
      if (latest) {
        setState({ path, levels: latest });
        latest = null;
      }
    };
    const take = (levels: Uint8Array): void => {
      latest = levels;
      if (timer === 0) {
        timer = window.setTimeout(show, PAUSE);
      }
    };
    // The wires inside a block diagram exist only in the page.
    const stop = part!.kit.blocks ? watchBlocks(part!, ({ levels }) => take(levels)) : connection.watch(path, 'nets', (block) => take(asBytes(block).slice()));
    return () => {
      stop();
      clearTimeout(timer);
    };
  }, [path, part?.kit.blocks]);
  return state?.path === path ? state.levels : null;
}
