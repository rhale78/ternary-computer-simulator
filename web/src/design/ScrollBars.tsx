import { useEffect, useLayoutEffect, useRef, type PointerEvent } from 'react';
import { CornersOutIcon } from '@phosphor-icons/react/dist/csr/CornersOut';
import { MinusIcon } from '@phosphor-icons/react/dist/csr/Minus';
import { PlusIcon } from '@phosphor-icons/react/dist/csr/Plus';
import { IconButton } from './Button';
import { dragged, thumb, type Box, type Span } from './pan';
import './controls.css';

/** A drawing that can be larger than its pane. Everything is in units of the drawing. */
export interface ScrollPane {
  /** What the pane shows, or null while there is no drawing. */
  seen: () => Box | null;
  /** What there is to see. */
  all: () => Box;
  /** Moves the upper left corner. */
  to: (x: number, y: number) => void;
  /** For a drawing that moves without React: calls back after every move. */
  watch?: (moved: () => void) => () => void;
}

const AXES = ['across', 'down'] as const;
type Axis = (typeof AXES)[number];
const spanOf = (box: Box, axis: Axis): Span => (axis === 'across' ? { from: box.x, to: box.x + box.width } : { from: box.y, to: box.y + box.height });
/** A click beside the thumb moves by almost a window, so that a little of the old picture stays in sight. */
const PAGE = 0.9;

/**
 * Scroll bars along the right and the lower edge. They are there only while something is out of sight. The keys of the
 * drawing itself move it as well, so the bars are no stops for Tab.
 */
export function ScrollBars({ pane, label, axes = AXES }: { pane: ScrollPane; label: string; axes?: readonly Axis[] }) {
  const tracks = useRef<Record<Axis, HTMLDivElement | null>>({ across: null, down: null });
  const latest = useRef(pane);
  latest.current = pane;
  const drag = useRef<{ axis: Axis; start: number; all: Span; seen: Span; other: number } | null>(null);

  const paint = useRef(() => {
    const seen = latest.current.seen();
    for (const axis of AXES) {
      const track = tracks.current[axis];
      const handle = track?.firstElementChild as HTMLElement | null | undefined;
      if (!track || !handle) {
        continue;
      }
      const length = axis === 'across' ? track.clientWidth : track.clientHeight;
      // While it is pulled the ends stay where they were, even if the drawing opens something larger meanwhile.
      const held = drag.current?.axis === axis ? drag.current.all : null;
      const all = seen && (held ?? spanOf(latest.current.all(), axis));
      const place = seen && all && length > 0 ? thumb(all, spanOf(seen, axis), length) : null;
      track.classList.toggle('scroll-idle', place === null);
      if (place && seen && all) {
        handle.style.transform = axis === 'across' ? `translateX(${place.at}px)` : `translateY(${place.at}px)`;
        handle.style[axis === 'across' ? 'width' : 'height'] = `${place.size}px`;
        track.setAttribute('aria-valuenow', String(Math.round((place.at / Math.max(1, length - place.size)) * 100)));
      }
    }
  });

  useLayoutEffect(() => paint.current());
  useEffect(() => {
    const again = (): void => paint.current();
    const observer = new ResizeObserver(again);
    AXES.forEach((axis) => tracks.current[axis] && observer.observe(tracks.current[axis]));
    const stop = pane.watch?.(again);
    return () => {
      observer.disconnect();
      stop?.();
    };
  }, [pane.watch]);

  const move = (axis: Axis, from: number, other: number): void => {
    latest.current.to(axis === 'across' ? from : other, axis === 'across' ? other : from);
    paint.current();
  };
  const down = (axis: Axis) => (event: PointerEvent<HTMLDivElement>) => {
    const track = event.currentTarget;
    const seen = latest.current.seen();
    if (event.button !== 0 || !seen) {
      return;
    }
    // The drawing keeps the focus, and with it its keys.
    event.preventDefault();
    event.stopPropagation();
    const span = spanOf(seen, axis);
    const all = spanOf(latest.current.all(), axis);
    const other = axis === 'across' ? seen.y : seen.x;
    const box = track.getBoundingClientRect();
    const at = axis === 'across' ? event.clientX - box.left : event.clientY - box.top;
    const place = thumb(all, span, axis === 'across' ? box.width : box.height);
    if (place && (at < place.at || at > place.at + place.size)) {
      const page = (span.to - span.from) * PAGE * (at < place.at ? -1 : 1);
      const least = Math.min(all.from, span.from);
      const most = Math.max(all.to, span.to) - (span.to - span.from);
      move(axis, Math.min(most, Math.max(least, span.from + page)), other);
      return;
    }
    track.setPointerCapture(event.pointerId);
    drag.current = { axis, start: axis === 'across' ? event.clientX : event.clientY, all: { from: Math.min(all.from, span.from), to: Math.max(all.to, span.to) }, seen: span, other };
  };
  const pull = (event: PointerEvent<HTMLDivElement>): void => {
    const held = drag.current;
    if (held) {
      const track = event.currentTarget;
      const by = (held.axis === 'across' ? event.clientX : event.clientY) - held.start;
      move(held.axis, dragged(held.all, held.seen, held.axis === 'across' ? track.clientWidth : track.clientHeight, by), held.other);
    }
  };
  const drop = (): void => {
    drag.current = null;
    paint.current();
  };

  return axes.map((axis) => (
    <div
      key={axis}
      ref={(element) => {
        tracks.current[axis] = element;
      }}
      className={`scroll-track scroll-${axis} scroll-idle`}
      role="scrollbar"
      aria-label={`${label}, ${axis === 'across' ? 'left to right' : 'top to bottom'}`}
      aria-orientation={axis === 'across' ? 'horizontal' : 'vertical'}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={0}
      onPointerDown={down(axis)}
      onPointerMove={pull}
      onPointerUp={drop}
      onPointerCancel={drop}
    >
      <div className="scroll-thumb" />
    </div>
  ));
}

export interface ZoomKeysProps {
  /** Factor of one press; above 1 is closer. */
  onZoom: (factor: number) => void;
  onWhole: () => void;
  /** What "everything" is here. */
  whole: string;
  wholeTip?: string;
}

/** Smaller, larger, everything: the same three keys in the lower right corner of every drawing. */
export function ZoomKeys({ onZoom, onWhole, whole, wholeTip }: ZoomKeysProps) {
  return (
    <div className="zoom-keys" role="group" aria-label="Size of the drawing">
      <IconButton size="s" label="Smaller" icon={<MinusIcon size={14} />} onClick={() => onZoom(0.8)} />
      <IconButton size="s" label="Larger" icon={<PlusIcon size={14} />} onClick={() => onZoom(1.25)} />
      <IconButton size="s" label={whole} tip={wholeTip} icon={<CornersOutIcon size={16} />} onClick={onWhole} />
    </div>
  );
}
