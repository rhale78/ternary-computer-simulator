import { create } from 'zustand';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { Button, IconButton } from './Button';
import { classes } from './classes';
import './controls.css';

export interface ToastMessage {
  text: string;
  level?: 'info' | 'warning' | 'error';
  action?: { label: string; run: () => void };
  /** Stays until it is used or closed, or until the next message with the same word. */
  keep?: string;
}

/** Exported for the tests. */
export const useToasts = create<{ items: (ToastMessage & { id: number })[] }>(() => ({ items: [] }));
let nextId = 1;

const dismiss = (id: number): void => useToasts.setState((state) => ({ items: state.items.filter((item) => item.id !== id) }));

const MOST = 4;

/** Says what just happened. Errors stay until they are closed, everything else leaves by itself. */
export function toast(message: ToastMessage | string): void {
  const item = { ...(typeof message === 'string' ? { text: message } : message), id: nextId++ };
  useToasts.setState((state) => {
    const items = [...state.items.filter((other) => other.text !== item.text && (item.keep === undefined || other.keep !== item.keep)), item];
    const passing = items.filter((other) => other.keep === undefined);
    const tooMany = new Set(passing.slice(0, Math.max(0, items.length - MOST)));
    return { items: items.filter((other) => !tooMany.has(other)) };
  });
  if (item.level !== 'error' && item.keep === undefined) {
    setTimeout(() => dismiss(item.id), item.action ? 10_000 : 5000);
  }
}

/** Mounted once, by the app. */
export function ToastLayer() {
  const items = useToasts((state) => state.items);
  return (
    <div className="toasts" role="status" aria-live="polite">
      {items.map((item) => (
        <div key={item.id} className={classes('toast', 'on-film', item.level && `toast-${item.level}`)}>
          <span>{item.text}</span>
          {item.action && (
            <Button
              size="s"
              onClick={() => {
                item.action?.run();
                dismiss(item.id);
              }}
            >
              {item.action.label}
            </Button>
          )}
          <IconButton size="s" label="Close" icon={<XIcon size={14} />} onClick={() => dismiss(item.id)} />
        </div>
      ))}
    </div>
  );
}
