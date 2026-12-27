import type { Rect } from './camera';

/** The box an arrow key goes to: the nearest one in that direction, where straying sideways costs more than distance. */
export function neighbour(boxes: readonly Rect[], from: number, dx: number, dy: number): number {
  const a = boxes[from]!;
  let best = -1;
  let bestCost = Infinity;
  boxes.forEach((b, i) => {
    if (i === from) {
      return;
    }
    const x = b.x + b.w / 2 - (a.x + a.w / 2);
    const y = b.y + b.h / 2 - (a.y + a.h / 2);
    const ahead = x * dx + y * dy;
    const aside = Math.abs(x * dy) + Math.abs(y * dx);
    const cost = ahead + 2.5 * aside;
    // Within a wedge of about 75 degrees to each side; anything else belongs to another arrow key.
    if (ahead > 1e-9 && aside < ahead * 3.7 && cost < bestCost) {
      best = i;
      bestCost = cost;
    }
  });
  return best;
}
