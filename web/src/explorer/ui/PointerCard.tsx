import { useLayoutEffect, useReducer, useRef, useEffect } from 'react';
import { useImages } from '../../debugger/programs';
import type { Spot } from '../draw/renderer';
import { nodeFacts, partFacts, pinFacts, wireFacts } from '../names/facts';
import type { Stage } from '../scene/stage';
import { FactsCard, steady } from './FactsCard';
import { placeCard, type Line } from './placeCard';

/** Numbers that change more often than this cannot be read anyway. */
const PAUSE = 120;

/** The card beside the pointer. It reads the levels that the drawing shows, so both always say the same. */
export function PointerCard({ stage, spot }: { stage: Stage; spot: Spot }) {
  const images = useImages();
  const box = useRef<HTMLDivElement>(null);
  const side = useRef(0);
  const [, tick] = useReducer((n: number) => n + 1, 0);
  useEffect(() => {
    const timer = window.setInterval(tick, PAUSE);
    return () => clearInterval(timer);
  }, []);

  // After each new text as well, because the size of the card may have changed.
  useLayoutEffect(() => {
    const put = (): void => {
      const card = box.current;
      if (card) {
        const { width, height } = stage.camera;
        const at = placeCard({ x: stage.pointer[0], y: stage.pointer[1] }, { w: card.offsetWidth, h: card.offsetHeight }, { w: width, h: height }, linesOf(stage, spot), side.current);
        side.current = at.side;
        card.style.transform = `translate(${Math.round(at.x)}px, ${Math.round(at.y)}px)`;
      }
    };
    put();
    stage.pointed = put;
    return () => {
      stage.pointed = null;
    };
  });

  const pin = spot.pin && pinFacts(spot.pin.part, spot.pin.port, stage.stoodAt, images);
  const facts = pin
    ? steady(pin, stage.stoodAt !== null)
    : spot.kind === 'net' ? steady(wireFacts(spot.at, spot.wire, spot.trace, stage.stoodAt, images), stage.stoodAt !== null) : spot.node === undefined ? partFacts(spot.part) : nodeFacts(spot.part, spot.node);
  return (
    <div className="card-float" ref={box} role="status">
      <FactsCard facts={facts} />
    </div>
  );
}

/** The wire on the screen, which the card must not cover, or the one between transistors with all its branches. */
function linesOf(stage: Stage, spot: Spot): Line[] {
  const part = spot.kind === 'net' ? spot.at : spot.part;
  const s = stage.sights.find((sight) => sight.part === part);
  const lines: Line[] = [];
  if (!s) {
    return lines;
  }
  const add = (p: ArrayLike<number>, ox = 0, oy = 0): void => {
    for (let i = 2; i < p.length; i += 2) {
      lines.push([s.x + (p[i - 2]! + ox) * s.k, s.y + (p[i - 1]! + oy) * s.k, s.x + (p[i]! + ox) * s.k, s.y + (p[i + 1]! + oy) * s.k]);
    }
  };
  if (spot.kind === 'net') {
    if (spot.wire >= 0) {
      add(part.kit.inside!.wires[spot.wire]!.points);
    }
  } else if (spot.node !== undefined && part.schematic) {
    const { drawing, leads, ox, oy } = part.schematic;
    drawing.wires.filter((wire) => wire.node === spot.node).forEach((wire) => add(wire.points, ox, oy));
    leads.filter((lead) => lead.node === spot.node).forEach((lead) => add(lead.points));
  }
  return lines;
}
