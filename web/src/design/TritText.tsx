import { memo, useRef, type ReactNode } from 'react';
import { classes } from './classes';
import { WORD_TRITS, formatBase27, formatTrits, formatValue, type NumberFormat } from './number';
import './controls.css';

const NAMES: Record<string, string> = { '+': 't-plus', '0': 't-zero', '-': 't-minus', '~': 't-floating', '!': 't-conflict' };

export interface TritTextProps {
  /** A number, or ready-made trits such as "+0-~!" for wires. */
  value: number | string;
  width?: number;
  /** Space after every so many trits; 0 for none. */
  group?: number;
  className?: string;
}

/** A value as coloured trits. The sign is the second cue beside the colour. */
export const TritText = memo(function TritText({ value, width = WORD_TRITS, group = 3, className }: TritTextProps) {
  const text = typeof value === 'number' ? formatTrits(value, width, group) : value;
  // Neighbours of the same level share one element, which keeps long memory listings light.
  const runs = text.match(/\++|0+|-+|~+|!+|\s+/g) ?? [];
  return (
    <span className={classes('trits', className)}>
      {runs.map((run, i) =>
        run[0] === ' ' ? (
          ' '
        ) : (
          <span key={i} className={NAMES[run[0]]}>
            {run}
          </span>
        ),
      )}
    </span>
  );
});

export interface ValueTextProps {
  value: number;
  width?: number;
  format?: NumberFormat;
  className?: string;
}

/** One value in the chosen notation; the tooltip shows it in all three. */
export const ValueText = memo(function ValueText({ value, width = WORD_TRITS, format = 'decimal', className }: ValueTextProps) {
  const tip = `${value.toLocaleString('en')}\n${formatTrits(value, width, 3)}\n0z${formatBase27(value, Math.ceil(width / 3))}`;
  return (
    <span className={classes('value', className)} data-tip={tip}>
      {format === 'trits' ? <TritText value={value} width={width} /> : formatValue(value, width, format)}
    </span>
  );
});

/** Marks its content with a gold underline that fades within a second whenever the value changes. */
export function Changed({ value, children, className }: { value: unknown; children: ReactNode; className?: string }) {
  const seen = useRef({ value, times: 0 });
  if (!Object.is(seen.current.value, value)) {
    seen.current = { value, times: seen.current.times + 1 };
  }
  const times = seen.current.times;
  return (
    <span key={times} className={classes(times > 0 && 'changed', className)}>
      {children}
    </span>
  );
}
