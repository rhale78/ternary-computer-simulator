/** Moving over drawings that are larger than their pane: scroll bars, zoom and the mouse wheel mean the same everywhere. */

export interface Span {
  from: number;
  to: number;
}

export interface Size {
  width: number;
  height: number;
}

export interface Box extends Size {
  x: number;
  y: number;
}

/** What the mouse wheel does over a drawing. Shift moves sideways and Ctrl zooms in both cases. */
export type Wheel = 'zoom' | 'scroll';

/** The smallest thumb a hand can grip, in pixels. */
const GRIP = 28;

/** All there is, and also what is seen beyond its edge. */
const reach = (all: Span, seen: Span): Span => ({ from: Math.min(all.from, seen.from), to: Math.max(all.to, seen.to) });

/** Place and size of the thumb on a track of some pixels, or null when everything is seen. */
export function thumb(all: Span, seen: Span, track: number): { at: number; size: number } | null {
  const { from, to } = reach(all, seen);
  const share = (seen.to - seen.from) / (to - from);
  if (!(share < 0.995)) {
    return null;
  }
  const size = Math.min(track, Math.max(GRIP, track * share));
  return { at: ((seen.from - from) / (to - from - (seen.to - seen.from))) * (track - size), size };
}

/** Where the window begins after its thumb was pulled by some pixels. */
export function dragged(all: Span, seen: Span, track: number, by: number): number {
  const { from, to } = reach(all, seen);
  const now = thumb(all, seen, track);
  const room = to - from - (seen.to - seen.from);
  if (!now || track <= now.size) {
    return seen.from;
  }
  return Math.min(from + room, Math.max(from, seen.from + (by / (track - now.size)) * room));
}

/** Keeps a window on its sheet. What is smaller than the window stands in its middle. */
export function held(view: Box, sheet: Size): Box {
  const along = (at: number, size: number, whole: number): number => (size >= whole ? (whole - size) / 2 : Math.min(whole - size, Math.max(0, at)));
  return { ...view, x: along(view.x, view.width, sheet.width), y: along(view.y, view.height, sheet.height) };
}

/** The window that shows the whole sheet. */
export function fitted(pane: Size, sheet: Size): Box {
  const units = Math.max(sheet.width / pane.width, sheet.height / pane.height);
  return held({ x: 0, y: 0, width: pane.width * units, height: pane.height * units }, sheet);
}

/** The first window: the whole sheet, unless a unit of it would then get less than `least` pixels. */
export function begun(pane: Size, sheet: Size, least: number): Box {
  const whole = fitted(pane, sheet);
  return pane.width / whole.width >= least ? whole : held({ x: 0, y: 0, width: pane.width / least, height: pane.height / least }, sheet);
}

/** Zooms toward a place of the sheet. `most` tells how much larger than the whole sheet it may get. */
export function zoomed(view: Box, factor: number, at: { x: number; y: number }, pane: Size, sheet: Size, most: number): Box {
  const whole = fitted(pane, sheet);
  const width = Math.min(whole.width, Math.max(whole.width / most, view.width / factor));
  const by = width / view.width;
  return held({ x: at.x - (at.x - view.x) * by, y: at.y - (at.y - view.y) * by, width, height: view.height * by }, sheet);
}

/** The window after its pane got another size. */
export function resized(view: Box, before: Size, after: Size, sheet: Size): Box {
  if (view.width >= fitted(before, sheet).width * 0.999) {
    return fitted(after, sheet);
  }
  const units = Math.min(view.width / before.width, fitted(after, sheet).width / after.width);
  const [width, height] = [after.width * units, after.height * units];
  return held({ x: view.x + (view.width - width) / 2, y: view.y + (view.height - height) / 2, width, height }, sheet);
}

/** The same window when it already shows a place, or else one with that place in the middle. */
export function showing(view: Box, [x, y]: readonly [number, number], sheet: Size): Box {
  const inside = x >= view.x && x <= view.x + view.width && y >= view.y && y <= view.y + view.height;
  return inside ? view : held({ ...view, x: x - view.width / 2, y: y - view.height / 2 }, sheet);
}

const LINE = 33;
/** One notch of a mouse wheel changes the scale by about a quarter. */
const NOTCH = 0.0022;
const PINCH = 0.01;
const MOST_PINCH = 0.25;

type Turn = Pick<WheelEvent, 'deltaX' | 'deltaY' | 'deltaMode' | 'ctrlKey' | 'metaKey' | 'shiftKey'>;

/** What a turn of the wheel asks for: a zoom (the logarithm of the factor), or a way in pixels to the right and down. */
export function turned(event: Turn, wheel: Wheel, page: number): { zoom: number; pinch?: true } | { x: number; y: number } {
  const unit = event.deltaMode === 1 ? LINE : event.deltaMode === 2 ? page : 1;
  if (event.ctrlKey || event.metaKey) {
    return { zoom: Math.max(-MOST_PINCH, Math.min(MOST_PINCH, -event.deltaY * unit * PINCH)), pinch: true };
  }
  if (event.shiftKey) {
    return { x: (event.deltaX || event.deltaY) * unit, y: 0 };
  }
  return wheel === 'scroll' ? { x: event.deltaX * unit, y: event.deltaY * unit } : { zoom: -event.deltaY * unit * NOTCH };
}
