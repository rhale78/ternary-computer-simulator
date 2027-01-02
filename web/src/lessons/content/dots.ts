import type { Lesson } from '../model';

/** Track 3: the video chip as gates. */
export const DOTS: Lesson[] = [
  {
    id: 'dots',
    track: 'deeper',
    title: 'A picture made by gates',
    minutes: 12,
    summary: 'Counters that run ahead of the beam, a multiplication without a multiplier, and a window that saves six shift registers.',
    steps: [
      {
        title: 'Look behind the picture',
        text: `The lesson **From memory to the screen** followed a letter to the monitor. The video chip was one large box there. Now you open it.

          The panel **Hardware** has the switch: with **Video: every gate** the chip is built from counters, adders, selectors and flip-flops. The memory chips get their gates, too.
          The screen looks the same as before.`,
        task: {
          text: 'Switch to every gate.',
          done: { when: 'feature', name: 'everyGate', is: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'features', change: { everyGate: true } }],
        },
      },
      {
        title: 'Ahead of the beam',
        text: `The monitor draws dot after dot and never waits. A chip that begins to look for a dot when it is due comes too late.

          So the **beam counters** say where the beam **will** be in two clock cycles. They count dots and lines, and one full picture has 525 lines. A line does not last a whole number of
          cycles, it is a little less than 159. The counters carry the rest along, or the picture would slowly drift.`,
        task: {
          text: 'Open the video chip and its beam counters.',
          done: { when: 'circuit', path: 'u8', deeper: 'beam', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8', deeper: 'beam', inside: true }],
        },
      },
      {
        title: 'Multiplying without a multiplier',
        text: `Text has 80 characters in a row. The place of a character is therefore 80 times the row plus the column. A multiplier would be large and slow.

          But 80 is 81 - 1, and 81 is a 1 with four zeros in ternary. So the chip writes row and column **side by side**, and that is 81 times the row plus the column. Then it takes the
          row away once.`,
        actions: [{ label: 'Show the part that does it', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8', deeper: 'address', inside: true }] }],
        widget: {
          kind: 'quiz',
          question: 'Row 2, column 5, both counted from 0. Side by side they say 167. Which character is it?',
          answers: [
            { text: 'Number 165', right: true, why: '167 less the row, 2, is 165. And 2 times 80 plus 5 is 165 as well.' },
            { text: 'Number 167', why: 'That would be right for 81 characters in a row.' },
            { text: 'Number 162', why: 'You have taken the column away. It is the row that was counted once too often.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'The shape of a letter',
        text: `The address brings three trytes out of the video memory: a character, its colours, and the next character. The character memory knows nine dots for each line of its shape.

          The part **style** comes behind it. A few gates underline a letter or strike it through, lean it, make it bold or dim, turn it round, or hide it for a moment so that it blinks. The letter in memory stays the
          same.`,
        task: {
          text: 'Open the part style of the video chip.',
          done: { when: 'circuit', path: 'u8', deeper: 'style', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8', deeper: 'style', inside: true }],
        },
      },
      {
        title: 'The window',
        text: `In one clock cycle the beam draws five or six dots. Many old video chips had a **shift register**: the dots move past the exit, one for each beat of a second, faster clock. This board
          has only one clock, so it would need six of them side by side.

          Here the dots stand still, in a row of flip-flops called **window**. The part **dot** walks along it instead and picks one.`,
        widget: {
          kind: 'quiz',
          question: 'What do the wires to the monitor show here in one clock cycle?',
          answers: [
            { text: 'All its dots, one after the other', why: 'A real chip with a fast second clock would do that.' },
            { text: 'The first dot of the cycle', right: true, why: 'The pin SLOT says which dot is meant, and on this board it is tied to 0. That is a simplification.' },
            { text: 'The average of the dots', why: 'Nothing is averaged. One dot is picked.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Beat by beat',
        text: `Stop the machine and take single cycles. The counters move on, and the colours follow a few cycles later, for every stage on the way has its own flip-flops. It is an assembly line,
          like the pipeline of the processor.

          Beside it the view **Video signals** shows where the beam is. In the pauses at the end of a line the colours are black. If nothing seems to happen, you are in such a pause.`,
        actions: [{ label: 'Let the machine run again', run: [{ do: 'run' }] }],
        task: {
          text: 'Pause, then step at least five clock cycles.',
          done: { when: 'stepped', count: 'cycles', times: 5 },
          help: [
            { do: 'views', views: ['lessons', 'explorer', 'signals'] },
            { do: 'circuit', path: 'u8', inside: true },
            { do: 'pause' },
            ...Array.from({ length: 5 }, () => ({ do: 'step', unit: 'cycle' }) as const),
          ],
        },
      },
      {
        title: 'Why this is not the usual way',
        text: `With every gate the simulation of the circuits is about a fifth slower. And the gates in front of the memories lengthen the longest path: with the simple adder the board needs 194 of the 200
          nanoseconds that its crystal gives. It works, but only just.

          One more thing to know. The screen on this page is painted from the video memory, not from these wires. The tests compare both. More is in
          [[book:4-machine/12-video-serial-network-pins|the book]].`,
        actions: [{ label: 'Let the machine run', run: [{ do: 'run' }] }],
        task: {
          text: 'Switch back to the quick chips.',
          done: { when: 'feature', name: 'everyGate', is: false },
          help: [{ do: 'features', change: { everyGate: false } }, { do: 'run' }],
        },
      },
    ],
  },
];
