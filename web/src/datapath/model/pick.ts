import { WIRES, type Point, type Wire } from './drawing';
import type { Moment } from './moment';

/** As far from a line the pointer still means it, in units of the drawing. */
const REACH = 6;

/** The lines that are drawn now, along the way of an instruction from Fetch to Writeback. */
export const drawnLines = (moment: Moment): Wire[] => WIRES.filter((wire) => !wire.shy || wire.used(moment));

function distance([x1, y1]: Point, [x2, y2]: Point, x: number, y: number): number {
  const dx = x - Math.max(Math.min(x1, x2), Math.min(Math.max(x1, x2), x));
  const dy = y - Math.max(Math.min(y1, y2), Math.min(Math.max(y1, y2), y));
  return Math.hypot(dx, dy);
}

const away = (wire: Wire, x: number, y: number): number => Math.min(...wire.points.slice(1).map((point, i) => distance(wire.points[i]!, point, x, y)));

/**
 * The line at a place. Where several run over the same piece, the used one is meant.
 * @param held The line pointed at before. It stays while it is as good as the others.
 */
export function lineAt(moment: Moment, x: number, y: number, held: string | null = null, reach = REACH): string | null {
  let best: string | null = null;
  let least = Infinity;
  for (const wire of drawnLines(moment)) {
    const far = away(wire, x, y);
    // Half a unit apart is the same place for a hand, so there the order of merit decides.
    const cost = far + (wire.id === held ? -0.75 : wire.used(moment) ? -0.5 : 0);
    if (far <= reach && cost < least) {
      least = cost;
      best = wire.id;
    }
  }
  return best;
}

/** The middle of the longest straight piece: there the card belongs when a key chose the line. */
export function middleOf(wire: Wire): Point {
  let [middle, longest]: [Point, number] = [wire.points[0]!, -1];
  wire.points.slice(1).forEach(([x, y], i) => {
    const [px, py] = wire.points[i]!;
    const length = Math.abs(x - px) + Math.abs(y - py);
    if (length > longest) {
      longest = length;
      middle = [(x + px) / 2, (y + py) / 2];
    }
  });
  return middle;
}

/** Where a key leads from one line, or null for a key that does not move. */
export function nextLine(moment: Moment, from: string, key: string): string | null {
  const lines = drawnLines(moment).map((wire) => wire.id);
  const at = lines.indexOf(from);
  const to = { ArrowRight: at + 1, ArrowDown: at + 1, ArrowLeft: at - 1, ArrowUp: at - 1, Home: 0, End: lines.length - 1 }[key];
  return to === undefined ? null : lines[Math.min(lines.length - 1, Math.max(0, to))]!;
}
