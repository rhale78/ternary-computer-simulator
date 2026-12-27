import type { Lesson } from '../model';

/** Track 3: main memory, from one cell to the pins of a chip. Needs the board with every gate. */
export const CELL: Lesson[] = [
  {
    id: 'cell',
    track: 'deeper',
    title: 'From a memory cell to a chip',
    minutes: 12,
    summary: 'A trit that chases its own tail, 54 wires that find it among millions, and what the cell costs.',
    steps: [
      {
        title: 'Take off the lid',
        text: `The memory chips are the largest parts of the board. Usually the simulator computes each as one piece, because that is quicker, and shows you a block diagram.

          The panel **Hardware** has a switch for that: **Video: quick** or **Video: every gate**. With every gate the memory chips are circuits, too, and only the arrays of cells
          stay numbers. Programs do not notice, and the machine goes on while the new circuit is built.`,
        task: {
          text: 'Switch to every gate.',
          done: { when: 'feature', name: 'everyGate', is: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'features', change: { everyGate: true } }],
        },
      },
      {
        title: 'A trit that chases its tail',
        text: `How do you keep a trit without writing it down? You turn it over, turn it over again, and feed the result back to the beginning. Two inverters in a ring do that. {-}, {0} and {+} each
          hold themselves, as long as there is power.

          In [[u4|U4]] one such cell stands beside the array, so that you can look into it. It is called <one_cell>, has 22 transistors, and shows the lowest trit of the
          tryte that is wanted right now.`,
        task: {
          text: 'Open U4, then the cell in it.',
          done: { when: 'circuit', path: 'u4', deeper: 'one_cell', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u4', deeper: 'one_cell', inside: true }],
        },
      },
      {
        title: 'Three doors',
        text: `Sixteen of the 22 transistors are the two inverters. The other six are three switches, two transistors each.

          The **write switch** lets a new trit in while STORE is {+}. The **loop switch** closes the ring, but only while STORE is {-}. The **read switch** connects the cell to the
          outside while OPEN is {+}.`,
        widget: {
          kind: 'quiz',
          question: 'Why does the ring have to be open while a new trit comes in?',
          answers: [
            { text: 'Otherwise the old trit would fight the new one on the same wire', right: true, why: 'One side would pull up and the other one down. Who wins would depend on who is stronger, and current would flow for nothing.' },
            { text: 'To save power', why: 'A little is saved, but the point is that the wire must have one master.' },
            { text: 'So that the cell can be read at the same time', why: 'Reading goes through the other door and does not mind the ring.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Which one of 531,441?',
        text: `U4 holds 531,441 trytes, and an address of twelve trits says which one is meant. A gate for every tryte that looks at all twelve trits would be far larger than the cells.

          So the work is shared out. The part **select** takes two trits at a time. Two trits have nine values, so it has nine wires for them, and exactly one is {+}. Six pairs make
          54 wires, and these find every tryte.`,
        task: {
          text: 'Open the part select of U4.',
          done: { when: 'circuit', path: 'u4', deeper: 'select', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u4', deeper: 'select', inside: true }],
        },
      },
      {
        title: 'Lines and columns',
        text: `The cells stand in a square, like seats in a theatre. Three of the six groups choose the line, and three choose the column. Where they cross, nine cells open: one tryte.

          At the end of each line sits a small AND with three inputs, one wire from each group. There are hundreds of these, all alike, so they belong to the array and are not drawn
          one by one.`,
        widget: {
          kind: 'quiz',
          question: 'Three groups of nine wires choose the line. How many lines are there?',
          answers: [
            { text: '27', why: 'That is the number of wires, 3 times 9. But each line listens to one wire of every group.' },
            { text: '81', why: 'Two groups would give 9 times 9. There are three.' },
            { text: '729', right: true, why: '9 times 9 times 9. With as many columns that makes 531,441 trytes.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Out into the open',
        text: `The cells are small and weak. The **sense amplifiers** make a strong level out of what they whisper. Behind them stand nine **drivers**, and they lead to wires that all memory
          chips share.

          A driver is a door as well. It opens only while U4 is selected and somebody wants to read. At all other times U4 is not connected to the wires at all, and another chip can
          speak.`,
        task: {
          text: 'Open one of the drivers of U4.',
          done: { when: 'circuit', path: 'u4', deeper: 'drivers' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u4', deeper: 'drivers', inside: true }],
        },
      },
      {
        title: 'What it costs',
        text: `Such a cell of a binary computer needs 6 transistors for a bit. This one needs 22 for a trit. A trit is worth 1.58 bits, so for the same contents ternary pays more than
          **twice** as much here. The middle level is to blame: an inverter that knows it has eight transistors, not two.

          And be aware of what you saw. The cell is a window. The simulator keeps the trytes as numbers and shows you one of them there. More is in
          [[book:4-machine/10-the-board-chip-by-chip|the book]].`,
        task: {
          text: 'Switch back to the quick chips.',
          done: { when: 'feature', name: 'everyGate', is: false },
          help: [{ do: 'features', change: { everyGate: false } }],
        },
      },
    ],
  },
];
