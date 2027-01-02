import type { Lesson } from '../model';

/** Track 2: the chip that moves memory without the processor. */
export const MOVER: Lesson[] = [
  {
    id: 'mover',
    track: 'computer',
    title: 'Moving blocks without the processor',
    minutes: 12,
    summary: 'A second chip takes the bus, moves or searches three trytes at a time, and gives it back before anybody misses it.',
    steps: [
      {
        title: 'A porter who reads every label',
        text: `To copy a block of memory the processor loads a word, stores it and goes on to the next one. Every word crosses the bus twice, and
          instructions have to say so each time.

          The chip U19, the **block mover**, does nothing but that. It needs no instructions: it is told once from where, to where and how many.
          Its bus is 27 trits wide, so it carries three trytes at a time where the processor stores two. Such a chip is known as **DMA**,
          direct memory access.`,
        task: {
          text: 'Find U19 on the board.',
          done: { when: 'circuit', path: 'u19' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u19' }],
        },
      },
      {
        title: 'Orders go to ports',
        text: `U19 has nine ports. Some of them hold numbers: FROM, TO, COUNT, ROWS and VALUE. One is the start signal, MOVER, and reading it tells
          whether the chip is still at work.

          Under TernDOS only the kernel may write to ports. <DMA.ASM> is a program for the bare machine, which it has to itself.`,
        task: {
          text: 'Load the sample DMA.ASM into the bare machine.',
          done: { when: 'bare', sample: 'DMA.ASM' },
          help: [{ do: 'views', views: ['lessons', 'code', 'screen'] }, { do: 'bare', sample: 'DMA.ASM' }],
        },
      },
      {
        title: 'Ten instructions',
        text: `The first two switch the screen to graphics. Then the program writes a colour to VALUE, an address to TO and a number to COUNT. The
          tenth instruction writes 4 to MOVER, and 4 means fill.

          That is all it takes for a picture of 39,366 trytes. From here on the program only asks whether U19 is ready. It could also sleep: with 27 more in the order, 31 instead of 4, the chip raises interrupt line 10 when it is done.`,
        task: {
          text: 'Step through the first ten instructions.',
          done: { when: 'stepped', count: 'instructions', times: 10 },
          help: [
            { do: 'views', views: ['lessons', 'code', 'screen'] },
            ...Array.from({ length: 10 }, () => ({ do: 'step', unit: 'instruction' }) as const),
          ],
        },
      },
      {
        title: 'May I have the bus?',
        text: `Only one chip may drive the address and data wires. U19 asks with the wire **HOLD**. The processor finishes the access it has begun,
          lets go of its drivers and answers with **HLDA**. Now U19 puts out the addresses. The program does not stop: it goes on with what the caches
          hold, until it needs the bus itself.

          After 27 moves it gives the bus back and waits for 27 cycles, so the processor can fetch and store what it could not meanwhile. The disk controller U12 and the network controller U16 borrow the bus with the same part. Here it is [[u19/master|master]], which counts these moves and pauses.`,
        task: {
          text: 'Open the part of U19 that asks for the bus.',
          done: { when: 'circuit', path: 'u19/master', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u19/master', inside: true }],
        },
      },
      {
        title: 'Rows and steps',
        text: `A window on the screen is not one block. It is 50 rows of 80 pixels, and between two rows lie 163 pixels that belong to something else.
          For that U19 has ROWS, and a step that it adds at the end of each row.

          The program draws a window with two fills, body and title, and copies all of it with one more order. In between it only reads STATUS until
          the chip is ready.`,
        task: {
          text: 'Let the program run to its end and look at the screen.',
          done: { when: 'bare', sample: 'DMA.ASM', ended: true },
          help: [{ do: 'views', views: ['lessons', 'code', 'screen'] }, { do: 'bare', sample: 'DMA.ASM' }, { do: 'run' }],
        },
      },
      {
        title: 'Moving something over itself',
        text: `Ten trytes at address 100 are to move to 103. Source and target share seven trytes. U19 can work upwards, from the first tryte to the
          last, or downwards, from the last to the first.`,
        widget: {
          kind: 'quiz',
          question: 'Which way is right here?',
          answers: [
            { text: 'Upwards', why: 'The first three go to 103, 104 and 105, and what stood there is lost before it was read.' },
            { text: 'Downwards', right: true, why: 'The last trytes go first, to places that are read already or lie behind the block.' },
            { text: 'It makes no difference', why: 'It does whenever the blocks overlap. Apart from that, either way will do.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Looking without moving',
        text: `U19 can also read and compare, without writing anything. A search holds every tryte against VALUE, a comparison holds one block against
          another. The part [[u19/matcher|matcher]] looks at three trytes at once and stops the chip at the first hit.

          The last order of <DMA.ASM> asks for the first pixel that is not background. FROM moves on with every step, so in the end it stands
          behind the three trytes that were read last. The port FOUND says how many trytes to go back from there: 1, 2 or 3, and 0 when nothing
          was found. The program subtracts it, and register A holds the address of the upper left corner of the window: 1,599,213.`,
        widget: {
          kind: 'quiz',
          question: 'After another search FROM is 1,000 and FOUND is 2. Where is the tryte?',
          answers: [
            { text: 'At 998', right: true, why: 'FROM stands behind the last move already. Two back from there is 998.' },
            { text: 'At 1,002', why: 'U19 has not read that far. FROM is the next address that it would read.' },
            { text: 'Nowhere, it was not found', why: 'Then FOUND would be 0.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'When it pays',
        text: `Writing the order takes time as well, and afterwards the caches are empty, because U19 may have changed what they remember. A copy of 72
          trytes takes the processor 280 cycles and U19 302. For 1,458 trytes it is 4,608 against 3,635.

          TernDOS therefore uses U19 for large blocks only, for example to scroll the screen. A program may not touch the ports. It asks the kernel, and
          the kernel first looks whether every row belongs to the program. The functions memcpy, memset, memcmp and memchr of the C library do that by
          themselves when a block is large enough. A search pays soonest, because it leaves the caches alone.`,
        task: {
          text: 'Go back to TernDOS.',
          done: { when: 'bare', sample: null },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'bare', sample: null }],
        },
      },
    ],
  },
];
