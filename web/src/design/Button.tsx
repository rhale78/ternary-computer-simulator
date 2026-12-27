import type { ComponentProps, ReactNode } from 'react';
import { classes } from './classes';
import './controls.css';

export interface ButtonProps extends ComponentProps<'button'> {
  /** main: the one gold action of a place. quiet: no key cap until hovered. danger: destroys something. */
  variant?: 'plain' | 'main' | 'quiet' | 'danger';
  size?: 's' | 'm';
  icon?: ReactNode;
  /** For buttons that stay down. */
  pressed?: boolean;
  /** Shown on hover and on keyboard focus. */
  tip?: string;
}

export function Button({ variant = 'plain', size = 'm', icon, pressed, tip, className, children, ...rest }: ButtonProps) {
  return (
    <button
      type="button"
      {...rest}
      aria-pressed={pressed}
      data-tip={tip}
      className={classes('key', `key-${variant}`, `key-${size}`, children == null && 'key-square', className)}
    >
      {icon}
      {children}
    </button>
  );
}

export interface IconButtonProps extends Omit<ButtonProps, 'children' | 'icon'> {
  /** The accessible name, also the tooltip unless tip says more. */
  label: string;
  icon: ReactNode;
}

export function IconButton({ label, tip, variant = 'quiet', ...rest }: IconButtonProps) {
  return <Button {...rest} variant={variant} aria-label={label} tip={tip ?? label} />;
}
