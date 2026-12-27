import { useEffect } from 'react';
import { useNavigation } from '../app/navigation';
import { connection } from '../net/client';
import { useBlocks, useMachine } from '../net/stores';
import { latestPicture, ROWS, textOf } from '../screen/feed';
import { isDone, type Moment } from './checks';
import type { Check } from './model';
import { markSolved, useLessons } from './progress';
import { programName } from './run';

const LOOK_EVERY = 150;
const TEXT_MODE = 0;

function screenText(): string {
  const picture = latestPicture();
  if (!picture || picture[0] !== TEXT_MODE) {
    return '';
  }
  return Array.from({ length: ROWS }, (_, row) => textOf(picture, row).trimEnd()).join('\n');
}

function momentNow(programs: readonly string[], withScreen: boolean): Moment | null {
  const { status, devices } = useMachine.getState();
  if (!status) {
    return null;
  }
  const { circuitPath, circuitAt, selection, panes } = useNavigation.getState();
  const circuit = panes.includes('explorer');
  return {
    clockHz: status.clockHz,
    running: status.running,
    cycles: status.cycles,
    instructions: status.instructions,
    features: status.features,
    circuitPath: circuit ? circuitPath : '',
    circuitChosen: circuit && selection?.kind === 'part' ? selection.path : '',
    circuitAt: circuit ? circuitAt : null,
    views: panes,
    screen: withScreen ? screenText() : '',
    programs,
    solved: false,
    bare: status.bare?.name ?? null,
    halted: status.halted,
    outside: devices?.pins.outside ?? [],
  };
}

/** Watches the machine until the task of the open step is done. */
export function useTask(check: Check | undefined, key: string): void {
  const withScreen = check?.when === 'screen';
  // The screen is watched in every step: whoever types for the learner has to see the prompt first.
  useBlocks(['status', 'screen'], 10);
  // Somebody who moves a switch has to know where the others stand.
  useBlocks(['devices'], 10, check?.when === 'pin');
  useEffect(() => {
    if (!check || check.when === 'solved' || useLessons.getState().solved.has(key)) {
      return;
    }
    const programs: string[] = [];
    const stopEvents = connection.onEvent((event) => {
      if (event.t === 'program' && event.kind === 'loaded') {
        programs.push(programName(event.program.name));
      }
    });
    let start: Moment | null = null;
    const end = (): void => {
      clearInterval(timer);
      stopEvents();
    };
    const look = (): void => {
      const now = momentNow(programs, withScreen);
      if (!now) {
        return;
      }
      start ??= now;
      if (isDone(check, now, start)) {
        markSolved(key);
        end();
      }
    };
    const timer = setInterval(look, LOOK_EVERY);
    return end;
  }, [check, key, withScreen]);
}
