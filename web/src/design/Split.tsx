import { Children, Fragment, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react';
import { classes } from './classes';
import { moveBorder } from './splitSizes';
import './controls.css';

export interface SplitProps {
  /** row: side by side. column: on top of each other. */
  direction?: 'row' | 'column';
  /** Shares that add up to 1. Leave out to let the component keep them. */
  sizes?: readonly number[];
  onSizes?: (sizes: number[]) => void;
  /** Smallest share a pane can get. */
  min?: number;
  className?: string;
  children: ReactNode;
}

/** Panes with borders that can be dragged, moved with the arrow keys, and reset with a double click. */
export function Split({ direction = 'row', sizes, onSizes, min = 0.12, className, children }: SplitProps) {
  const panes = Children.toArray(children);
  const box = useRef<HTMLDivElement>(null);
  const [own, setOwn] = useState<readonly number[]>([]);
  const equal = panes.map(() => 1 / panes.length);
  const given = sizes ?? own;
  const now = given.length === panes.length ? given : equal;

  const change = (next: number[]): void => {
    setOwn(next);
    onSizes?.(next);
  };
  const drag = (index: number, event: PointerEvent<HTMLDivElement>): void => {
    const handle = event.currentTarget;
    if (!handle.hasPointerCapture(event.pointerId) || !box.current) {
      return;
    }
    const area = box.current.getBoundingClientRect();
    const at = direction === 'row' ? (event.clientX - area.left) / area.width : (event.clientY - area.top) / area.height;
    const before = now.slice(0, index + 1).reduce((sum, size) => sum + size, 0);
    change(moveBorder(now, index, at - before, min));
  };
  const press = (index: number, event: KeyboardEvent): void => {
    const back = direction === 'row' ? 'ArrowLeft' : 'ArrowUp';
    const forward = direction === 'row' ? 'ArrowRight' : 'ArrowDown';
    if (event.key === back || event.key === forward) {
      event.preventDefault();
      change(moveBorder(now, index, event.key === back ? -0.02 : 0.02, min));
    }
  };

  const tracks = now.map((size) => `minmax(0, ${size}fr)`).join(' 1px ');
  return (
    <div
      ref={box}
      className={classes('split', `split-${direction}`, className)}
      style={direction === 'row' ? { gridTemplateColumns: tracks } : { gridTemplateRows: tracks }}
    >
      {panes.map((pane, i) => (
        <Fragment key={i}>
          {i > 0 && (
            <div
              role="separator"
              tabIndex={0}
              aria-label="Border between panes"
              aria-orientation={direction === 'row' ? 'vertical' : 'horizontal'}
              aria-valuenow={Math.round(now.slice(0, i).reduce((sum, size) => sum + size, 0) * 100)}
              className="split-border"
              onPointerDown={(event) => event.currentTarget.setPointerCapture(event.pointerId)}
              onPointerMove={(event) => drag(i - 1, event)}
              onDoubleClick={() => change(equal)}
              onKeyDown={(event) => press(i - 1, event)}
            />
          )}
          <div className="split-pane">{pane}</div>
        </Fragment>
      ))}
    </div>
  );
}
