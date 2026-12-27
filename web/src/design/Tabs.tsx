import { useId, type KeyboardEvent, type ReactNode } from 'react';
import { classes } from './classes';
import './controls.css';

export interface Tab<T extends string> {
  id: T;
  label: ReactNode;
  content: ReactNode;
}

export interface TabsProps<T extends string> {
  label: string;
  value: T;
  onChange: (id: T) => void;
  tabs: readonly Tab<T>[];
  /** Controls at the right end of the tab row. */
  actions?: ReactNode;
  className?: string;
}

/** Only the open tab is mounted, so hidden views ask the server for nothing. */
export function Tabs<T extends string>({ label, value, onChange, tabs, actions, className }: TabsProps<T>) {
  const id = useId();
  const open = tabs.find((tab) => tab.id === value) ?? tabs[0];
  const press = (event: KeyboardEvent<HTMLDivElement>): void => {
    const at = tabs.indexOf(open);
    const next = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: tabs.length - 1 }[event.key];
    if (next !== undefined) {
      event.preventDefault();
      const to = (next + tabs.length) % tabs.length;
      onChange(tabs[to].id);
      event.currentTarget.querySelectorAll<HTMLElement>('[role="tab"]')[to].focus();
    }
  };
  return (
    <div className={classes('tabs', className)}>
      <div className="tab-row">
        <div role="tablist" aria-label={label} onKeyDown={press}>
          {tabs.map((tab) => (
            <button
              key={tab.id}
              type="button"
              role="tab"
              id={`${id}-${tab.id}`}
              aria-selected={tab === open}
              aria-controls={`${id}-panel`}
              tabIndex={tab === open ? 0 : -1}
              onClick={() => onChange(tab.id)}
            >
              {tab.label}
            </button>
          ))}
        </div>
        {actions && <div className="panel-actions">{actions}</div>}
      </div>
      <div role="tabpanel" id={`${id}-panel`} aria-labelledby={`${id}-${open.id}`} className="tab-panel">
        {open.content}
      </div>
    </div>
  );
}
