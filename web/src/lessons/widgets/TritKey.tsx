import { classes, TritText } from '../../design';
import { nextLevel, SIGNS, type Level } from './logic';

const WORDS: Record<string, string> = { '-': 'minus', '0': 'zero', '+': 'plus' };

export interface TritKeyProps {
  value: Level;
  onChange: (value: Level) => void;
  /** What this trit is, for screen readers. */
  label: string;
  /** Yes-or-no signals have no zero. */
  binary?: boolean;
  className?: string;
}

/** A trit to click on. The keys +, 0 and - set it directly. */
export function TritKey({ value, onChange, label, binary, className }: TritKeyProps) {
  const next = binary ? ((value === 1 ? -1 : 1) as Level) : nextLevel(value);
  return (
    <button
      type="button"
      className={classes('key', 'trit-key', className)}
      aria-label={`${label}: ${WORDS[SIGNS[value]]}`}
      onClick={() => onChange(next)}
      onKeyDown={(event) => {
        const typed = event.key === '+' || event.key === '=' ? 1 : event.key === '-' ? -1 : event.key === '0' && !binary ? 0 : null;
        if (typed !== null) {
          event.preventDefault();
          onChange(typed);
        }
      }}
    >
      <TritText value={SIGNS[value]} />
    </button>
  );
}
