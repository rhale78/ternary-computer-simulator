import type { Features } from '../../net/protocol';
import type { Action, Lesson } from '../model';

const ALL_ON: Partial<Features> = { pipeline: true, forwarding: true, prediction: true, icache: true, dcache: true };
const showPipeline: Action = { do: 'views', views: ['lessons', 'pipeline', 'screen'] };

/** Track 3: what makes a processor fast, and what it costs. */
export const DEEPER: Lesson[] = [
  {
    id: 'pipeline',
    track: 'deeper',
    title: 'Five instructions at once',
    minutes: 12,
    summary: 'The pipeline, what it gains, and the two things that make it stumble.',
    steps: [
      {
        title: 'An assembly line',
        text: `An instruction takes five steps: fetch it, decode it, execute it, use the memory, write the result back. Each step has its own circuit. If
          they worked one after the other, four of them would always be idle.

          So this processor works like an assembly line. While one instruction is executed, the next one is decoded and the one after that is
          fetched. Each still takes five cycles, but one is finished in almost every cycle.`,
        task: {
          text: 'Open the pipeline view.',
          done: { when: 'view', view: 'pipeline' },
          help: [showPipeline],
        },
      },
      {
        title: 'Measure it',
        text: `<SPEED> runs five small jobs and switches one feature of the processor on after another. It counts the clock cycles for one round of each
          job. Read a line from left to right: the empty loop starts at about 21 cycles and ends near 4.`,
        task: {
          text: 'Type SPEED and compare the columns D-cache and pipeline.',
          done: { when: 'screen', shows: 'an if, by chance' },
          help: [{ do: 'features', change: ALL_ON }, { do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'SPEED' }],
        },
      },
      {
        title: 'When one needs the other',
        text: `<ADD A, 5> followed by <ADD A, 7> is a problem: the second one needs the A that the first one has not written back yet. It would have to
          wait three cycles.

          But the sum already exists, at the exit of the adder. **Forwarding** leads it back to the entrance, past the register file. Only a value
          that comes from memory arrives one cycle too late for that. Then the pipeline has to **stall**, which means it lets a gap through.`,
        actions: [
          {
            label: 'Start STALLS in slow motion',
            run: [{ do: 'features', change: ALL_ON }, showPipeline, { do: 'type', text: 'STALLS' }, { do: 'await', program: 'STALLS' }, { do: 'clock', hz: 10 }],
          },
        ],
      },
      {
        title: 'Without forwarding',
        text: `The panel **Hardware** at the top has a switch for every feature. They act on the real circuit: a switch moves one trit of the register CFG,
          and that trit is an input of [[u1/core/hazards|the hazard unit]].

          Switch forwarding off and run <SPEED> again. The program sets the features itself while it measures, so compare its last two columns.`,
        actions: [{ label: 'Switch everything on again', run: [{ do: 'features', change: ALL_ON }, { do: 'clock', hz: 5_000_000 }] }],
        task: {
          text: 'Switch forwarding off.',
          done: { when: 'feature', name: 'forwarding', is: false },
          help: [{ do: 'features', change: { forwarding: false } }],
        },
      },
      {
        title: 'Check yourself',
        text: `Think of the assembly line. Every station hands its work to the next one at the same moment, once per clock cycle, and a worker who
          misses a part has to wait for it.`,
        actions: [{ label: 'Switch everything on again', run: [{ do: 'features', change: ALL_ON }, { do: 'clock', hz: 5_000_000 }] }],
        widget: {
          kind: 'quiz',
          question: 'Which pair makes the pipeline stall even with forwarding?',
          answers: [
            { text: 'ADD A, 5 then ADD A, 7', why: 'The first sum is ready at the end of its execute step and is handed straight back.' },
            { text: 'LD A, [X] then ADD A, 7', right: true, why: 'The value leaves the memory one cycle after the addition would have needed it.' },
            { text: 'LD A, [X] then ADD B, 7', why: 'The addition does not need A at all.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'prediction',
    track: 'deeper',
    title: 'Guessing the way',
    minutes: 7,
    summary: 'Why a processor guesses at every fork, and how a single trit learns from mistakes.',
    steps: [
      {
        title: 'A fork in the line',
        text: `A conditional jump is decided in the third stage. By then two more instructions are already on the line, and if the jump is taken, they are the
          wrong ones and have to be thrown away. That costs two cycles.

          Loops jump back at the end of every round. So a processor that guesses "taken" for them is right almost every time.`,
      },
      {
        title: 'A trit that learns',
        text: `[[u1/core/predictor/history|The history table]] has 27 places, and each holds one trit. {+} means "was taken lately", {-} means "was not taken",
          and {0} means "not sure". After each jump the trit moves one step towards what really happened.

          One exception is not enough to change a firm opinion: it only moves {+} to {0}. Binary processors use two bits for this and leave one of the
          four states without a real meaning. Here three states are exactly what is needed.`,
        task: {
          text: 'Look at the 27 trits of the history table.',
          done: { when: 'circuit', path: 'u1/core/predictor/history' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/predictor/history', inside: true }],
        },
      },
      {
        title: 'What cannot be guessed',
        text: `The last two lines of <SPEED> are the same loop with an <if> inside. In one it always goes the same way, in the other it depends on random
          numbers. Prediction helps the first and hardly the second.

          Good programs therefore avoid decisions that depend on chance in their innermost loops. Sorting the data first can make the same loop
          faster, although it does exactly the same work.`,
        widget: {
          kind: 'quiz',
          question: 'A loop runs 100 rounds, again and again. How often does the predictor guess wrong per 100 rounds, once it has learned?',
          answers: [
            { text: 'Never', why: 'At the end of the loop the jump is not taken, and that comes as a surprise every time.' },
            { text: 'Once', right: true, why: 'Only at the exit. The trit moves from {+} to {0}, and {0} still means "taken" for a jump backwards.' },
            { text: 'About 50 times', why: 'That would be the case for a jump that depends on chance.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'caches',
    track: 'deeper',
    title: 'Memory is far away',
    minutes: 8,
    summary: 'Three clock cycles for every fetch, and how two small memories hide them.',
    steps: [
      {
        title: 'The long way',
        text: `A large memory is slow: a request has to travel across the board, select one row of thousands, and travel back. This board allows two extra
          cycles for that, the **wait states**. Every fetch over the bus takes three cycles.

          Look at the first two columns of <SPEED>. Without the caches, waiting for memory hides almost everything else.`,
      },
      {
        title: 'Keep a copy',
        text: `Programs use the same places again and again, above all in loops. So the processor keeps copies in two small memories of 2,187 trytes each, one
          for [[u1/icache|instructions]] and one for [[u1/dcache|data]].

          Each address has exactly one place where its copy may lie. Beside each tryte lies a **tag**, the upper part of the address, which says whose
          copy it is. If the tag matches, that is a **hit**, and the answer comes in the same cycle.

          The processor can also be built with caches of 729 trytes each: switch **Large caches** off in **Hardware**. This lesson speaks of the large ones.`,
        task: {
          text: 'Open the view of the caches and watch hits and misses.',
          done: { when: 'view', view: 'caches' },
          help: [{ do: 'views', views: ['lessons', 'caches', 'screen'] }, { do: 'type', text: 'DIR C:\\LIB' }],
        },
      },
      {
        title: 'Two addresses, one place',
        text: `Addresses that lie 2,187 apart share a place and drive each other out. A program that hops between two such addresses misses every time, although the
          cache is almost empty.

          Real processors soften this by giving each address several possible places. That needs more comparators, and they all have to work in the same
          cycle.`,
        widget: {
          kind: 'quiz',
          question: 'A loop walks through 2,000 words again and again. How many of its reads hit?',
          answers: [
            { text: 'Almost all, after the first round', why: '2,000 words are 4,000 trytes, and the cache holds 2,187. The end of the row drives out its beginning.' },
            { text: 'Few', right: true, why: 'When the walk starts again, the copies of the first words are long gone. Work on pieces that fit, and the same job becomes much faster.' },
            { text: 'Exactly half', why: 'There is no such rule. It depends on what fits and in which order it is used.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Feel the difference',
        text: `Switch both caches off and list a large directory. Then switch them on again and repeat it. Everything still works. It only takes longer,
          because every instruction has to come over the bus.`,
        actions: [{ label: 'Switch the caches on again', run: [{ do: 'features', change: ALL_ON }] }],
        task: {
          text: 'Switch the instruction cache off.',
          done: { when: 'feature', name: 'icache', is: false },
          help: [{ do: 'features', change: { icache: false, dcache: false } }, { do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DIR C:\\LIB' }],
        },
      },
    ],
  },
  {
    id: 'timing',
    track: 'deeper',
    title: 'How fast can it run?',
    minutes: 8,
    summary: 'The longest way through the gates sets the clock.',
    steps: [
      {
        title: 'The longest way',
        text: `A transistor needs time to fill the wire behind it, a few nanoseconds in the technology this computer assumes. Between two clock beats a signal has
          to get from one flip-flop through all gates in between to the next one.

          The clock has to wait for the slowest of all these ways. It is called the **critical path**. Making anything else faster does not help at
          all.`,
        actions: [{ label: 'Show the board', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: '' }] }],
      },
      {
        title: 'Two adders',
        text: `The carry of the simple adder has to run through 18 places. The carry-select adder shortens that way to less than half, for almost three times
          as many gates.

          The processor has the fast one. The switch **Carry-select adder** in the Hardware panel rebuilds it with the other kind. The same panel
          counts the transistors and says how fast the clock may run.`,
        task: {
          text: 'Open Hardware, note the numbers, and switch the carry-select adder off.',
          done: { when: 'feature', name: 'fastAdder', is: false },
          help: [{ do: 'features', change: { fastAdder: false } }],
        },
      },
      {
        title: 'One wire, 383 readers',
        text: `A long chain of gates is slow, but so is a crowd. A gate has to charge every input that listens to it, and with hundreds of them that takes as
          long as dozens of gates in a row.

          This board had the problem itself. In its first version the reset signal came from one flip-flop and went to 383 inputs. That alone took 117
          of 205 nanoseconds, the clock could not go beyond 4.9 MHz, and the carry-select adder did not help at all. Now [[u1/core/special/reset_buffer|a few
          buffers]] share the work, and the clock may go beyond 6 MHz.`,
        actions: [{ label: 'Show such a buffer', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/special/reset_buffer' }] }],
        widget: {
          kind: 'quiz',
          question: 'One gate must reach 256 inputs. What is the quickest way?',
          answers: [
            { text: 'Directly, because every gate in between costs time', why: 'Charging 256 inputs takes far longer than one more gate.' },
            { text: 'Over 16 buffers with 16 inputs each', right: true, why: 'Nobody has to charge more than 16 inputs. In this technology that is about five times as fast.' },
            { text: 'Over 128 buffers with 2 inputs each', why: 'Then the first gate has to charge 128 buffers, and the crowd has only moved.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Why not one stage per gate?',
        text: `More stages mean shorter ways, and shorter ways mean a faster clock. That is what the pipeline does: it cuts a long way into five short ones.

          But every cut costs a row of flip-flops, and every wrong guess at a fork throws away more work. In the early 2000s processors were built with
          more than 30 stages. Their successors went back to about half of that.`,
        actions: [{ label: 'Back to the faster adder', run: [{ do: 'features', change: { fastAdder: true } }] }],
        widget: {
          kind: 'quiz',
          question: 'You make the shifter twice as fast. It is not on the critical path. How much faster can the clock run?',
          answers: [
            { text: 'Twice as fast', why: 'Only if the shifter had been the slowest way, and no other way were nearly as slow.' },
            { text: 'A little faster', why: 'Not even that. The clock still waits for the slowest way.' },
            { text: 'Not at all', right: true, why: 'The clock waits for the critical path, and that has not changed.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'clock',
    track: 'deeper',
    title: 'One beat for everyone',
    minutes: 8,
    summary: 'How a thousand flip-flops hear the same clock, and what happens when they do not.',
    steps: [
      {
        title: 'A tree of buffers',
        text: `The computer has 1,056 flip-flops outside its memories, and all of them wait for the same clock. If one gate had to charge that many inputs, a beat
          would take about 350 nanoseconds to arrive. The next one is due after 200.

          So the clock grows like a tree. One gate behind the crystal drives a buffer in each chip. Those drive
          [[u1/core/clock_buffers|ten buffers in the processor core]], and each part of the core has buffers of its own. The last ones serve up to 27
          flip-flops each.`,
        actions: [{ label: 'Show the ten buffers', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/clock_buffers' }] }],
        widget: {
          kind: 'quiz',
          question: 'Why does the clock get buffers of its own in every part, and not one strong wire for all?',
          answers: [
            { text: 'So that every part can have another clock rate', why: 'All of them get the same beat. A buffer does not change it, it only repeats it.' },
            { text: 'So that no gate has to charge more than a few inputs', right: true, why: 'Four small steps take about 20 nanoseconds. One big one would take 350.' },
            { text: 'So that the clock is not needed everywhere', why: 'Every flip-flop needs it, in every cycle.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Not quite together',
        text: `The branches of the tree are not equally long, and not every buffer has the same load. The first flip-flop hears the beat after 6 nanoseconds, the last
          one after 23. This difference is called **clock skew**.

          Think of a relay race. If the first runner starts late and the judge at the finish stops the time early, there is less time for the
          same way. The longest way in this processor loses about 4 nanoseconds like that. If it were the other way round, it would win them.`,
        widget: {
          kind: 'quiz',
          question: 'The way between two registers takes 150 ns. The clock gets to the first one 5 ns later than to the second one. How long must a cycle be?',
          answers: [
            { text: '145 ns', why: 'That would be right if the second register got the clock later. Here the first one starts late.' },
            { text: '150 ns', why: 'Only if both got the clock at the same moment.' },
            { text: '155 ns', right: true, why: 'The way begins 5 ns late and must be done on time all the same.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'The race',
        text: `Skew can do worse than cost time. Two flip-flops often stand right next to each other, with no gate between them. If the second one hears the beat
          much later than the first, the first has already passed on its new trit, and that trit runs through both of them on one beat. In a
          binary chip a slower clock does not help against this. The circuit is simply wrong.

          A ternary clock has a cure built in. It passes through 0 on its way from - to +. A flip-flop stops listening when the clock leaves -, and it does not
          speak before the clock reaches +. At 5 MHz there are 33 nanoseconds between the two, twice as much as the skew.`,
        actions: [
          { label: 'Look into a flip-flop', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/fetchDecode/valid' }] },
        ],
        widget: {
          kind: 'quiz',
          question: 'Why is the race no danger here, although the clock arrives up to 16 ns apart?',
          answers: [
            { text: 'Because a new trit appears only after every other flip-flop has stopped listening', right: true, why: 'The time at 0 is longer than the skew, so the ears are closed everywhere before anyone speaks.' },
            { text: 'Because ternary gates are slower', why: 'Their delay helps a little, but two flip-flops can be connected without any gate between them.' },
            { text: 'Because the crystal is so exact', why: 'The crystal makes one beat for all. The differences arise on the way from there.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'why',
    track: 'deeper',
    title: 'Is ternary better?',
    minutes: 7,
    summary: 'An honest comparison, and three people who tried it.',
    steps: [
      {
        title: 'Fewer wires',
        text: `A trit carries more than a bit: about 1.58 times as much. The 18 trits of a word here say as much as 28.5 bits. Ten trits count 59,049
          different numbers, ten bits only 1,024.

          So a ternary computer needs fewer wires, fewer pins and shorter numbers. Signs, rounding and comparisons come out simpler as well, as you
          have seen.`,
      },
      {
        title: 'More transistors',
        text: `A transistor is happiest when it is fully open or fully closed. Two levels are what it is good at. For a third one you need two kinds of
          thresholds and a third supply: a ternary inverter takes eight transistors, a binary one two.

          The distance between two levels also shrinks if the total voltage stays the same, so noise can turn one value into its neighbour more
          easily. That is the real reason why computers became binary.`,
        widget: {
          kind: 'quiz',
          question: 'Where does a third level pay off today?',
          answers: [
            { text: 'Nowhere, it is only a curiosity', why: 'Look at places where wires are expensive and transistors are cheap.' },
            { text: 'In long, expensive wires and in memory cells', right: true, why: 'Fast Ethernet sends three levels over its cable, and flash memory stores three or four bits as levels of charge in one cell.' },
            { text: 'In every new processor', why: 'The logic inside processors is binary, for the reason you just read.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Three who tried',
        text: `In 1840 Thomas Fowler, an English printer and inventor, built a calculating machine out of wood. It worked in balanced ternary.

          In 1958 a team around Nikolay Brusentsov at Moscow State University built **Setun**, an electronic computer with ternary logic. About fifty were
          made, and they were liked for being simple and reliable.

          And Donald Knuth wrote in The Art of Computer Programming that balanced ternary is perhaps the prettiest number system of all.`,
      },
      {
        title: 'Your turn',
        text: `You have seen the machine from a single trit to a running program. In the **circuit lab** you can build your own circuits with the same gates. In
          <C:\\SAMPLES> there are programs to take apart, and <EDIT> is waiting for yours.

          A good first project: make <TICTAC> play on a board of four by four. A harder one: find out why <SPEED> shows two cycles less with prediction
          in some lines and none in others.`,
        actions: [{ label: 'List the samples', run: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DIR C:\\SAMPLES\\*.C /W' }] }],
      },
    ],
  },
];
