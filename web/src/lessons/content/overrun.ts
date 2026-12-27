import type { Lesson } from '../model';

/** Track 2: writing behind the end of an array, and who notices. */
export const OVERRUN: Lesson[] = [
  {
    id: 'overrun',
    track: 'computer',
    title: 'One letter too many',
    minutes: 12,
    summary: 'A name is longer than its box, and somebody turns 101. Three guards look at the same mistake, and one hole stays open.',
    steps: [
      {
        title: 'Happy birthday',
        text: `A program stores a person: eight places for the name, and behind them the age. Ann fits. Annabelle has nine letters, and then a 0 that marks the end.

          The program copies the name anyway, letter by letter. Nobody stops it, and nobody complains. Look at the age.`,
        actions: [{ label: 'Show the source', run: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'TYPE C:\\SAMPLES\\OVERRUN.C | MORE' }] }],
        task: {
          text: 'Type OVERRUN 1',
          done: { when: 'screen', shows: 'She was 42' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'OVERRUN 1' }],
        },
      },
      {
        title: 'Why 101?',
        text: `The structure lies in memory as ten trytes in a row: eight for the name, two for the age. Two trytes are a word, the lower one first.

          The eight letters <Annabell> fill the name. The ninth letter and the 0 have to go somewhere, and behind the name comes the age. This is a **buffer overrun**: the
          program writes behind the end of its box, into whatever stands there.`,
        widget: {
          kind: 'quiz',
          question: 'What stands in the two trytes of the age now?',
          answers: [
            { text: 'The letter e, which is number 101, and a 0', right: true, why: 'The low tryte is 101 and the high tryte is 0, so the word is 101. The mistake looks like a number.' },
            { text: 'The length of the name, and a 0', why: 'The name has 9 letters, and nobody has counted them.' },
            { text: 'Something random', why: 'It is the same every time. Such mistakes only look random, because you see them far away from their cause.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'The first guard: count',
        text: `The compiler knows that <name> has eight places. With <CC /B> it puts two comparisons in front of every index: not below 0, and not beyond the end. The B stands for
          bounds.

          The sample on your disk was built like that. The second way of the program writes <name[i]> and is caught, **before** the ninth letter is stored. The message even
          names the line.`,
        task: {
          text: 'Type OVERRUN 2',
          done: { when: 'screen', shows: 'index 8 is outside' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'OVERRUN 2' }],
        },
      },
      {
        title: 'The same without the count',
        text: `Build the program once more, this time without <CC /B>, and give it another name. The source is the same, letter by letter.

          The compiler takes a few seconds, for it runs on the simulated machine, too. It warns about something else, a loop that copies and compares in one line. That is meant to
          be so.`,
        task: {
          text: 'Type CC C:\\SAMPLES\\OVERRUN.C -o C:\\PLAIN.EXE and wait until it says how large the program is.',
          done: { when: 'screen', shows: 'PLAIN.EXE: ' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'CC C:\\SAMPLES\\OVERRUN.C -o C:\\PLAIN.EXE' }],
        },
      },
      {
        title: 'Nobody has seen anything',
        text: `Now let the new program go the second way. The line that was refused a moment ago stores the ninth letter, and Annabelle is 101 again.

          So the checks cost something: the program is larger with them, and a little slower. Most people build with them while they work on a program. Whether to leave them out in the
          end is an old quarrel. Whoever does should know what is lost.`,
        task: {
          text: 'Type C:\\PLAIN 2',
          done: { when: 'program', name: 'PLAIN' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'C:\\PLAIN 2' }],
        },
      },
      {
        title: 'The second guard: marks',
        text: `Memory from <malloc> has no fixed size that the compiler could know. So the library puts marks around each block. When the block is given back with <free>, it looks
          whether the marks are still whole.

          That is like a seal on a parcel. It tells you **that** somebody was in there, but only afterwards. The program has gone on with the damage until then.`,
        task: {
          text: 'Type OVERRUN 3',
          done: { when: 'screen', shows: 'was written behind its end' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'OVERRUN 3' }],
        },
      },
      {
        title: 'The third guard: a wall',
        text: `The [[u1/core/guard|page guard]] of the processor watches every single store, without any help from the compiler. But it knows only whole pages of 729 trytes.

          So the library plays a trick. In **strict** mode it puts the end of a block exactly at the end of a page, and the page behind it belongs to nobody. The first tryte too many hits
          the wall, and the program stops at that very instruction. The price is a lot of memory for each block.`,
        task: {
          text: 'Type OVERRUN 4',
          done: { when: 'screen', shows: 'OVERRUN was stopped' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'OVERRUN 4' }],
        },
      },
      {
        title: 'Why was nobody there?',
        text: `Back to the first way, where Annabelle turned 101. The page guard was on. It compared the address of every store. The program was even built with <CC /B>. And yet nobody
          stepped in.

          The copying was done by a function that gets a **pointer**, the bare address of the first letter.`,
        widget: {
          kind: 'quiz',
          question: 'Why did the page guard let the ninth letter through?',
          answers: [
            { text: 'Name and age lie in the same page, and it belongs to the program', right: true, why: 'The guard keeps programs apart. What a program does to itself inside its own pages it cannot judge.' },
            { text: 'The guard looks at loads only', why: 'It looks at stores as well. That is why the fourth way was stopped.' },
            { text: 'One tryte is too little to notice', why: 'In the fourth way it was one tryte as well. What counts is the page.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'What stays open',
        text: `Pointers and array parameters are never checked here, not even with <CC /B>, because a pointer does not say how much room there is. The answer has to come from the
          programmer: hand over the size, and stop there.

          It matters. If a stranger chooses the text, a stranger decides what stands behind the box, and that may be an address to which the program returns. Many attacks began that way.
          Ternary changes nothing about it. More is in [[book:6-deep/09-memory-guard-security|the book]].`,
        task: {
          text: 'Tidy up with DEL C:\\PLAIN.* and look with DIR C:\\PLAIN.*',
          done: { when: 'screen', shows: 'File not found: C:\\PLAIN' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'DEL C:\\PLAIN.*' },
            { do: 'type', text: 'DIR C:\\PLAIN.*' },
          ],
        },
      },
    ],
  },
];
