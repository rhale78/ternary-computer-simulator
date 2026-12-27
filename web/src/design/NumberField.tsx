import { useId, useState, type KeyboardEvent } from 'react';
import { classes } from './classes';
import { WORD_TRITS, formatValue, maxOf, parseNumber, type NumberFormat } from './number';
import './controls.css';

export interface NumberFieldProps {
  label: string;
  value: number;
  /** Called with a valid number after Enter, after leaving the field, and for the arrow keys. */
  onChange: (value: number) => void;
  /** Trits the number may have; decides the range unless min and max do. */
  width?: number;
  min?: number;
  max?: number;
  format?: NumberFormat;
  showLabel?: boolean;
  /** Understands more than numbers, for example symbol names. Return null when it is not known. */
  resolve?: (text: string) => number | null;
  size?: 's' | 'm';
  autoFocus?: boolean;
  disabled?: boolean;
  className?: string;
}

/** Accepts 42, 0t1T0, 0t+-0, 0z01M, 0x1F and 'x'. Enter commits, Escape goes back, up and down count. */
export function NumberField(props: NumberFieldProps) {
  const { label, value, onChange, width = WORD_TRITS, format = 'decimal', showLabel, resolve, size = 'm', className } = props;
  const min = props.min ?? -maxOf(width);
  const max = props.max ?? maxOf(width);
  const id = useId();
  const [draft, setDraft] = useState<string | null>(null);

  const read = (text: string): number | string => {
    const number = parseNumber(text) ?? resolve?.(text.trim()) ?? null;
    if (number === null) {
      return 'Type a number such as 42, 0t1T0, 0z01M or 0x1F.';
    }
    return number < min || number > max ? `Must lie between ${min.toLocaleString('en')} and ${max.toLocaleString('en')}.` : number;
  };
  const result = draft === null ? value : read(draft);
  const problem = typeof result === 'string' ? result : null;

  const commit = (): void => {
    if (draft !== null && typeof result === 'number') {
      setDraft(null);
      if (result !== value) {
        onChange(result);
      }
    }
  };
  const press = (event: KeyboardEvent): void => {
    const step = event.key === 'ArrowUp' ? 1 : event.key === 'ArrowDown' ? -1 : 0;
    if (event.key === 'Enter') {
      commit();
    } else if (event.key === 'Escape' && draft !== null) {
      event.stopPropagation();
      setDraft(null);
    } else if (step !== 0 && typeof result === 'number') {
      event.preventDefault();
      setDraft(null);
      onChange(Math.max(min, Math.min(max, result + step)));
    }
  };

  const field = (
    <span className={classes('number-field', !showLabel && className)}>
      <input
        id={id}
        className={classes('field', 'code', `field-${size}`)}
        aria-label={showLabel ? undefined : label}
        aria-invalid={problem !== null}
        aria-describedby={problem ? `${id}-problem` : undefined}
        value={draft ?? formatValue(value, width, format, true)}
        disabled={props.disabled}
        autoFocus={props.autoFocus}
        spellCheck={false}
        autoComplete="off"
        onChange={(event) => setDraft(event.target.value)}
        onFocus={(event) => event.target.select()}
        onBlur={() => (problem ? setDraft(null) : commit())}
        onKeyDown={press}
      />
      {problem && (
        <span id={`${id}-problem`} role="alert" className="field-problem">
          {problem}
        </span>
      )}
    </span>
  );
  return showLabel ? (
    <label className={classes('labelled', className)}>
      {label}
      {field}
    </label>
  ) : (
    field
  );
}
