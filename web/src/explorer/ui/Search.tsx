import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { MagnifyingGlassIcon } from '@phosphor-icons/react/dist/csr/MagnifyingGlass';
import { Popover } from '../../design';
import { api } from '../../net/api';
import type { FindResult } from '../../net/protocol';

const WAIT = 120;

/**
 * Letters typed after the search key and before the field exists. Without them fast typing would lose its beginning.
 * Null when no search is on its way.
 */
let early: string | null = null;

export function openSearch(button: HTMLElement | null | undefined): void {
  early = '';
  button?.click();
}

/** Takes a letter that was typed on the canvas. False when it was not meant for the search. */
export function typeEarly(letter: string): boolean {
  if (early === null) {
    return false;
  }
  early += letter;
  return true;
}

function SearchSheet({ onChoose }: { onChoose: (path: string) => void }) {
  const id = useId();
  const [text, setText] = useState(() => early ?? '');
  const [found, setFound] = useState<{ text: string; items: FindResult[]; problem?: string } | null>(null);
  const [active, setActive] = useState(0);
  /** Enter was pressed before the answer came; it then goes to the first result. */
  const hurry = useRef<string | null>(null);
  const wanted = text.trim();
  useEffect(() => {
    early = null;
  }, []);

  useEffect(() => {
    if (wanted === '') {
      return undefined;
    }
    let gone = false;
    const timer = setTimeout(() => {
      api.get<FindResult[]>(`/find?q=${encodeURIComponent(wanted)}`).then(
        (items) => {
          if (gone) {
            return;
          }
          if (hurry.current === wanted && items[0]) {
            onChoose(items[0].path);
          } else {
            setFound({ text: wanted, items });
            setActive(0);
          }
        },
        (error: Error) => {
          if (!gone) {
            setFound({ text: wanted, items: [], problem: error.message });
          }
        },
      );
    }, WAIT);
    return () => {
      gone = true;
      clearTimeout(timer);
    };
  // The way to choose may change with each drawing of the page; the question does not.
  }, [wanted]);

  const items = wanted === '' ? [] : (found?.items ?? []);
  const press = (event: KeyboardEvent): void => {
    const step = event.key === 'ArrowDown' ? 1 : event.key === 'ArrowUp' ? -1 : 0;
    if (step !== 0 && items.length > 0) {
      event.preventDefault();
      const next = (active + step + items.length) % items.length;
      setActive(next);
      document.getElementById(`${id}-${next}`)?.scrollIntoView({ block: 'nearest' });
    } else if (event.key === 'Enter' && wanted !== '' && found?.text !== wanted) {
      event.preventDefault();
      hurry.current = wanted;
    } else if (event.key === 'Enter' && items[active]) {
      event.preventDefault();
      onChoose(items[active].path);
    }
  };

  return (
    <div className="circuit-search">
      <input
        className="field"
        type="search"
        autoFocus
        role="combobox"
        aria-expanded={items.length > 0}
        aria-controls={`${id}-list`}
        aria-activedescendant={items.length > 0 ? `${id}-${active}` : undefined}
        aria-label="Find a part"
        placeholder="adder, u5, program counter, SUM"
        value={text}
        onChange={(event) => setText(event.target.value)}
        onKeyDown={press}
      />
      <ul id={`${id}-list`} role="listbox" aria-label="Parts">
        {items.map((item, i) => (
          <li
            key={item.path}
            id={`${id}-${i}`}
            role="option"
            aria-selected={i === active}
            onPointerMove={() => setActive(i)}
            onClick={() => onChoose(item.path)}
          >
            <span>{item.title}</span>
            <code>{item.path.replaceAll('/', ' / ')}</code>
          </li>
        ))}
      </ul>
      {wanted === '' && <p className="dim">Names of parts, of kinds of parts, and chip numbers all work.</p>}
      {found?.text === wanted && items.length === 0 && wanted !== '' && <p className="dim">{found.problem ?? `Nothing here is called "${wanted}".`}</p>}
    </div>
  );
}

export function Search({ onChoose }: { onChoose: (path: string) => void }) {
  return (
    <Popover size="s" variant="quiet" className="explorer-search" icon={<MagnifyingGlassIcon size={16} />} label="Find a part" tip="Find a part (/)" panelClass="search-sheet">
      {(close) => (
        <SearchSheet
          onChoose={(path) => {
            close();
            onChoose(path);
          }}
        />
      )}
    </Popover>
  );
}
