import { expect, it } from 'vitest';
import { explainError } from './expression';

it('says where names are looked for when one is unknown', () => {
  expect(explainError("Unknown name 'sum'.")).toMatch(/^Unknown name 'sum'\. Neither the present function nor the program has a variable/);
  expect(explainError('The condition ends too early.')).toBe('The condition ends too early.');
});
