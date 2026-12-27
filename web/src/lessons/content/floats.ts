import type { Lesson } from '../model';

/** Track 3: numbers with a point, in software and in the math chip. */
export const FLOATS: Lesson[] = [
  {
    id: 'floats',
    track: 'deeper',
    title: 'Numbers with a point',
    minutes: 12,
    summary: 'Why a tenth never comes out even, how a chip adds in four beats, and why it still takes sixty.',
    steps: [
      {
        title: 'Ten tenths',
        text: `Add 0.1 ten times. Is that 1? On most computers it is not, and on this one it is not either. A tenth has no end in base 2, and it has none in base 3.

          A third is different. In ternary it is simply 0.1, so three thirds are exactly 1. But do not cheer too early: a half has no end here. Every base has its own numbers that do not
          come out even.`,
        task: {
          text: 'Type FLOATS and read the last two lines.',
          done: { when: 'screen', shows: 'which is exactly 1' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'FLOATS' }],
        },
      },
      {
        title: 'Two numbers in one word',
        text: `The table above those lines shows how it is done. A <float> is one word of 18 trits, cut in two. The upper four are the **exponent** e. The lower fourteen are the digits, the **mantissa**,
          and the point stands behind the first of them.

          The value is the mantissa times 3 to the power of e. Look at 3 and at a third: the digits are the same, only the exponent differs.`,
        widget: {
          kind: 'quiz',
          question: 'The exponent is {000+}, the mantissa {+-} and then only zeros. Which number is it?',
          answers: [
            { text: '2', right: true, why: 'The mantissa is 1 - 1/3, two thirds. Times 3 that is 2.' },
            { text: '6', why: 'That would be the same mantissa with the exponent 2: two thirds times 9.' },
            { text: '4', why: 'That would be {++}: 1 + 1/3, times 3.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'A race',
        text: `The processor knows whole numbers only. To add two floats, software has to take them apart, shift one until the points stand below each other, add, and pack the result again. That is a small program for each +.

          The [[u25|math chip U25]] does it in gates. In the PCs of the 1980s such a chip was an extra that you could plug into an empty socket. <FLOATS /T> measures both ways.`,
        task: {
          text: 'Type FLOATS /T and compare the two columns.',
          done: { when: 'screen', shows: 'times as fast' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'FLOATS /T' }],
        },
      },
      {
        title: 'Four beats',
        text: `Inside U25 there is one adder and one shifter. The part [[u25/sequencer|sequencer]] tells them in every cycle what to do: load, align, sum, pack. Four cycles, and the sum is there.

          There is no beat for rounding. Balanced digits make that easy: what is cut off at the end is always less than half of the last trit that stays, so cutting **is** rounding. A binary chip needs
          extra bits and one more addition here.`,
        task: {
          text: 'Go into the math chip.',
          done: { when: 'circuit', path: 'u25', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u25', inside: true }],
        },
      },
      {
        title: 'Multiplying is easy, dividing is not',
        text: `A product goes digit by digit, as on paper. For each of the 14 trits the chip adds the other number, takes it away, or does nothing. With the beginning and the end that makes 16 cycles.

          A quotient takes 34. The chip has to **find** each digit: it tries, looks at what is left, and keeps whichever is nearer to 0. That is two cycles for each digit.`,
        widget: {
          kind: 'quiz',
          question: 'Why does the chip need no multiplication table for the single digits?',
          answers: [
            { text: 'Because times 1, times -1 and times 0 is all there is', right: true, why: 'The number itself, the number with all trits turned over, or nothing. In base 10 you had to learn a hundred of them.' },
            { text: 'Because it asks the processor', why: 'The processor waits meanwhile. The chip does everything itself.' },
            { text: 'Because it adds the number as often as needed', why: 'A digit never asks for more than one time. That is the point.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'An empty socket',
        text: `Take the chip out. The switch **Math chip** in the panel Hardware does it while the computer runs. Then run <FLOATS> again.

          It still works, trit for trit the same. An empty socket answers 0 to every question. The library notices that and calculates by itself, for the rest of the program.`,
        task: {
          text: 'Take the math chip out, and type FLOATS /T again.',
          done: { when: 'screen', shows: 'The socket of the math chip is empty' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'features', change: { mathChip: false } }, { do: 'type', text: 'FLOATS /T' }],
        },
      },
      {
        title: 'The way is longer than the work',
        text: `With the chip a sum takes about 60 cycles, and only 4 of them are the sum. The rest is the way there: a program may not touch ports, so it calls the kernel, and the kernel writes the numbers, asks and fetches the
          result. That is why the chip is about three times as fast in a long calculation, and not thirty times.

          Today's processors have this unit inside, in the middle of the pipeline. Then there is no way to go. More is in [[book:6-deep/06-floating-point|the book]].`,
        task: {
          text: 'Put the chip back into its socket.',
          done: { when: 'feature', name: 'mathChip', is: true },
          help: [{ do: 'features', change: { mathChip: true } }],
        },
      },
    ],
  },
];
