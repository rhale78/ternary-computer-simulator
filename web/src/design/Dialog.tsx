import { useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { XIcon } from '@phosphor-icons/react/dist/csr/X';
import { IconButton } from './Button';
import { classes } from './classes';
import './controls.css';

export interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  /** Buttons at the bottom, the main one last. */
  actions?: ReactNode;
  wide?: boolean;
  children: ReactNode;
}

/** Modal. Escape, the cross and a click beside it close it. */
export function Dialog({ open, onClose, title, actions, wide, children }: DialogProps) {
  const dialog = useRef<HTMLDialogElement>(null);
  // The content comes after the dialog is open: a field with autoFocus cannot take the focus in a closed one.
  // (2026-12-26: until then the cross always had it, and typing went nowhere.)
  const [shown, setShown] = useState(false);
  useLayoutEffect(() => {
    if (open && !dialog.current?.open) {
      dialog.current?.showModal();
    } else if (!open) {
      dialog.current?.close();
    }
    setShown(open);
  }, [open]);
  useLayoutEffect(() => {
    if (shown && !dialog.current?.contains(document.activeElement?.closest('.dialog-box') ?? null)) {
      dialog.current?.querySelector<HTMLElement>('button')?.focus();
    }
  }, [shown]);
  return (
    <dialog
      ref={dialog}
      aria-label={title}
      className={classes('dialog', 'on-film', wide && 'dialog-wide')}
      onClose={onClose}
      onPointerDown={(event) => {
        if (event.target === event.currentTarget) {
          event.currentTarget.close();
        }
      }}
    >
      {open && shown && (
        <div className="dialog-box">
          <header className="dialog-head">
            <h2>{title}</h2>
            <IconButton label="Close" icon={<XIcon size={16} />} onClick={() => dialog.current?.close()} />
          </header>
          <div className="dialog-body">{children}</div>
          {actions && <footer className="dialog-actions">{actions}</footer>}
        </div>
      )}
    </dialog>
  );
}
