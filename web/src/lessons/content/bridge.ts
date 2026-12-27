import type { Lesson } from '../model';

/** Track 2: the way to the files of the real computer. */
export const BRIDGE: Lesson[] = [
  {
    id: 'bridge',
    track: 'computer',
    title: 'A bridge to your own computer',
    minutes: 10,
    summary: 'Drive H is a folder on the real computer. The smallest chip that keeps something leads there, and there the machine ends.',
    steps: [
      {
        title: 'A drive that is no disk',
        text: `Drive C belongs to the simulated machine: a disk of 19,683 sectors, full of trits. Drive H is something else. It is a folder on the computer in front of
          you, with ordinary files.

          Between the two stands the chip [[u13|U13]], the **host bridge**. "Host" is the word for the real computer that has the simulated one as its guest.`,
        task: {
          text: 'Type DIR H:',
          done: { when: 'screen', shows: 'Drive H is a folder' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DIR H:' }],
        },
      },
      {
        title: 'Send something across',
        text: `Write a line inside the machine and let it arrive outside. The arrow at the end of the command sends its output into a file, and the file is to lie on drive H.

          Afterwards look at drive H on the page **Files**, or in the folder itself. The text is there, readable for every program on your computer.`,
        task: {
          text: 'Type ECHO Hello from inside > H:\\TERNHI.TXT and then DIR H:\\TERNHI.TXT',
          done: { when: 'screen', shows: 'TERNHI.TXT     ' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'ECHO Hello from inside > H:\\TERNHI.TXT' },
            { do: 'type', text: 'DIR H:\\TERNHI.TXT' },
          ],
        },
      },
      {
        title: 'A form with six lines',
        text: `How does the kernel tell U13 what it wants? It fills in a form. That is a block of six words somewhere in memory: which order, which open file, where the
          text is, how long it is, a second address, and an empty line for the answer.

          Then two ports are enough. The address of the form goes to port 64, and a 1 to port 63 means: go. The part [[u13/request|request]] keeps the address, in
          18 flip-flops.`,
        widget: {
          kind: 'quiz',
          question: 'After a reset a program writes 1 to port 63 and has forgotten port 64. Where does U13 look for the form?',
          answers: [
            { text: 'At address 0', right: true, why: 'A reset sets the 18 flip-flops to 0. The chip reads whatever stands there and takes it for a form.' },
            { text: 'Nowhere, it notices the mistake', why: 'It cannot know. 0 is an address like any other.' },
            { text: 'At the address of the last form', why: 'That is so without the reset. The reset has cleared it.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Be sure that it is an order',
        text: `This chip changes real files, so it should not act by mistake. "Go" is the number 1: a {+} in the lowest trit and {0} in the 17 others.

          A lazy chip would look at the lowest trit only. Then 4, which is {++}, and -2, which is {-+}, would count as orders, too. The part [[u13/order|order]] therefore looks at
          all 18: one detector for {+}, and 17 for {0}.`,
        task: {
          text: 'Open the part and count the detectors.',
          done: { when: 'circuit', path: 'u13/order', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u13/order', inside: true }],
        },
      },
      {
        title: 'Here the machine ends',
        text: `Behind [[u13/folder|folder]] there are no more gates. This part is a **macro**: it reads the form, works on the file and writes the answer, all of it at a single
          clock edge.

          That is a simplification. A real chip would have to borrow the bus from the processor for every three trytes, and then wait for the other computer. The disk
          controller U12 does it honestly. The bridge stands at the border of the simulated world, and on its other side there is no ternary machine to show.`,
        task: {
          text: 'Open the folder and see what the drawing says about it.',
          done: { when: 'circuit', path: 'u13/folder', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u13/folder', inside: true }],
        },
      },
      {
        title: 'Nine trits do not fit into eight bits',
        text: `A file outside is made of bytes with 256 values. A tryte has 19,683. Text is easy, because its letters become UTF-8. But what about a program?

          <COPY /T> packs five trits into each byte. Five trits have 243 values, so 13 of the 256 are left over. HELLO.EXE has 3,344 trytes. Outside it becomes a file
          of 6,036 bytes, with a check sum, and its name gets .TRB at the end.`,
        task: {
          text: 'Type COPY /T C:\\SAMPLES\\HELLO.EXE H:\\TERNHI.EXE and then DIR H:\\TERNHI.*',
          done: { when: 'screen', shows: 'TERNHI.EXE.TRB' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'COPY /T C:\\SAMPLES\\HELLO.EXE H:\\TERNHI.EXE' },
            { do: 'type', text: 'DIR H:\\TERNHI.*' },
          ],
        },
      },
      {
        title: 'One folder and no more',
        text: `Can a program inside climb out of the folder and read your letters? Two dots mean "one folder up", so <DIR H:\\..> would be the obvious try. It shows the same
          folder again: at the top of H there is no "up".

          Not the chip takes care of that, but the simulator behind it, on every request. Now tidy up. More about drives is in
          [[book:5-inside/07-file-system|the chapter about the file system]].`,
        actions: [{ label: 'Try to climb out', run: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DIR H:\\..' }] }],
        task: {
          text: 'Delete the two files with DEL H:\\TERNHI.* and look with DIR H:\\TERNHI.*',
          done: { when: 'screen', shows: 'File not found: H:\\TERNHI' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'DEL H:\\TERNHI.*' },
            { do: 'type', text: 'DIR H:\\TERNHI.*' },
          ],
        },
      },
    ],
  },
];
