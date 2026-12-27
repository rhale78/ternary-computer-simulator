import { describe, expect, it } from 'vitest';
import { aheadText } from './clockSetting';

describe('the difference between the clock of the computer and the real time', () => {
  it.each([
    [0, null],
    [1, '1 second ahead of the real time'],
    [-59, '59 seconds behind the real time'],
    [60, '1 minute ahead of the real time'],
    [-5400, '1 hour 30 minutes behind the real time'],
    [86_400, '1 day ahead of the real time'],
    [2 * 86_400 + 3 * 3600 + 7, '2 days 3 hours ahead of the real time'],
    [-400 * 86_400, '400 days behind the real time'],
  ])('%d seconds', (seconds, text) => {
    expect(aheadText(seconds)).toBe(text);
  });
});
