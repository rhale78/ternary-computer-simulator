import { turned } from '../../design/pan';
import type { Spot } from '../draw/renderer';
import type { Rect } from './camera';
import { neighbour } from './neighbour';
import type { Part } from './part';
import { clicked } from './pick';
import type { Stage } from './stage';

/** A pointer that moved less than this many pixels meant a click. */
const SLOP = 4;
/** A finger that rests this long on the drawing asks what is under it, in milliseconds. */
const LONG = 450;

const ARROWS: Record<string, [number, number]> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };

export interface Wishes {
  search: () => void;
  /** Offers a letter to the search that is just opening. Tells whether it took it. */
  type: (letter: string) => boolean;
}

/** Turns wheel, fingers, mouse and keys into movements of the stage. Returns a function that lets go of the canvas. */
export function control(stage: Stage, canvas: HTMLCanvasElement, wishes: Wishes): () => void {
  const fingers = new Map<number, { x: number; y: number }>();
  let travelled = 0;
  let pinched = false;
  /** The finger has asked, so lifting it selects nothing and leaves the card open. */
  let asked = false;
  let resting = 0;

  const place = (event: MouseEvent): [number, number] => {
    const box = canvas.getBoundingClientRect();
    return [event.clientX - box.left, event.clientY - box.top];
  };

  const wheel = (event: WheelEvent): void => {
    event.preventDefault();
    const [x, y] = place(event);
    stage.hover(null, [x, y], true);
    const way = turned(event, stage.wheel, canvas.clientHeight);
    if ('zoom' in way) {
      stage.zoom(way.zoom, x, y, !way.pinch);
    } else {
      stage.pan(-way.x, -way.y);
    }
  };

  const down = (event: PointerEvent): void => {
    if (event.button > 1) {
      return;
    }
    canvas.focus({ preventScroll: true });
    canvas.setPointerCapture(event.pointerId);
    const [x, y] = place(event);
    if (fingers.size === 0) {
      travelled = 0;
      pinched = false;
    }
    asked = false;
    clearTimeout(resting);
    if (event.pointerType === 'touch') {
      stage.hover(null);
      resting = window.setTimeout(() => {
        if (fingers.size === 1 && travelled <= SLOP) {
          asked = true;
          stage.hover(stage.at(x, y), [x, y]);
        }
      }, LONG);
    }
    fingers.set(event.pointerId, { x, y });
    pinched ||= fingers.size > 1;
  };

  const move = (event: PointerEvent): void => {
    const [x, y] = place(event);
    const finger = fingers.get(event.pointerId);
    if (!finger) {
      if (event.pointerType !== 'touch') {
        stage.hover(stage.at(x, y), [x, y], true);
      }
      return;
    }
    const [dx, dy] = [x - finger.x, y - finger.y];
    if (fingers.size === 1) {
      if (travelled <= SLOP && travelled + Math.hypot(dx, dy) > SLOP) {
        canvas.style.cursor = 'grabbing';
        stage.hover(null);
        stage.remember();
      }
      travelled += Math.hypot(dx, dy);
      // Small trembling of a click must not move the picture.
      if (travelled > SLOP) {
        stage.pan(dx, dy);
      }
    } else {
      const other = [...fingers].find(([id]) => id !== event.pointerId)![1];
      const before = Math.hypot(finger.x - other.x, finger.y - other.y);
      const after = Math.hypot(x - other.x, y - other.y);
      stage.pan(dx / 2, dy / 2);
      if (before > 10 && after > 10) {
        stage.zoom(Math.log(after / before), (x + other.x) / 2, (y + other.y) / 2, false);
      }
    }
    finger.x = x;
    finger.y = y;
  };

  const up = (event: PointerEvent): void => {
    if (!fingers.delete(event.pointerId) || fingers.size > 0) {
      return;
    }
    canvas.style.cursor = '';
    clearTimeout(resting);
    if (event.type === 'pointerup' && !asked && travelled <= SLOP && !pinched) {
      stage.select(clicked(stage.at(...place(event)), stage.place.at));
    }
  };

  const leave = (event: PointerEvent): void => {
    if (event.pointerType !== 'touch' || !asked) {
      stage.hover(null);
    }
  };
  const blur = (): void => stage.hover(null);

  const dive = (event: MouseEvent): void => {
    event.preventDefault();
    const [x, y] = place(event);
    const spot = stage.at(x, y);
    const part = spot?.kind === 'part' ? spot.part : null;
    if (part && fills(stage, part) < 0.7) {
      stage.flyTo(part, true);
    } else {
      // Already inside, or on a wire: come closer to the point.
      stage.zoom(1.1, x, y, true);
    }
  };

  const press = (event: KeyboardEvent): void => {
    if (event.ctrlKey || event.metaKey) {
      return;
    }
    if (event.key.length === 1 && !event.altKey && wishes.type(event.key)) {
      event.preventDefault();
      event.stopPropagation();
      return;
    }
    const arrow = ARROWS[event.key];
    const middle: [number, number] = [canvas.clientWidth / 2, canvas.clientHeight / 2];
    if (arrow && event.altKey) {
      if (event.key === 'ArrowLeft') {
        stage.goBack();
      } else if (event.key === 'ArrowRight') {
        stage.goForward();
      } else {
        return;
      }
    } else if (event.altKey) {
      return;
    } else if (arrow && event.shiftKey) {
      stage.pan(-arrow[0] * 90, -arrow[1] * 90);
    } else if (arrow) {
      step(stage, arrow[0], arrow[1]);
    } else if (event.key === 'Enter') {
      const part = stage.place.selection?.kind === 'part' ? stage.place.selection.part : null;
      if (!part) {
        return;
      }
      stage.flyTo(part, true);
    } else if (event.key === 'w' || event.key === 'W') {
      stage.nextWire(event.shiftKey ? -1 : 1);
    } else if (event.key === 'Escape' || event.key === 'Backspace') {
      stage.up();
    } else if (event.key === '+' || event.key === '=') {
      stage.zoom(0.5, ...middle, true);
    } else if (event.key === '-') {
      stage.zoom(-0.5, ...middle, true);
    } else if (event.key === 'Home') {
      stage.home();
    } else if (event.key === '/') {
      wishes.search();
    } else {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
  };

  const events: [string, (event: never) => void, AddEventListenerOptions?][] = [
    ['wheel', wheel, { passive: false }],
    ['pointerdown', down],
    ['pointermove', move],
    ['pointerup', up],
    ['pointercancel', up],
    ['pointerleave', leave],
    ['blur', blur],
    ['dblclick', dive],
    ['keydown', press],
  ];
  events.forEach(([name, handler, options]) => canvas.addEventListener(name, handler as EventListener, options));
  return () => events.forEach(([name, handler]) => canvas.removeEventListener(name, handler as EventListener));
}

/** Share of the canvas that a part takes, along its larger side. */
function fills(stage: Stage, part: Part): number {
  const box = stage.onScreen(part);
  return Math.max(box.w / stage.camera.width, box.h / stage.camera.height);
}

/** Selects the next part in a direction and keeps the camera at the same kind of distance. */
function step(stage: Stage, dx: number, dy: number): void {
  const from = startOf(stage);
  if (!from?.parent) {
    return;
  }
  const { parent } = from;
  const { nodes } = parent.kit.inside!;
  const shown = nodes.map((node, i) => ({ node, i })).filter(({ i }) => i === from.index || stage.filters.passives || parent.kit.children[i]!.cell.kind !== 'passive');
  const boxes: Rect[] = shown.map(({ node }) => node);
  const next = neighbour(boxes, shown.findIndex(({ i }) => i === from.index), dx, dy);
  const wasSelected = stage.place.selection?.kind === 'part' && stage.place.selection.part === from;
  const target = next >= 0 && wasSelected ? parent.child(shown[next]!.i) : from;
  const close = fills(stage, from) > 0.7;
  const spot: Spot = { kind: 'part', part: target };
  stage.select(spot);
  if (close && target !== from) {
    stage.flyTo(target, true);
  } else {
    stage.reveal(target);
  }
}

/** The selected part, or else the one nearest to the middle of the picture. */
function startOf(stage: Stage): Part | null {
  const { selection, at } = stage.place;
  if (selection?.kind === 'part') {
    return selection.part;
  }
  const around = selection?.kind === 'net' ? selection.at : at;
  if (!around?.kit.inside) {
    return around;
  }
  const { width, height } = stage.camera;
  let best: Part | null = null;
  let bestDistance = Infinity;
  around.kit.inside.nodes.forEach((_, i) => {
    if (around.kit.children[i]!.cell.kind === 'passive') {
      return;
    }
    const box = stage.onScreen(around.child(i));
    const distance = Math.hypot(box.x + box.w / 2 - width / 2, box.y + box.h / 2 - height / 2);
    if (distance < bestDistance) {
      best = around.child(i);
      bestDistance = distance;
    }
  });
  return best;
}
