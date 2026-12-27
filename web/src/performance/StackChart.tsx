import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { GROUPS, stackPaths, total } from './model/causes';
import { niceMax } from './model/figures';

const HEIGHT = 190;
const LEFT = 30;
const RIGHT = 44;
const TOP = 10;
const BOTTOM = 20;
const TIP = 220;

interface Props {
  label: string;
  /** Per sample the height of each group, or null where nothing ran. */
  samples: (number[] | null)[];
  capacity: number;
  stepMs: number;
  /** What the right end of the chart is. */
  end: string;
  /** The first line of the tooltip for one sample. */
  describe: (index: number) => string;
}

/** Cycles per instruction over time, cut into their causes. The present is at the right. */
export function StackChart({ label, samples, capacity, stepMs, end, describe }: Props) {
  const id = useId();
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(400);
  const [index, setIndex] = useState<number | null>(null);
  useLayoutEffect(() => {
    const element = box.current;
    if (!element) {
      return undefined;
    }
    const observer = new ResizeObserver(() => setWidth(element.clientWidth));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const plotWidth = Math.max(80, width - LEFT - RIGHT);
  const plotHeight = HEIGHT - TOP - BOTTOM;
  const max = niceMax(Math.max(1, ...samples.map((sample) => (sample ? total(sample) : 0))));
  const yOf = (value: number): number => Math.round(TOP + plotHeight - (value / max) * plotHeight);
  const newest = samples[samples.length - 1] ?? null;
  const shown = index !== null && index < samples.length ? index : null;
  const at = shown === null ? null : samples[shown];
  const x = shown === null ? 0 : LEFT + ((capacity - samples.length + shown + 0.5) * plotWidth) / capacity;

  const point = (event: PointerEvent): void => {
    const from = event.clientX - event.currentTarget.getBoundingClientRect().left - LEFT;
    const i = Math.floor((from / plotWidth) * capacity) - (capacity - samples.length);
    setIndex(i >= 0 && i < samples.length ? i : null);
  };
  const press = (event: KeyboardEvent): void => {
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      event.preventDefault();
      setIndex((old) => Math.max(0, Math.min(samples.length - 1, (old ?? samples.length) + (event.key === 'ArrowLeft' ? -1 : 1))));
    }
  };
  return (
    <div ref={box} className="stack-chart">
      <svg width={width} height={HEIGHT} role="img" aria-label={label} aria-describedby={`${id}-now`} tabIndex={0} onPointerMove={point} onPointerLeave={() => setIndex(null)} onKeyDown={press} onBlur={() => setIndex(null)}>
        {[0, max / 2, max].map((tick) => (
          <g key={tick}>
            <line className="chart-grid" x1={LEFT} x2={LEFT + plotWidth} y1={yOf(tick)} y2={yOf(tick)} />
            <text className="chart-tick" x={LEFT - 6} y={yOf(tick) + 4} textAnchor="end">
              {tick}
            </text>
          </g>
        ))}
        <text className="chart-tick" x={LEFT} y={HEIGHT - 4}>
          {Math.round((capacity * stepMs) / 1000)} s {end === 'now' ? 'ago' : 'before'}
        </text>
        <text className="chart-tick" x={LEFT + plotWidth} y={HEIGHT - 4} textAnchor="end">
          {end}
        </text>
        <g transform={`translate(${LEFT} ${TOP})`} shapeRendering="crispEdges">
          {stackPaths(samples, capacity, plotWidth, plotHeight, max).map((path, i) => path && <path key={GROUPS[i].id} d={path} fill={GROUPS[i].color} />)}
        </g>
        {newest !== null && (
          <text className="chart-value" x={LEFT + plotWidth + 6} y={yOf(total(newest)) + 4}>
            {total(newest).toFixed(2)}
          </text>
        )}
        {shown !== null && <line className="chart-cross" x1={x} x2={x} y1={TOP} y2={TOP + plotHeight} />}
      </svg>
      <div id={`${id}-now`} className="chart-tip" role="status" hidden={shown === null} style={shown === null ? undefined : { left: x + TIP + 10 < width ? x + 10 : Math.max(0, x - TIP - 10), width: TIP }}>
        {shown !== null && describe(shown)}
        {at && (
          <ul>
            {GROUPS.map(({ id: group, name, color }, i) => ({ group, name, color, value: at[i] }))
              .filter(({ value }) => value >= 0.005)
              .reverse()
              .map(({ group, name, color, value }) => (
                <li key={group}>
                  <i style={{ background: color }} />
                  <span>{name}</span>
                  <b>{value.toFixed(2)}</b>
                </li>
              ))}
          </ul>
        )}
      </div>
    </div>
  );
}
