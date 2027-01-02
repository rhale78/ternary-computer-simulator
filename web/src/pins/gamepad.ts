import { useEffect } from 'react';
import { useSettings } from '../app/settings';
import { connection } from '../net/client';
import type { Trit } from '../net/protocol';
import { useMachine } from '../net/stores';
import { BANK } from './model';

/** The parts of a Gamepad that matter, so that tests need no browser. */
export interface Pad {
  connected: boolean;
  axes: readonly number[];
  buttons: readonly { pressed: boolean }[];
}

/** What the pins B0 to B8 say. A stick has three places and a pin has three levels, so each direction needs one. */
export const PAD_PINS = [
  'left stick or cross: - left, + right',
  'left stick or cross: - up, + down',
  'right stick: - left, + right',
  'right stick: - up, + down',
  '+ lower button (A), - right button (B)',
  '+ left button (X), - upper button (Y)',
  '+ right shoulder, - left shoulder',
  '+ start, - select',
  '+ right trigger, - left trigger',
] as const;

/** Buttons by their numbers in the standard layout of browsers: the one for + and the one for -. */
const PAIRS = [[0, 1], [2, 3], [5, 4], [9, 8], [7, 6]] as const;
const CROSS = { up: 12, down: 13, left: 14, right: 15 } as const;
/** A stick counts from here on. Worn ones do not come back to the middle quite. */
const FAR = 0.5;
/** Milliseconds between two looks. The TERN-1 shows 60 pictures in a second. */
const EVERY = 15;

export function levelsOf(pad: Pad): Trit[] {
  const pressed = (button: number): boolean => pad.buttons[button]?.pressed ?? false;
  const between = (plus: boolean, minus: boolean): Trit => (plus === minus ? 0 : plus ? 1 : -1);
  const axis = (number: number): Trit => between((pad.axes[number] ?? 0) >= FAR, (pad.axes[number] ?? 0) <= -FAR);
  return [
    axis(0) || between(pressed(CROSS.right), pressed(CROSS.left)),
    axis(1) || between(pressed(CROSS.down), pressed(CROSS.up)),
    axis(2),
    axis(3),
    ...PAIRS.map(([plus, minus]) => between(pressed(plus), pressed(minus))),
  ];
}

/** Looks at the first gamepad again and again, and says so when one of the nine levels has changed. null: the wire is off. */
export class GamepadWire {
  private timer: ReturnType<typeof setInterval> | undefined;
  private last: readonly (Trit | null)[] | null = null;
  private readonly pads: () => readonly (Pad | null)[];
  private readonly send: (levels: (Trit | null)[]) => void;

  constructor(pads: () => readonly (Pad | null)[], send: (levels: (Trit | null)[]) => void) {
    this.pads = pads;
    this.send = send;
  }

  start(): void {
    this.timer ??= setInterval(() => this.look(), EVERY);
  }

  stop(): void {
    clearInterval(this.timer);
    this.timer = undefined;
    this.letGo();
  }

  private look(): void {
    const pad = this.pads().find((one) => one?.connected);
    if (!pad) {
      this.letGo();
      return;
    }
    const levels = levelsOf(pad);
    if (levels.some((level, i) => level !== this.last?.[i]) && (this.last !== null || levels.some((level) => level !== 0))) {
      this.last = levels;
      this.send(levels);
    }
  }

  private letGo(): void {
    if (this.last !== null) {
      this.last = null;
      this.send(new Array(BANK).fill(null));
    }
  }
}

/** Joins a gamepad with bank B of the header J10 while the user wants that. The browser shows a gamepad only after one of its buttons was pressed. */
export function useGamepad(): void {
  const wanted = useSettings((state) => state.gamepad);
  const viewer = useMachine((state) => state.viewer);
  useEffect(() => {
    if (!wanted || viewer || !('getGamepads' in navigator)) {
      return undefined;
    }
    const wire = new GamepadWire(() => navigator.getGamepads(), (levels) => connection.send({ t: 'pins', first: BANK, levels, held: true }));
    wire.start();
    return () => wire.stop();
  }, [wanted, viewer]);
}
