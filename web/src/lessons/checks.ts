import type { ViewId } from '../app/navigation';
import type { Features, Trit } from '../net/protocol';
import type { Check } from './model';

/** Everything a check can look at. */
export interface Moment {
  clockHz: number;
  running: boolean;
  cycles: number;
  instructions: number;
  features: Features | null;
  /** The part that was asked for last, by a button or a link. */
  circuitPath: string;
  /** The part that is selected in the circuit, however that came about. */
  circuitChosen: string;
  /** The part that the view is in, or null while there is no circuit on the page. */
  circuitAt: string | null;
  // 2026-12-25: circuitInside is gone. It says that transistors are on show, so the inside of a block never counted.
  views: readonly ViewId[];
  /** The text on the TernDOS screen. */
  screen: string;
  /** Names of the programs that started since the step was opened. */
  programs: readonly string[];
  solved: boolean;
  /** The program that has the machine to itself, or null under TernDOS. */
  bare: string | null;
  halted: boolean;
  /** The switches outside the header J10, in the order of the message 'pins'. */
  outside: readonly (Trit | null)[];
}

const isInside = (path: string, part: string): boolean => part === '' || path === part || path.startsWith(`${part}/`);

/** The part that is meant, with what lies deeper in it when the board has every gate. */
export const placeOf = ({ path, deeper }: { path: string; deeper?: string }): string => (deeper === undefined ? path : `${path}/${deeper}`);

/** Is the task done now? `start` is the moment in which the step was opened. */
export function isDone(check: Check, now: Moment, start: Moment): boolean {
  switch (check.when) {
    case 'screen':
      return now.screen.toLowerCase().includes(check.shows.toLowerCase());
    case 'circuit':
      return (check.inside ? [now.circuitAt] : [now.circuitPath, now.circuitChosen, now.circuitAt]).some(
        (place) => place !== null && [placeOf(check), check.simple].some((part) => part !== undefined && isInside(place, part)),
      );
    case 'clock':
      return now.clockHz > 0 && now.clockHz <= check.atMost;
    case 'paused':
      return !now.running;
    case 'stepped':
      return !now.running && now[check.count] - start[check.count] >= check.times;
    case 'feature':
      return now.features !== null && now.features[check.name] === check.is;
    case 'program':
      return now.programs.some((name) => name.toLowerCase() === check.name.toLowerCase());
    case 'view':
      return now.views.includes(check.view);
    case 'bare':
      return now.bare === check.sample && (!check.ended || (now.halted && !now.running));
    case 'pin':
      return now.outside[check.pin] === check.outside;
    case 'solved':
      return now.solved;
  }
}
