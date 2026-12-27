import type { Lesson } from '../model';

/** Track 2: the program, the block mover and the disk controller do the same work, and all are measured. */
export const CARRIERS: Lesson[] = [
  {
    id: 'carriers',
    track: 'computer',
    title: 'Who carries the data?',
    minutes: 12,
    summary: 'The program itself, a chip that borrows the bus, or the disk alone: you measure all three, and what is left for the program.',
    steps: [
      {
        title: 'Ten boxes',
        text: `Ten boxes have to go from one shelf to another. You can carry them yourself. You can ask a porter, who uses the same narrow corridor as you. Or both shelves
          stand in the cellar, and somebody down there does it without coming upstairs.

          A computer has the same choice. The program <CARRY.ASM> moves ten sectors, 7,290 trytes, in all these ways and looks at the clock. It needs a disk, so it starts from
          one, as TernDOS does: first the ROM runs, then your program. Your own drive C is not touched.`,
        task: {
          text: 'Load CARRY.ASM into the bare machine.',
          done: { when: 'bare', sample: 'CARRY.ASM' },
          help: [{ do: 'views', views: ['lessons', 'code', 'screen'] }, { do: 'bare', sample: 'CARRY.ASM' }],
        },
      },
      {
        title: 'Guess first, then measure',
        text: `Which is the quickest? Make a guess before you press Run.

          The table has three columns. **cycles** is the time. While a chip works, the program does nothing but count; **counted** says how far it got. The last column says how
          much of that fell into 1,000 cycles. The more, the more a program could do for you meanwhile.`,
        task: {
          text: 'Let the program run to its end, and read the table.',
          done: { when: 'bare', sample: 'CARRY.ASM', ended: true },
          // Loading opens the code view, so the views are arranged afterwards.
          help: [{ do: 'bare', sample: 'CARRY.ASM' }, { do: 'views', views: ['lessons', 'screen'] }, { do: 'run' }],
        },
      },
      {
        title: 'Inside the memory',
        text: `The first two rows move the trytes from one place in the memory to another. The program needs about 27,000 cycles. It loads two trytes, stores two trytes, and each of
          these instructions has to be fetched and carried out.

          The block mover [[u19|U19]] takes three trytes at a time and needs no instructions: about 17,500 cycles. But look at the last column. The program counted only 11 times
          in 1,000 cycles.`,
        widget: {
          kind: 'quiz',
          question: 'Why could the program do so little while U19 was carrying?',
          answers: [
            { text: 'U19 has the bus most of the time, and the caches are empty after each burst', right: true, why: 'The corridor is narrow. While the porter is in it, you wait. And what you had at hand, you have to fetch again.' },
            { text: 'U19 stops the processor until everything is done', why: 'Not quite. It gives the bus back after 27 moves, for 27 cycles.' },
            { text: 'The program was busy copying, too', why: 'It only counted and asked whether U19 was ready.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Twice over the bus',
        text: `Rows three and four carry ten sectors from one place on the disk to another. In row three the controller [[u12|U12]] reads them into the memory and then writes them back.
          Nobody wants to look at them there, and yet every tryte goes over the bus twice.

          That takes about 45,000 cycles. U12 is polite: after 27 moves it leaves the bus to the processor for 162 cycles, not 27. The program counts far more than in row two,
          and the copy takes its time.`,
        widget: {
          kind: 'quiz',
          question: 'What would happen if U12 paused for 27 cycles only?',
          answers: [
            { text: 'The copy would be done sooner, and the program would stand still more', right: true, why: 'It was like that for one day. The desktop then could not ask you anything before the copy was over.' },
            { text: 'Both would be faster', why: 'There is only one bus. What one gets, the other one lacks.' },
            { text: 'Nothing, the disk is the slow part', why: 'A real disk would be. This one prepares a sector in 81 cycles, and the rest is the bus and the pauses.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Down in the cellar',
        text: `Row four: about 7,300 cycles, and the program counts at full speed. The order is **copy on the disk**. A sector goes from the disk into the buffer of U12 and from there
          to its new place. It never touches the bus.

          Inside U12 the counter [[u12/round|round]] keeps the time, 729 cycles for a sector. The largest part, [[u12/order|order]], only says no: does the target exist, do the two
          places overlap? A chip that writes by itself has to be careful.`,
        task: {
          text: 'Look into U12 and find these two parts.',
          done: { when: 'circuit', path: 'u12', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u12', inside: true }],
        },
      },
      {
        title: 'Which one would you take?',
        text: `The quickest way for the copy is not always the best one for you. In many PCs of the 1980s and 1990s the processor fetched every word from the disk itself, and a
          long copy could make the mouse stick. A chip that carries by itself, called DMA, was the way out.

          And sometimes the program has to do it after all: when it wants to **change** the data on the way, nobody can take the work off its hands.`,
        widget: {
          kind: 'quiz',
          question: 'A program copies a text and turns all letters into capitals. Who has to carry?',
          answers: [
            { text: 'The block mover', why: 'It moves trytes as they are. It cannot change a letter.' },
            { text: 'The disk controller, with "copy on the disk"', why: 'The buffer of U12 knows no letters, and the program would never see the text.' },
            { text: 'The program itself', right: true, why: 'It has to look at every letter, so it has every letter in its hands anyway.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'In daily use',
        text: `TernDOS uses all three. The kernel copies small blocks with the processor, and from 729 trytes on it calls U19. When you type <COPY> and both files lie on drive C, U12 copies
          whole sectors by itself. If the other file is on drive H, every tryte takes the long way.

          How such a chip asks for the bus is in [[book:4-machine/11-bus-interrupts-dma|the chapter about the bus]].`,
        task: {
          text: 'Go back to TernDOS.',
          done: { when: 'bare', sample: null },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'bare', sample: null }],
        },
      },
    ],
  },
];
