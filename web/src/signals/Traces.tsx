import { useEffect, useMemo, useRef, type KeyboardEvent, type PointerEvent } from 'react';
import { TritText } from '../design';
import type { PictureBuffer } from '../screen/picture';
import { lineAfter } from './MiniScreen';
import { axisWords, FRAME_MS, framePath, frameSums, LINES, LINE_US, lineDots, meanPath, PICTURE_LINES, PICTURE_SHARE, rowOf, stepPath, TRACE_HEIGHT, TRACE_WIDTH } from './model';
import type { Beam, Span } from './SignalsView';

export const WIRES = ['RED', 'GREEN', 'BLUE'] as const;

interface Props {
  span: Span;
  buffer: PictureBuffer;
  version: number;
  line: number;
  /** Part of the time on show, 0 to 1. */
  at: number;
  beam: Beam | null;
  onAt: (at: number) => void;
  onLine: (line: number) => void;
  /** Shows the chosen line alone. */
  onOpen: () => void;
}

/** The screen of the oscilloscope: the strip of picture that is sent, the three colour voltages, SYNC, and the time below. */
export function Traces({ span, buffer, version, line, at, beam, onAt, onLine, onOpen }: Props) {
  const dots = useMemo(() => (span === 'line' ? lineDots(buffer, line) : null), [span, buffer, version, line]);
  const sums = useMemo(() => (span === 'frame' ? frameSums(buffer) : null), [span, buffer, version]);
  const pause = span === 'frame' ? PICTURE_LINES / LINES : line >= PICTURE_LINES ? 0 : PICTURE_SHARE;
  const marker = beam === null ? null : span === 'frame' ? (beam.line + beam.along) / LINES : beam.line === line ? beam.along : null;

  const place = (event: PointerEvent<HTMLDivElement>): number => {
    const box = event.currentTarget.getBoundingClientRect();
    return Math.max(0, Math.min(0.99999, (event.clientX - box.left) / box.width));
  };
  const press = (event: KeyboardEvent): void => {
    const step = (span === 'frame' ? 1 / LINES : PICTURE_SHARE / buffer.width) * (event.shiftKey ? 10 : 1);
    const next = event.key === 'ArrowLeft' ? at - step : event.key === 'ArrowRight' ? at + step : event.key === 'Home' ? 0 : event.key === 'End' ? 1 : null;
    const other = event.key === 'Home' || event.key === 'End' ? null : lineAfter(event.key, line);
    if (next !== null) {
      onAt(Math.max(0, Math.min(0.99999, next)));
    } else if (event.key === 'Enter' && span === 'frame') {
      onLine(Math.floor(at * LINES));
      onOpen();
    } else if (other !== null) {
      onLine(other);
    } else {
      return;
    }
    event.preventDefault();
  };

  return (
    <div className="signals-scope on-board">
      <div className="signals-names" aria-hidden="true">
        <span className="signals-strip-name">Picture</span>
        {WIRES.map((name) => (
          <span key={name} className="signals-name">
            <strong>{name}</strong>
            <i>0.7 V</i>
            <i>0 V</i>
          </span>
        ))}
        <span className="signals-name signals-name-sync">
          <strong>SYNC</strong>
          <TritText value="+" />
          <TritText value="0" />
          <TritText value="-" />
        </span>
      </div>
      <div
        className="signals-track"
        role="slider"
        tabIndex={0}
        aria-label={span === 'line' ? 'Place in the line' : 'Place in the frame'}
        aria-valuemin={0}
        aria-valuemax={span === 'line' ? LINE_US : FRAME_MS}
        aria-valuenow={at * (span === 'line' ? LINE_US : FRAME_MS)}
        aria-valuetext={span === 'line' ? `${(at * LINE_US).toFixed(2)} microseconds` : `line ${Math.floor(at * LINES)}`}
        onPointerMove={(event) => onAt(place(event))}
        onPointerDown={(event) => onAt(place(event))}
        onClick={() => {
          if (span === 'frame') {
            onLine(Math.floor(at * LINES));
            onOpen();
          }
        }}
        onKeyDown={press}
      >
        <span className="signals-pause" style={{ left: `${pause * 100}%` }} />
        <Strip span={span} buffer={buffer} version={version} line={line} />
        {WIRES.map((name, wire) => (
          <svg key={name} className="signals-trace" viewBox={`0 -1 ${TRACE_WIDTH} ${TRACE_HEIGHT + 2}`} preserveAspectRatio="none" aria-hidden="true">
            <path className="signals-grid" d={`M0 0H${TRACE_WIDTH}M0 ${TRACE_HEIGHT / 2}H${TRACE_WIDTH}M0 ${TRACE_HEIGHT}H${TRACE_WIDTH}`} />
            {sums ? (
              <>
                <path className="signals-room" d={framePath(sums, wire)} />
                <path className="signals-line-path" d={`${meanPath(sums, wire)}V${TRACE_HEIGHT}H${TRACE_WIDTH}`} />
              </>
            ) : (
              <path className="signals-line-path" d={stepPath(dots, wire)} />
            )}
          </svg>
        ))}
        <Sync span={span} line={line} />
        <span className="signals-cursor" style={{ left: `${at * 100}%` }} />
        <span className="signals-beam" hidden={marker === null} style={{ left: `${(marker ?? 0) * 100}%` }}>
          <b>beam</b>
        </span>
      </div>
      <Axis span={span} pause={pause} />
    </div>
  );
}

/** The dots that this time carries, in their colours. A whole frame lies on its side: every line of the picture is one column. */
function Strip({ span, buffer, version, line }: Pick<Props, 'span' | 'buffer' | 'version' | 'line'>) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const pen = canvas.current?.getContext('2d', { alpha: false });
    if (!canvas.current || !pen) {
      return;
    }
    const { width, height, pixels } = buffer;
    if (span === 'line') {
      canvas.current.width = width;
      canvas.current.height = 1;
      const from = rowOf(Math.min(line, PICTURE_LINES - 1), height) * width;
      const row = line < PICTURE_LINES ? pixels.slice(from, from + width) : new Uint32Array(width).fill(0xff000000);
      pen.putImageData(new ImageData(new Uint8ClampedArray(row.buffer), width, 1), 0, 0);
      return;
    }
    const turned = new Uint32Array(PICTURE_LINES * width);
    for (let column = 0; column < PICTURE_LINES; column++) {
      const from = rowOf(column, height) * width;
      for (let x = 0; x < width; x++) {
        turned[x * PICTURE_LINES + column] = pixels[from + x];
      }
    }
    canvas.current.width = PICTURE_LINES;
    canvas.current.height = width;
    pen.putImageData(new ImageData(new Uint8ClampedArray(turned.buffer), PICTURE_LINES, width), 0, 0);
  }, [span, buffer, version, line]);
  return (
    <div className="signals-strip">
      <canvas ref={canvas} className={span === 'line' ? 'signals-strip-line' : undefined} style={{ width: `${(span === 'line' ? PICTURE_SHARE : PICTURE_LINES / LINES) * 100}%` }} aria-hidden="true" />
    </div>
  );
}

/** One trit, so it is drawn like every single trit of the program: at three heights and in the colours of the levels. */
function Sync({ span, line }: { span: Span; line: number }) {
  const end = (PICTURE_LINES / LINES) * TRACE_WIDTH;
  const seen = PICTURE_SHARE * TRACE_WIDTH;
  return (
    <svg className="signals-trace signals-sync" viewBox={`0 -1 ${TRACE_WIDTH} ${TRACE_HEIGHT + 2}`} preserveAspectRatio="none" aria-hidden="true">
      {span === 'frame' ? (
        <>
          <rect className="signals-dense" x={0} y={13} width={end} height={13} />
          <path className="signals-edge" d={`M${end} 13V0`} />
          <path className="signals-plus" d={`M${end} 0H${TRACE_WIDTH}`} />
        </>
      ) : line >= PICTURE_LINES ? (
        <path className="signals-plus" d={`M0 0H${TRACE_WIDTH}`} />
      ) : (
        <>
          <path className="signals-zero" d={`M0 13H${seen}`} />
          <path className="signals-edge" d={`M${seen} 13V26`} />
          <path className="signals-minus" d={`M${seen} 26H${TRACE_WIDTH}`} />
        </>
      )}
    </svg>
  );
}

function Axis({ span, pause }: { span: Span; pause: number }) {
  const [length, step, unit] = span === 'line' ? [LINE_US, 5, 'µs'] : [FRAME_MS, 2, 'ms'];
  const ticks = Array.from({ length: Math.floor(length / step) + 1 }, (_, i) => i * step);
  const words = axisWords(span, pause);
  return (
    <div className="signals-axis" aria-hidden="true">
      {ticks.map((tick) => (
        <span key={tick} className="signals-tick" style={{ left: `${(tick / length) * 100}%` }}>
          {tick === 0 ? `0 ${unit}` : tick}
        </span>
      ))}
      <span className="signals-part" style={{ left: 0, width: `calc(${pause * 100}% - 40px)` }}>
        {words[0]}
      </span>
      <span className="signals-part signals-part-pause" style={pause === 0 ? { left: 0 } : undefined}>
        {words[1]}
      </span>
    </div>
  );
}
