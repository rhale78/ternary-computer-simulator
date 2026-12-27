import { useRef, useState, type KeyboardEvent } from 'react';
import { GROUPS, shortName, type PartLibrary } from '../model/library';
import type { Stage } from '../draw/stage';
import { PartPicture } from './PartPicture';

/** The parts to choose from. A click takes one in the hand, pulling carries it over, Enter puts it on the board. */
export function Palette({ library, stage, allowed }: { library: PartLibrary; stage: () => Stage | null; allowed: readonly string[] | null }) {
  const press = useRef<{ type: string; x: number; y: number; pulling: boolean } | null>(null);
  const groups = GROUPS.map((group) => ({ ...group, types: group.types.filter((type) => !allowed || allowed.includes(type)) })).filter((group) => group.types.length > 0);
  const all = groups.flatMap((group) => group.types);
  const [last, setLast] = useState('');
  const current = all.includes(last) ? last : all[0];

  /** The tiles are one stop of the Tab key, so the board is always the next one. Arrow keys go to the nearest tile. */
  const walk = (event: KeyboardEvent<HTMLElement>): void => {
    const way = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[event.key];
    const tiles = [...event.currentTarget.querySelectorAll<HTMLElement>('[data-part]')];
    const here = tiles.find((tile) => tile === document.activeElement);
    if (!way || !here) {
      return;
    }
    event.preventDefault();
    const middle = (tile: HTMLElement): [number, number] => {
      const box = tile.getBoundingClientRect();
      return [box.left + box.width / 2, box.top + box.height / 2];
    };
    const [x, y] = middle(here);
    const next = tiles
      .map((tile) => {
        const [tx, ty] = middle(tile);
        const along = (tx - x) * way[0]! + (ty - y) * way[1]!;
        const across = Math.abs((tx - x) * way[1]!) + Math.abs((ty - y) * way[0]!);
        return { tile, along, price: along + 2 * across };
      })
      .filter(({ along }) => along > 4)
      .sort((a, b) => a.price - b.price)[0];
    // At the end of a line the next one begins.
    const other = next && (way[0] === 0 || next.price === next.along) ? next.tile : way[0] !== 0 ? tiles[tiles.indexOf(here) + way[0]!] : undefined;
    other?.focus();
  };

  return (
    <nav className="lab-palette on-film" aria-label="Parts" onKeyDown={walk}>
      {groups.map((group) => (
        <section key={group.title}>
          <h3>{group.title}</h3>
          <div className="lab-tiles">
            {group.types.map((type) => (
              <button
                key={type}
                type="button"
                className="lab-tile"
                data-part={type}
                tabIndex={type === current ? 0 : -1}
                onFocus={() => setLast(type)}
                data-tip={`${library.title(type)}. ${library.summary(type)}`}
                onPointerDown={(event) => {
                  if (event.button === 0) {
                    event.currentTarget.setPointerCapture(event.pointerId);
                    press.current = { type, x: event.clientX, y: event.clientY, pulling: false };
                  }
                }}
                onPointerMove={(event) => {
                  const pressed = press.current;
                  if (!pressed) {
                    return;
                  }
                  if (!pressed.pulling && Math.hypot(event.clientX - pressed.x, event.clientY - pressed.y) > 5) {
                    pressed.pulling = true;
                    stage()?.pick(type);
                  }
                  if (pressed.pulling) {
                    stage()?.carryTo(event);
                  }
                }}
                onPointerUp={(event) => {
                  if (press.current?.pulling) {
                    stage()?.dropAt(event);
                  } else if (press.current) {
                    stage()?.pick(type);
                  }
                  press.current = null;
                }}
                onPointerCancel={() => {
                  press.current = null;
                  stage()?.cancel();
                }}
                onClick={(event) => {
                  // Zero clicks: it came from the keyboard or from a screen reader.
                  if (event.detail === 0) {
                    stage()?.put(type);
                  }
                }}
              >
                <PartPicture type={type} library={library} />
                <span>{shortName(type)}</span>
              </button>
            ))}
          </div>
        </section>
      ))}
    </nav>
  );
}
