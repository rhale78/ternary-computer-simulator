import { useLayoutEffect, useRef, type RefObject } from 'react';
import type { CardFacts } from '../explorer/names/facts';
import { FactsCard } from '../explorer/ui/FactsCard';
import { placeCard, type Line, type Spotted } from '../explorer/ui/placeCard';

interface Props {
  facts: CardFacts;
  /** The place it speaks of and what it must not cover, in pixels of the window. */
  at: () => Spotted | null;
  lines: () => Line[];
  /** Is called when the pointer has moved, so that the card follows without a new drawing. */
  follow: RefObject<(() => void) | null>;
}

/** The facts card beside the pointer or the line that has the focus. Screen readers get the same text from the line itself. */
export function Card({ facts, at, lines, follow }: Props) {
  const box = useRef<HTMLDivElement>(null);
  const side = useRef(0);
  // After each new text as well, because the size of the card may have changed.
  useLayoutEffect(() => {
    const put = (): void => {
      const card = box.current;
      const sheet = card?.parentElement?.getBoundingClientRect();
      const view = card?.closest('.datapath')?.getBoundingClientRect();
      const spot = at();
      if (!card || !sheet || !view || !spot) {
        return;
      }
      // The card may reach over the sentences below the drawing.
      const size = { w: sheet.width, h: Math.max(sheet.height, view.bottom - sheet.top) };
      const place = placeCard(
        { x: spot.x - sheet.left, y: spot.y - sheet.top },
        { w: card.offsetWidth, h: card.offsetHeight },
        size,
        lines().map(([x1, y1, x2, y2]) => [x1 - sheet.left, y1 - sheet.top, x2 - sheet.left, y2 - sheet.top] as const),
        side.current,
      );
      side.current = place.side;
      card.style.transform = `translate(${Math.round(place.x)}px, ${Math.round(place.y)}px)`;
    };
    put();
    follow.current = put;
    return () => {
      follow.current = null;
    };
  });
  return (
    <div className="card-float on-board" ref={box} aria-hidden="true">
      <FactsCard facts={facts} />
    </div>
  );
}
