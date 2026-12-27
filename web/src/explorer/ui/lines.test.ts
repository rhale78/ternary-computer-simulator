import { expect, it } from 'vitest';
import { tritLines } from './nets';

it('breaks long lists of trits at fixed places, counted from the lowest trit', () => {
  expect(tritLines('+')).toEqual(['+']);
  expect(tritLines('+0-0+')).toEqual(['+0 -0+']);
  expect(tritLines('0'.repeat(18))).toEqual(['000 000 000 000 000 000']);
  expect(tritLines(`---000+++${'0'.repeat(18)}`)).toEqual(['--- 000 +++', '000 000 000 000 000 000']);
});
