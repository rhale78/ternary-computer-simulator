import { useId, type ReactNode } from 'react';
import { classes } from './classes';
import './controls.css';

export interface Option<T extends string | number> {
  value: T;
  label: ReactNode;
  tip?: string;
  disabled?: boolean;
}

export interface ChoiceProps<T extends string | number> {
  /** Accessible name of the group. */
  label: string;
  value: T;
  onChange: (value: T) => void;
  options: readonly Option<T>[];
  size?: 's' | 'm';
  className?: string;
}

/** A few options side by side, exactly one chosen. Arrow keys move, as in every radio group. */
export function Choice<T extends string | number>({ label, value, onChange, options, size = 'm', className }: ChoiceProps<T>) {
  const name = useId();
  return (
    <div role="radiogroup" aria-label={label} className={classes('choice', `choice-${size}`, className)}>
      {options.map((option) => (
        <label key={option.value} data-tip={option.tip}>
          <input
            type="radio"
            name={name}
            checked={option.value === value}
            disabled={option.disabled}
            onChange={() => onChange(option.value)}
          />
          <span>{option.label}</span>
        </label>
      ))}
    </div>
  );
}

export interface SelectProps<T extends string | number> {
  label: string;
  value: T;
  onChange: (value: T) => void;
  options: readonly { value: T; label: string; disabled?: boolean }[];
  /** Show the label in front instead of only naming the control for screen readers. */
  showLabel?: boolean;
  size?: 's' | 'm';
  className?: string;
}

export function Select<T extends string | number>({ label, value, onChange, options, showLabel, size = 'm', className }: SelectProps<T>) {
  const choose = (text: string): void => {
    const option = options.find((candidate) => String(candidate.value) === text);
    if (option) {
      onChange(option.value);
    }
  };
  const select = (
    <select
      className={classes('field', 'select', `field-${size}`, !showLabel && className)}
      aria-label={showLabel ? undefined : label}
      value={value}
      onChange={(event) => choose(event.target.value)}
    >
      {options.map((option) => (
        <option key={option.value} value={option.value} disabled={option.disabled}>
          {option.label}
        </option>
      ))}
    </select>
  );
  return showLabel ? (
    <label className={classes('labelled', className)}>
      {label}
      {select}
    </label>
  ) : (
    select
  );
}
