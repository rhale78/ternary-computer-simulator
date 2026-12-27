import { useEffect, useRef, type KeyboardEvent, type PointerEvent } from 'react';
import type { PictureBuffer } from '../screen/picture';
import { LINES } from './model';
import type { Beam } from './SignalsView';

interface Props {
  buffer: PictureBuffer;
  version: number;
  line: number;
  /** Null while it is too fast to be seen. */
  beam: Beam | null;
  onLine: (line: number) => void;
}

/** Everything the beam passes in a frame: the picture, and beside and below it the pauses. A click chooses a line. */
export function MiniScreen({ buffer, version, line, beam, onLine }: Props) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const target = canvas.current;
    if (target) {
      target.width = buffer.width;
      target.height = buffer.height;
      const bytes = new Uint8ClampedArray(buffer.pixels.buffer);
      target.getContext('2d', { alpha: false })?.putImageData(new ImageData(bytes, buffer.width, buffer.height), 0, 0);
    }
  }, [buffer, version]);

  const point = (event: PointerEvent<HTMLDivElement>): void => {
    if (event.buttons === 1) {
      const box = event.currentTarget.getBoundingClientRect();
      onLine(Math.floor(((event.clientY - box.top) / box.height) * LINES));
    }
  };
  const press = (event: KeyboardEvent): void => {
    const next = lineAfter(event.key, line);
    if (next !== null) {
      event.preventDefault();
      onLine(next);
    }
  };
  return (
    <div
      className="signals-raster on-board"
      role="slider"
      tabIndex={0}
      aria-label="Line"
      aria-orientation="vertical"
      aria-valuemin={0}
      aria-valuemax={LINES - 1}
      aria-valuenow={line}
      onPointerDown={(event) => {
        event.currentTarget.setPointerCapture(event.pointerId);
        point(event);
      }}
      onPointerMove={point}
      onKeyDown={press}
    >
      <canvas ref={canvas} aria-hidden="true" />
      <span className="signals-raster-line" style={{ top: `${((line + 0.5) / LINES) * 100}%` }} />
      <span className="signals-raster-beam" hidden={beam === null} style={beam ? { left: `${beam.along * 100}%`, top: `${((beam.line + 0.5) / LINES) * 100}%` } : undefined} />
    </div>
  );
}

/** Up and down by a line, the page keys by 25; Home and End go to the ends. */
export function lineAfter(key: string, line: number): number | null {
  const steps: Record<string, number> = { ArrowUp: -1, ArrowDown: 1, PageUp: -25, PageDown: 25, Home: -LINES, End: LINES };
  return key in steps ? Math.max(0, Math.min(LINES - 1, line + steps[key])) : null;
}
