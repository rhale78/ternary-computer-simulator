import type { Lesson } from '../model';

/** Machine code that has the computer to itself: the bare machine of docs/guide/bare.md. */
export const BARE: Lesson[] = [
  {
    id: 'bare',
    track: 'computer',
    title: 'A program without a system',
    minutes: 10,
    summary: 'Put TernDOS aside, step through five instructions, and write on the screen with nobody to help.',
    steps: [
      {
        title: 'An empty machine',
        text: `Under TernDOS your program is never alone. A timer interrupts it many times a second, and the kernel runs in between.

          The computer can do without all that. **Bare machine**, the button with the chip at the top, puts TernDOS aside, empties the memory, copies one
          program into it and stops before its first instruction. No ROM code, no kernel, no drive. TernDOS waits in the meantime and
          continues later where it was.`,
        task: {
          text: 'Load the sample ADD.ASM into the bare machine.',
          done: { when: 'bare', sample: 'ADD.ASM' },
          help: [{ do: 'views', views: ['lessons', 'code'] }, { do: 'bare', sample: 'ADD.ASM' }],
        },
      },
      {
        title: 'Three steps',
        text: `The whole program is five instructions and three words. <LD A, [first]> fetches the 12 from memory, the next line fetches the 30 into B, and
          <ADD A, B> puts the sum into A.

          **Step** runs one instruction. Under the listing you read what it did: the registers it used, and what was in them before and after.
          Nothing else happens between two steps.`,
        task: {
          text: 'Step three times, and see 42 appear in A.',
          done: { when: 'stepped', count: 'instructions', times: 3 },
          help: [
            { do: 'views', views: ['lessons', 'code'] },
            { do: 'step', unit: 'instruction' },
            { do: 'step', unit: 'instruction' },
            { do: 'step', unit: 'instruction' },
          ],
        },
      },
      {
        title: 'How a program ends',
        text: `<ST [sum], A> writes the 42 back into memory. Then comes <HLT>. A program under TernDOS returns to the system. Here there is nothing to
          return to: the instruction after the last one would be whatever numbers stand in memory, and the processor would run them.

          <HLT> stops the processor until an interrupt comes. Interrupts are held off here, so it is the end.`,
        task: {
          text: 'Let the program run to its end.',
          done: { when: 'bare', sample: 'ADD.ASM', ended: true },
          help: [{ do: 'bare', sample: 'ADD.ASM' }, { do: 'run' }],
        },
      },
      {
        title: 'A loop',
        text: `<SUM.ASM> adds up a table of ten words. X points into the table, and <LD C, [X]+> fetches a word and moves X on to the next one.

          <DJNZ B, next> takes 1 from B and jumps back to <next> as long as B is not 0. Step through the loop once or twice, then answer.`,
        actions: [{ label: 'Load SUM.ASM', run: [{ do: 'views', views: ['lessons', 'code'] }, { do: 'bare', sample: 'SUM.ASM' }] }],
        widget: {
          kind: 'quiz',
          question: 'B begins at 10. How often does <DJNZ> jump back?',
          answers: [
            { text: '10 times', why: 'It runs ten times, but the last time B becomes 0 and it goes on instead.' },
            { text: '9 times', right: true, why: 'The body runs ten times: once from above and nine times after a jump.' },
            { text: '11 times', why: 'Then the loop would read one word behind the table.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Nobody prints for you',
        text: `Without a system there is no <puts>. <HELLO.ASM> writes to the screen itself, and that is only storing numbers: each place of the screen is
          two trytes of video memory, the character and its colours. The first place is address 1,594,323.

          The program fills all 2,000 places with blanks, then stores its text letter by letter in line 12. The [[u8|video chip]] does the rest,
          as always.`,
        task: {
          text: 'Run HELLO.ASM and look at the screen.',
          done: { when: 'bare', sample: 'HELLO.ASM', ended: true },
          help: [{ do: 'views', views: ['lessons', 'code', 'screen'] }, { do: 'bare', sample: 'HELLO.ASM' }, { do: 'run' }],
        },
      },
      {
        title: 'Back again',
        text: `You have seen what a system does by seeing it missing: loading a program, printing, stopping it, giving the machine to the next one.

          To run something of your own, open **Bare machine** and write a few lines, or choose a file. It can also start from a disk or take the place of the
          ROM, as on a real computer. **Back to TernDOS** brings back the memory, the programs and the screen as you left them.`,
        task: {
          text: 'Go back to TernDOS.',
          done: { when: 'bare', sample: null },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'bare', sample: null }],
        },
      },
    ],
  },
];
