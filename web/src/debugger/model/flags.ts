import type { Trit } from '../../net/protocol';

export interface FlagText {
  name: string;
  title: string;
  value: Trit;
  meaning: string;
}

export function explainFlags(s: Trit, c: Trit, i: Trit, mode: Trit): FlagText[] {
  return [
    { name: 'S', title: 'Sign', value: s, meaning: `The last result was ${s > 0 ? 'positive' : s < 0 ? 'negative' : 'zero'}.` },
    {
      name: 'C',
      title: 'Carry',
      value: c,
      meaning: c === 0 ? 'It fitted into 18 trits.' : `It was too ${c > 0 ? 'large' : 'small'}; ${c > 0 ? '+' : '-'} was carried out at the top.`,
    },
    { name: 'I', title: 'Interrupts', value: i, meaning: i > 0 ? 'Interrupts are let in.' : 'Interrupts have to wait.' },
    {
      name: 'M',
      title: 'Mode',
      value: mode,
      meaning:
        mode > 0
          ? 'An ordinary program runs: it may use only its own memory.'
          : mode < 0
            ? 'The kernel runs: it may do everything.'
            : 'A trusted program runs: every instruction, but memory goes through the page guard.',
    },
  ];
}
