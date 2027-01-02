import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { GamepadWire, levelsOf, PAD_PINS, type Pad } from './gamepad';

const pad = (change: { axes?: number[]; pressed?: number[]; connected?: boolean } = {}): Pad => ({
  connected: change.connected ?? true,
  axes: change.axes ?? [0, 0, 0, 0],
  buttons: Array.from({ length: 17 }, (_, i) => ({ pressed: change.pressed?.includes(i) ?? false })),
});

describe('a gamepad as nine trits', () => {
  it('has a name for each pin of bank B', () => {
    expect(PAD_PINS).toHaveLength(9);
  });

  it('turns a stick into two trits: right and down are +', () => {
    expect(levelsOf(pad({ axes: [-1, 0.9, 0.6, -0.7] })).slice(0, 4)).toEqual([-1, 1, 1, -1]);
  });

  it('takes a stick that is nearly in the middle for the middle', () => {
    expect(levelsOf(pad({ axes: [0.3, -0.49, 0.1, 0] }))).toEqual([0, 0, 0, 0, 0, 0, 0, 0, 0]);
  });

  it('takes the cross for the left stick', () => {
    expect(levelsOf(pad({ pressed: [14, 12] })).slice(0, 2)).toEqual([-1, -1]);
    expect(levelsOf(pad({ pressed: [15, 13] })).slice(0, 2)).toEqual([1, 1]);
  });

  it('puts two buttons on each of the other pins, one for + and one for -', () => {
    expect(levelsOf(pad({ pressed: [0, 2, 5, 9, 7] })).slice(4)).toEqual([1, 1, 1, 1, 1]);
    expect(levelsOf(pad({ pressed: [1, 3, 4, 8, 6] })).slice(4)).toEqual([-1, -1, -1, -1, -1]);
    // Both at once cannot be said with one trit.
    expect(levelsOf(pad({ pressed: [0, 1] }))[4]).toBe(0);
  });

  it('does not stumble over a gamepad with fewer sticks and buttons', () => {
    expect(levelsOf({ connected: true, axes: [1], buttons: [{ pressed: true }] })).toEqual([1, 0, 0, 0, 1, 0, 0, 0, 0]);
  });
});

describe('the wire to bank B', () => {
  let pads: (Pad | null)[];
  let sent: unknown[];
  let wire: GamepadWire;
  beforeEach(() => {
    vi.useFakeTimers();
    pads = [null];
    sent = [];
    wire = new GamepadWire(() => pads, (levels) => sent.push(levels));
  });
  afterEach(() => {
    wire.stop();
    vi.useRealTimers();
  });

  it('says only what has changed, and lets go of the pins at the end', () => {
    wire.start();
    vi.advanceTimersByTime(100);
    expect(sent).toEqual([]);
    pads = [null, pad({ axes: [1, 0] })];
    vi.advanceTimersByTime(100);
    vi.advanceTimersByTime(100);
    expect(sent).toEqual([[1, 0, 0, 0, 0, 0, 0, 0, 0]]);
    pads = [null, pad()];
    vi.advanceTimersByTime(100);
    expect(sent.at(-1)).toEqual([0, 0, 0, 0, 0, 0, 0, 0, 0]);
    wire.stop();
    expect(sent.at(-1)).toEqual(new Array(9).fill(null));
    vi.advanceTimersByTime(1000);
    expect(sent).toHaveLength(3);
  });

  it('lets go when the gamepad is pulled out', () => {
    pads = [pad({ pressed: [0] })];
    wire.start();
    vi.advanceTimersByTime(100);
    pads = [pad({ connected: false, pressed: [0] })];
    vi.advanceTimersByTime(100);
    expect(sent.at(-1)).toEqual(new Array(9).fill(null));
    wire.stop();
    expect(sent).toHaveLength(2);
  });
});
