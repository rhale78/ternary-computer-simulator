export interface Spotted {
  x: number;
  y: number;
}
export interface Sheet {
  w: number;
  h: number;
}
/** A line on the screen that must stay visible: x1, y1, x2, y2. */
export type Line = readonly [number, number, number, number];

const GAP = 16;
const EDGE = 6;
/** Distance between the places that are tried when no side is free. */
const STEP = 12;
/** Below right first, where the pointer's own arrow hides nothing. */
const SIDES = [
  [1, 1],
  [1, -1],
  [-1, 1],
  [-1, -1],
] as const;

/** Length of a line inside a box, about. */
function inside([x1, y1, x2, y2]: Line, x: number, y: number, { w, h }: Sheet): number {
  const [left, right] = [Math.max(Math.min(x1, x2), x), Math.min(Math.max(x1, x2), x + w)];
  const [top, bottom] = [Math.max(Math.min(y1, y2), y), Math.min(Math.max(y1, y2), y + h)];
  return right < left || bottom < top ? 0 : Math.max(1, right - left, bottom - top);
}

/**
 * Where a card goes: beside the pointer, within the view, off the lines it speaks of. It stays on the side it was on as
 * long as that side is good, so that it does not jump while the pointer follows a wire. Where the wire turns around the
 * pointer and takes all four sides, the card moves away to the nearest free place.
 */
export function placeCard(at: Spotted, card: Sheet, view: Sheet, lines: readonly Line[], last = 0): { x: number; y: number; side: number } {
  let best = { x: 0, y: 0, side: 0 };
  let bestCost = Infinity;
  let blocked = true;
  const [mostX, mostY] = [Math.max(EDGE, view.w - card.w - EDGE), Math.max(EDGE, view.h - card.h - EDGE)];
  const hidden = (x: number, y: number): number => {
    const onPointer = at.x > x - 4 && at.x < x + card.w + 4 && at.y > y - 4 && at.y < y + card.h + 4;
    return (onPointer ? 1e6 : 0) + lines.reduce((sum, line) => sum + inside(line, x, y, card), 0);
  };
  for (const side of [last, 0, 1, 2, 3]) {
    const [sx, sy] = SIDES[side]!;
    // A card pushed back into the view may come to lie on the pointer; moving it up or down past it is the way out.
    const wantedX = sx > 0 ? at.x + GAP : at.x - GAP - card.w;
    const wantedY = sy > 0 ? at.y + GAP : at.y - GAP - card.h;
    const x = Math.max(EDGE, Math.min(mostX, wantedX));
    const y = Math.max(EDGE, Math.min(mostY, wantedY));
    const covers = hidden(x, y);
    const cost = covers + (Math.abs(x - wantedX) + Math.abs(y - wantedY)) * 0.01;
    if (cost < bestCost - 0.5) {
      best = { x, y, side };
      bestCost = cost;
      blocked = covers > 0;
    }
  }
  if (blocked) {
    let nearest = Infinity;
    for (let y = EDGE; y <= mostY; y += STEP) {
      for (let x = EDGE; x <= mostX; x += STEP) {
        // From the pointer to the edge of the card.
        const far = Math.hypot(Math.max(x - at.x, 0, at.x - x - card.w), Math.max(y - at.y, 0, at.y - y - card.h));
        if (far < nearest && hidden(x, y) === 0) {
          nearest = far;
          best = { x, y, side: best.side };
        }
      }
    }
  }
  return best;
}
