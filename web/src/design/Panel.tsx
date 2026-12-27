import type { ReactNode } from 'react';
import { classes } from './classes';
import './controls.css';

export interface PanelProps {
  title: ReactNode;
  /** Controls at the right end of the header. */
  actions?: ReactNode;
  ground?: 'film' | 'board';
  /** false when the content scrolls by itself or fills the panel, such as a canvas. */
  scroll?: boolean;
  /** Removes the padding around the content. */
  flush?: boolean;
  className?: string;
  children: ReactNode;
}

/** A sheet with a header. It fills the space its parent gives it. */
export function Panel({ title, actions, ground = 'film', scroll = true, flush = false, className, children }: PanelProps) {
  return (
    <section className={classes('panel', `on-${ground}`, className)}>
      <header className="panel-head">
        <h2>{title}</h2>
        {actions && <div className="panel-actions">{actions}</div>}
      </header>
      <div className={classes('panel-body', scroll && 'panel-scroll', !flush && 'panel-pad')}>{children}</div>
    </section>
  );
}

/** What to show where there is nothing to show yet: why, and what to do about it. */
export function Empty({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className="empty">
      <strong>{title}</strong>
      {children && <p>{children}</p>}
      {action}
    </div>
  );
}
