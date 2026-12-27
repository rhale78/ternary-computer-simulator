import { useRef, type KeyboardEvent } from 'react';
import { classes } from '../design/classes';
import type { Trit } from '../net/protocol';

const POSITIONS = [
  { level: 1, label: '+' },
  { level: 0, label: '0' },
  { level: -1, label: '-' },
  { level: null, label: 'open' },
] as const;

interface SwitchProps {
  /** The contact it is wired to, for example "A3". */
  name: string;
  level: Trit | null;
  /** A push button: the level lasts as long as it is pressed. */
  springs: boolean;
  disabled: boolean;
  onMove: (level: Trit | null) => void;
}

/** A switch with three positions, or no wire at all. One stop for Tab; the arrow keys go along its positions. */
export function Switch({ name, level, springs, disabled, onMove }: SwitchProps) {
  /** Where the switch goes back to, while it is held. */
  const rest = useRef<{ level: Trit | null } | null>(null);

  const press = (next: Trit | null): void => {
    if (springs && !rest.current && next !== level) {
      rest.current = { level };
    }
    onMove(next);
  };
  const letGo = (): void => {
    if (rest.current) {
      const { level: back } = rest.current;
      rest.current = null;
      onMove(back);
    }
  };
  const key = (event: KeyboardEvent<HTMLButtonElement>, next: Trit | null): void => {
    const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
    if (step) {
      event.preventDefault();
      letGo();
      const all = [...event.currentTarget.parentElement!.querySelectorAll('button')];
      all[(all.indexOf(event.currentTarget) + step + all.length) % all.length].focus();
    } else if (event.key === ' ' || event.key === 'Enter') {
      event.preventDefault();
      if (!event.repeat) {
        press(next);
      }
    }
  };

  return (
    <div role="group" aria-label={`Switch at ${name}`} className="pin-switch">
      {POSITIONS.map((position) => (
        <button
          key={position.label}
          type="button"
          disabled={disabled}
          tabIndex={position.level === level ? 0 : -1}
          aria-pressed={position.level === level}
          aria-label={position.level === null ? `${name} not connected` : `${name} at ${position.label}`}
          className={classes(position.level === level && `is-${{ 1: 'plus', 0: 'zero', [-1]: 'minus', null: 'open' }[`${position.level}`]}`)}
          onPointerDown={(event) => {
            if (event.button === 0) {
              event.currentTarget.setPointerCapture(event.pointerId);
              press(position.level);
            }
          }}
          onPointerUp={letGo}
          onPointerCancel={letGo}
          onKeyDown={(event) => key(event, position.level)}
          onKeyUp={(event) => (event.key === ' ' || event.key === 'Enter' ? letGo() : undefined)}
          onBlur={letGo}
        >
          {position.label}
        </button>
      ))}
    </div>
  );
}
