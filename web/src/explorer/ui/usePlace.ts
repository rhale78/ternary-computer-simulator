import { useSyncExternalStore } from 'react';
import type { Place, Stage } from '../scene/stage';

const nothing = (): (() => void) => () => undefined;

export function usePlace(stage: Stage | null): Place | null {
  return useSyncExternalStore(stage ? stage.subscribe : nothing, () => stage?.place ?? null);
}
