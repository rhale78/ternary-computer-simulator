import { expect, it } from 'vitest';
import { explainFlags } from './flags';

it('explains the flags for the instruction that comes next', () => {
  expect(explainFlags(1, 0, 1, 1).map((flag) => flag.meaning)).toEqual([
    'The last result was positive.',
    'It fitted into 18 trits.',
    'Interrupts are let in.',
    'An ordinary program runs: it may use only its own memory.',
  ]);
  expect(explainFlags(-1, 1, -1, -1).map((flag) => flag.meaning)).toEqual([
    'The last result was negative.',
    'It was too large; + was carried out at the top.',
    'Interrupts have to wait.',
    'The kernel runs: it may do everything.',
  ]);
});
