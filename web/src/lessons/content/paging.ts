import type { Lesson } from '../model';

/** Track 3: virtual memory with the sample PAGES.ASM. */
export const PAGING: Lesson[] = [
  {
    id: 'paging',
    track: 'deeper',
    title: 'More pages than memory',
    minutes: 14,
    summary: 'A program uses eight pages, and only three fit. A tiny kernel moves them, and the program never notices.',
    steps: [
      {
        title: 'A small desk',
        text: `You work with a folder of eight sheets, and your desk has room for three. The rest lies on a shelf. You ask for sheet 5. If it is not on the desk, an assistant carries one of the three back
          and puts sheet 5 in its place. You notice nothing, except that it takes a moment.

          That is **virtual memory**. TernDOS does not use it, but the processor can do it. The sample <PAGES.ASM> brings the assistant along: a very small kernel.`,
        task: {
          text: 'Load the sample PAGES.ASM into the bare machine.',
          done: { when: 'bare', sample: 'PAGES.ASM' },
          help: [{ do: 'views', views: ['lessons', 'code', 'screen'] }, { do: 'bare', sample: 'PAGES.ASM' }],
        },
      },
      {
        title: 'The first miss',
        text: `Eleven instructions prepare everything. The last of them, <RETI>, jumps into the program. The program believes that it stands in page 500, at address 364,136. Nothing is there.

          The [[u1/core/guard|page guard]] of the processor has no entry for page 500 yet. So the program does not get to run a single instruction. The processor traps, and the twelfth instruction is
          already one of the kernel: <JMP missing>.`,
        task: {
          text: 'Step through the first twelve instructions.',
          done: { when: 'stepped', count: 'instructions', times: 12 },
          help: [
            { do: 'views', views: ['lessons', 'code', 'screen'] },
            { do: 'bare', sample: 'PAGES.ASM' },
            ...Array.from({ length: 12 }, () => ({ do: 'step', unit: 'instruction' }) as const),
          ],
        },
      },
      {
        title: 'A number is exchanged',
        text: `An address has 18 trits. The upper twelve are the number of the page, the lower six say where in the page. A page has 729 trytes, and a piece of real memory of that size is called a
          **frame**.

          The kernel writes into the guard: page 500 is in frame 20. From then on the processor puts the frame in the place of the page, and the lower six trits pass as they are. The part
          [[u1/core/guard/frames_plus|frames_plus]] holds nine of the 27 frame numbers.`,
        widget: {
          kind: 'quiz',
          question: 'The guard says: page 700 is in frame 31. The program asks for address 729 * 700 + 12. Which address goes to the memory?',
          answers: [
            { text: '729 * 31 + 12', right: true, why: 'The frame takes the place of the page. The 12 stays.' },
            { text: '729 * 731 + 12', why: 'Nothing is added. The number of the page is replaced.' },
            { text: '729 * 31', why: 'That is the middle of the frame. The 12 says how far from there.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Watch them come',
        text: `The program writes 72 numbers into eight pages, and then it adds them up. Each time a page comes in, the kernel writes a letter on the screen: A for the first page, B for the second. There is
          one row for each of the three frames.

          Read it column by column. A, B and C find empty frames. D takes the place of A, and so on. In the end register A holds the sum: 2,628, and that is right.`,
        task: {
          text: 'Let the program run to its end, and read the screen.',
          done: { when: 'bare', sample: 'PAGES.ASM', ended: true },
          // Loading opens the code view, so the views are arranged afterwards.
          help: [{ do: 'bare', sample: 'PAGES.ASM' }, { do: 'views', views: ['lessons', 'machine', 'screen'] }, { do: 'run' }],
        },
      },
      {
        title: 'Who has to go?',
        text: `The letters show something sad. In the second round the program needs every page once more, and **every one** has to be fetched again. Three frames did not save a single trip.

          This kernel throws out the page that came first. That sounds fair. But the program walks through its pages in a circle.`,
        widget: {
          kind: 'quiz',
          question: 'Why is a page never there when it is needed again?',
          answers: [
            { text: 'The page that came first is the one that is needed next', right: true, why: 'A circle of eight with room for three: whoever has been there longest is due again soonest, and has just left.' },
            { text: 'The program writes to the pages', why: 'It does that in the first round only. In the second it reads, and misses all the same.' },
            { text: 'Three frames are too few for any rule', why: 'Another rule would do better here. If the page that came last had to go, some would still be there.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'A useful lie',
        text: `When a page has to go, must the assistant carry it back to the shelf? Only if something was written on it. But who knows that? This processor does not note it.

          The kernel uses a trick. It enters every new page as "read only", though the program may write there. The first store is refused, the processor traps, and the kernel says: aha, this
          page has changed. It notes that, allows writing, and the store is tried again.`,
        widget: {
          kind: 'quiz',
          question: '16 pages came in. How many did the kernel have to carry back?',
          answers: [
            { text: '16', why: 'In the second round the program only reads. A page that has not changed can simply be forgotten.' },
            { text: '8', right: true, why: 'The first round wrote to all eight. The second round only read them.' },
            { text: 'None', why: 'Then the numbers of the first round would be lost.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'What it costs',
        text: `The program itself ran 678 instructions. All together there were 55,461. The rest is the kernel, which carries pages tryte by tryte.

          Even without a miss a mapped program is almost **four times** as slow here, because it runs one instruction at a time. Real processors keep their pipeline. They ask one table for instructions and one for
          data, at the same time as the caches. The code view is simple as well: it shows real addresses, so it finds nothing where the program believes to be.

          [[book:5-inside/04-memory-and-protection|The book]] tells how TernDOS uses the same guard.`,
        task: {
          text: 'Go back to TernDOS.',
          done: { when: 'bare', sample: null },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'bare', sample: null }],
        },
      },
    ],
  },
];
