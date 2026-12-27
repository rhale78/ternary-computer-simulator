import type { ReactNode } from 'react';
import { classes } from './classes';

export interface SlotProps {
  /** Room for so many digits. */
  ch: number;
  /** Numbers stand at the end of their room, as in a column; words begin at the start. */
  align?: 'start' | 'end';
  className?: string;
  children?: ReactNode;
}

/** Room of fixed width for a live value, so that the text behind it stays where it is. */
export const Slot = ({ ch, align = 'start', className, children }: SlotProps) => (
  <span className={classes('slot', align === 'end' && 'slot-end', className)} style={{ width: `${ch}ch` }}>
    {children}
  </span>
);
