import { describe, expect, it } from 'vitest';
import { TIME_RECEIVER } from './sockets';
import { PARTS, pinsOf } from './testing';

const cell = PARTS['TimeReceiver']!;

/** Second + minute + hour, and day + weekday + month + year, side by side as in U23. */
const time = (h: number, m: number, s: number): number => s + 243 * (m + 243 * h);
const date = (y: number, m: number, d: number, weekday: number): number => d + 81 * (weekday + 27 * (m + 27 * y));

describe('the receiver of the clock chip', () => {
  const rest = { HOLD: -1, TOUCHED: -1, FOLLOW: -1, LEADS: 1, LOAD: -1, MILLIS: 5, HOST_TIME: 0, HOST_DATE: 0 };

  it('reads the fields out of the trits', () => {
    const facts = TIME_RECEIVER.derive(pinsOf(cell, { ...rest, TIME: time(23, 59, 41), DATE: date(2026, 12, 31, 4) }), null, 'receiver');
    expect(facts.chip).toEqual(['23:59:41', '2026-12-31']);
    expect(facts.now).toBe('only listens');
  });

  it('says what it hands in, and when a program sets the clock', () => {
    const levels = { ...rest, TIME: time(1, 2, 3), DATE: date(1980, 1, 1, 2), LOAD: 1, HOST_TIME: time(4, 5, 6), HOST_DATE: date(2099, 2, 28, 6), HOLD: 1, TOUCHED: 1 };
    const facts = TIME_RECEIVER.derive(pinsOf(cell, levels), null, 'receiver');
    expect(facts).toMatchObject({ host: ['04:05:06', '2099-02-28'], now: 'a program sets it', leads: true, loads: true });
  });
});
