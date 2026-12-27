import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { flushSync } from 'react-dom';
import { CaretDownIcon } from '@phosphor-icons/react/dist/csr/CaretDown';
import { Button, type ButtonProps } from './Button';
import { classes } from './classes';
import { KeyHint } from './KeyHint';
import { place } from './place';
import './controls.css';

export type MenuItem =
  | {
      id: string;
      label: string;
      /** A second line that explains the item. */
      help?: string;
      keys?: string;
      checked?: boolean;
      disabled?: boolean;
      onSelect: () => void;
    }
  | 'line';

export interface PopoverProps extends Omit<ButtonProps, 'children' | 'content'> {
  /** What the button shows. */
  trigger?: ReactNode;
  /** Accessible name when the button shows only an icon. */
  label?: string;
  children: (close: () => void) => ReactNode;
  panelClass?: string;
  role?: 'menu' | 'dialog';
}

/** A button that opens a sheet beside itself. Escape and a click elsewhere close it. */
export function Popover({ trigger, label, children, panelClass, role = 'dialog', onKeyDown, ...button }: PopoverProps) {
  const id = useId();
  const opener = useRef<HTMLButtonElement>(null);
  const sheet = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const close = (): void => sheet.current?.hidePopover();
  const items = (): HTMLElement[] => [...(sheet.current?.querySelectorAll<HTMLElement>('[role^="menuitem"]:not(:disabled)') ?? [])];

  const moveInMenu = (event: KeyboardEvent): void => {
    if (role !== 'menu') {
      return;
    }
    const all = items();
    const at = all.indexOf(document.activeElement as HTMLElement);
    const next =
      event.key === 'ArrowDown' ? at + 1
      : event.key === 'ArrowUp' ? at - 1 + (at < 0 ? 1 : 0)
      : event.key === 'Home' ? 0
      : event.key === 'End' ? all.length - 1
      : event.key.length === 1 && /\S/.test(event.key) ? [...all.keys()].map((i) => (at + 1 + i) % all.length).find((i) => all[i].textContent?.toLowerCase().startsWith(event.key.toLowerCase()))
      : event.key === 'Tab' ? null
      : undefined;
    if (next === null) {
      close();
    } else if (next !== undefined && all.length > 0) {
      event.preventDefault();
      event.stopPropagation();
      all[(next + all.length) % all.length].focus();
    }
  };

  return (
    <>
      <Button
        {...button}
        ref={opener}
        aria-label={label}
        aria-haspopup={role}
        aria-expanded={open}
        popoverTarget={id}
        onKeyDown={(event) => {
          if (role === 'menu' && event.key === 'ArrowDown' && !open) {
            event.preventDefault();
            sheet.current?.showPopover();
          }
          onKeyDown?.(event);
        }}
      >
        {trigger}
      </Button>
      <div
        ref={sheet}
        id={id}
        popover="auto"
        role={role}
        aria-label={label ?? (typeof trigger === 'string' ? trigger : undefined)}
        className={classes('sheet', 'on-film', panelClass)}
        onKeyDown={moveInMenu}
        onToggle={(event) => {
          const nowOpen = event.newState === 'open';
          // At once, because the first item has to be there to get the focus.
          flushSync(() => setOpen(nowOpen));
          if (nowOpen && opener.current && sheet.current) {
            place(sheet.current, opener.current.getBoundingClientRect());
            const all = items();
            (all.find((item) => item.getAttribute('aria-checked') === 'true') ?? all[0])?.focus();
          }
        }}
      >
        {open && children(close)}
      </div>
    </>
  );
}

export interface MenuProps extends Omit<PopoverProps, 'children' | 'role'> {
  items: readonly MenuItem[];
}

export function Menu({ items, trigger, ...rest }: MenuProps) {
  return (
    <Popover
      {...rest}
      role="menu"
      trigger={
        trigger != null && (
          <>
            {trigger}
            <CaretDownIcon size={12} weight="bold" aria-hidden />
          </>
        )
      }
    >
      {(close) =>
        items.map((item, i) =>
          item === 'line' ? (
            <hr key={i} />
          ) : (
            <button
              key={item.id}
              type="button"
              role={item.checked === undefined ? 'menuitem' : 'menuitemradio'}
              aria-checked={item.checked}
              disabled={item.disabled}
              className="menu-item"
              onClick={() => {
                close();
                item.onSelect();
              }}
            >
              <span className="menu-label">{item.label}</span>
              {item.keys && <KeyHint keys={item.keys} />}
              {item.help && <span className="menu-help">{item.help}</span>}
            </button>
          ),
        )
      }
    </Popover>
  );
}
