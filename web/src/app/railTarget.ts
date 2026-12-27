import { partWords } from '../explorer/names/words';
import type { Selection, ViewId } from './navigation';

/** What the three lowest bands of the rail speak of: a part that the user chose, or the working part of the instruction. */

interface Look {
  panes: readonly ViewId[];
  selection: Selection;
  circuitPath: string;
  circuitInside: boolean;
}

/** The part that the user chose in the circuit: the selected one, or else the gate whose transistors fill the view. */
export function pickOf({ panes, selection, circuitPath, circuitInside }: Look): string | null {
  if (!panes.includes('explorer')) {
    return null;
  }
  if (selection?.kind === 'part' && selection.path !== '') {
    return selection.path;
  }
  return circuitInside && circuitPath !== '' ? circuitPath : null;
}

interface Choice {
  pick: string | null;
  /** The working part of the present instruction. */
  unit: string | null;
  /** The choice that the user has put aside to follow the instruction again. */
  released: string | null;
  /** The explorer goes along with the instruction and selects each working part itself. */
  follow: boolean;
  /** The latest working parts, because the camera arrives a moment after them. */
  units: readonly string[];
}

/** The part on show, and whether it is the user's own choice. */
export function shownPath({ pick, unit, released, follow, units }: Choice): { path: string | null; mine: boolean } {
  const mine = pick !== null && pick !== released && !(follow && units.includes(pick));
  return { path: mine ? pick : unit, mine };
}

/** A line of the rail has room for about so many letters. */
const LONG = 38;
const PROCESSOR = 'u1';

/** Where a part is, from the outside in: "Decode, control, source 1". */
export function placeWords(path: string): string {
  const around = path.split('/').slice(0, -1);
  if (around.length === 0) {
    return 'Board';
  }
  // Everybody knows that Decode is in the core of the processor.
  const inner = around[0] !== PROCESSOR ? around : around[1] === 'core' ? around.slice(2) : around.slice(1);
  if (inner.length === 0) {
    return around.length > 1 ? 'Processor core' : 'Processor';
  }
  const words = inner.map((name) => partWords(name).replace(/(?<=[a-z]{2})(?=\d+$)/, ' '));
  const all = words.join(', ');
  const text = all.length <= LONG ? all : `${words[0]!} … ${words.at(-1)!}`;
  return text.charAt(0).toUpperCase() + text.slice(1);
}
