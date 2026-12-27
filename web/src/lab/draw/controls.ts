import type { Part } from '../model/circuit';
import type { PartLibrary } from '../model/library';

/** What a click at some place of an instrument sets it to, or null where there is nothing to press. */
export function pressed(library: PartLibrary, part: Part, value: number, x: number, y: number): number | null {
  const shape = library.shape(part);
  const left = shape.pins.some((pin) => pin.side === 'W') ? 10 : 0;
  const px = x - part.x - left;
  const py = y - part.y;
  switch (part.type) {
    case 'switch':
      return py >= 6 && py <= 34 && px >= 2 && px <= 68 ? Math.max(-1, Math.min(1, Math.floor((px - 5) / 20) - 1)) : null;
    case 'toggle':
      return py >= 6 && py <= 34 && px >= 2 && px <= 48 ? (value > 0 ? -1 : 1) : null;
    case 'button':
      return Math.hypot(px - 20, py - 20) <= 15 ? 1 : null;
    case 'number': {
      const middle = part.mirror ? 40 : 30;
      if (Math.abs(px - middle) > 16) {
        return null;
      }
      return py >= 3 && py <= 23 ? Math.min(13, value + 1) : py >= 57 && py <= 77 ? Math.max(-13, value - 1) : null;
    }
    default:
      return null;
  }
}

/** The next position when a switch is worked from the keyboard. */
export function advanced(part: Part, value: number, back: boolean): number | null {
  switch (part.type) {
    case 'switch':
    case 'level':
      return back ? (value <= -1 ? 1 : value - 1) : value >= 1 ? -1 : value + 1;
    case 'toggle':
      return value > 0 ? -1 : 1;
    case 'number':
      return back ? Math.max(-13, value - 1) : Math.min(13, value + 1);
    default:
      return null;
  }
}
