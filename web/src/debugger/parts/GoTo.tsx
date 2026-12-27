import { useId, useMemo, useState } from 'react';
import { classes, parseNumber } from '../../design';
import type { ImageDto } from '../../net/protocol';
import { useMachine } from '../../net/stores';
import { imageAt } from '../model/regions';
import { findPlace, useImages } from '../programs';

const MOST = 12;

interface Props {
  onGo: (address: number) => void;
  label?: string;
  className?: string;
  /** The program the user looks at. Its names come first. */
  near?: ImageDto | null;
}

/** Finds a function, a variable or an address. Suggestions come from the symbols of all programs in memory. */
export function GoTo({ onGo, label = 'Go to address or name', className, near }: Props) {
  const id = useId();
  const images = useImages();
  const [text, setText] = useState('');
  const [open, setOpen] = useState(false);
  const [chosen, setChosen] = useState(-1);
  const [unknown, setUnknown] = useState(false);

  const found = useMemo(() => {
    const wanted = text.trim().toLowerCase();
    if (!open || wanted.length === 0 || parseNumber(text) !== null) {
      return [];
    }
    const current = near ?? imageAt(images, useMachine.getState().cpu?.pc ?? 0);
    const seen = new Set<string>();
    return images
      .flatMap((image) => image.functions.filter((item) => item.name.toLowerCase().includes(wanted)).map((item) => ({ ...item, image })))
      .filter((item) => {
        // The three shells hold the same names. One of them is enough.
        const key = `${item.image.path} ${item.name}`;
        return !seen.has(key) && seen.add(key);
      })
      .map((item) => ({ item, rank: (item.name.toLowerCase().startsWith(wanted) ? 0 : 2) + (item.image.id === current?.id ? 0 : 1) }))
      .sort((a, b) => a.rank - b.rank || a.item.name.length - b.item.name.length)
      .slice(0, MOST)
      .map(({ item }) => item);
  }, [text, open, images, near]);

  const go = (address: number | null): void => {
    setUnknown(address === null);
    if (address !== null) {
      setOpen(false);
      setText('');
      onGo(address);
    }
  };

  return (
    <span className={classes('go-to', className)}>
      <input
        className="field field-s"
        role="combobox"
        aria-label={label}
        aria-expanded={found.length > 0}
        aria-controls={`${id}-list`}
        aria-activedescendant={chosen >= 0 && found[chosen] ? `${id}-${chosen}` : undefined}
        aria-invalid={unknown}
        placeholder={label}
        value={text}
        spellCheck={false}
        autoComplete="off"
        onChange={(event) => {
          setText(event.target.value);
          setOpen(true);
          setChosen(-1);
          setUnknown(false);
        }}
        onBlur={() => setOpen(false)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            setOpen(true);
            setChosen(found.length === 0 ? -1 : (chosen + (event.key === 'ArrowDown' ? 1 : -1) + found.length) % found.length);
          } else if (event.key === 'Escape' && open) {
            event.stopPropagation();
            setOpen(false);
          } else if (event.key === 'Enter' && text.trim()) {
            const listed = found[chosen]?.address;
            if (listed !== undefined) {
              go(listed);
            } else {
              const second = found[0]?.address ?? null;
              findPlace(text, parseNumber, near).then(
                (address) => go(address ?? second),
                () => go(second),
              );
            }
          }
        }}
      />
      {unknown && (
        <span className="field-problem" role="alert">
          No program in memory has a name like this.
        </span>
      )}
      <ul id={`${id}-list`} role="listbox" aria-label="Names" className="go-to-list on-film" hidden={found.length === 0}>
        {found.map((item, i) => (
          <li
            key={`${item.image.id} ${item.name}`}
            id={`${id}-${i}`}
            role="option"
            aria-selected={i === chosen}
            onPointerDown={(event) => {
              event.preventDefault();
              go(item.address);
            }}
          >
            <span className="code">{item.name}</span>
            <span>{item.image.name}</span>
            <span className="code">{item.address}</span>
          </li>
        ))}
      </ul>
    </span>
  );
}
