import type { Lesson } from '../model';

/** Track 1: from a single digit to a memory cell. */
export const FIRST: Lesson[] = [
  {
    id: 'trit',
    track: 'first',
    title: 'Counting with three digits',
    minutes: 8,
    summary: 'What a trit is, and why negative numbers need no special treatment.',
    steps: [
      {
        title: 'A digit that can take away',
        text: `A bit is 0 or 1. A **trit** has three values, {-}, {0} and {+}, which stand for minus one, zero and plus one.

          The places of a number are worth 1, 3, 9, 27 and so on, always three times as much as the place to the right. Each trit says what
          happens to its place: {+} adds it, {0} leaves it out, {-} takes it away. So {+-0} means 9 - 3 = 6. This way of writing numbers is
          called **balanced ternary**.

          Click the trits and watch the value.`,
        widget: { kind: 'weights', trits: 4 },
      },
      {
        title: 'Write 25',
        text: `There is no digit for 2, so 25 looks harder than it is. Think of a balance scale with the weights 1, 3, 9 and 27. If a weight
          is too heavy, put a smaller one on the other side.`,
        widget: { kind: 'weights', trits: 4, goal: 25 },
        task: { text: 'Set the trits so that they make 25.', done: { when: 'solved' } },
      },
      {
        title: 'Below zero',
        text: `Now turn every trit around, {+} into {-} and {-} into {+}. The number changes its sign, and that is all there is to it.

          A binary computer needs a rule for negative numbers, usually two's complement, and then has signed and unsigned numbers that must
          not be mixed up. Here every number simply has its sign in its digits. The highest trit that is not {0} tells you which it is.`,
        widget: { kind: 'weights', trits: 4, goal: -25 },
        task: { text: 'Make -25.', done: { when: 'solved' } },
      },
      {
        title: 'Trytes and words',
        text: `Nine trits make a **tryte**, a number from -9,841 to 9,841. It is the smallest piece of memory with an address. Two trytes
          make a **word** of 18 trits, up to 193,710,244 in both directions. The registers of the processor hold one word each.

          On the screen of this computer a {-} is written <T>, because a minus sign would be confusing in the middle of a number. Long rows
          are often shortened to base 27, three trits per digit.`,
        actions: [{ label: 'Type CALC 2026', run: [{ do: 'type', text: 'CALC 2026' }] }],
        task: {
          text: 'Let the computer show you 2026: type CALC 2026 on its screen.',
          done: { when: 'screen', shows: '10T10001' },
          help: [{ do: 'type', text: 'CALC 2026' }],
        },
      },
      {
        title: 'Rounding for free',
        text: `Cutting off the last trit divides by three. What was cut off is worth less than half of the last remaining place, so the
          result is always the **nearest** whole number. Binary and decimal numbers do not do that: cutting 0.9 off 7.9 leaves 7.`,
        widget: {
          kind: 'quiz',
          question: '14 is {+---}. What is left when you cut off the last trit?',
          answers: [
            { text: '4', why: '14 / 3 is 4.67, and 4 would be rounded the wrong way. Look at the digits: {+--} is 9 - 3 - 1.' },
            { text: '5', right: true, why: '{+--} is 9 - 3 - 1 = 5, and 14 / 3 = 4.67 rounds to 5.' },
            { text: '4 with a remainder of 2', why: 'The remainder here is -1, because 14 = 3 * 5 - 1. The digit that fell off was a {-}.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'voltage',
    track: 'first',
    title: 'Three voltages and a switch',
    minutes: 9,
    summary: 'How transistors turn a voltage into its opposite, and what happens in the middle.',
    steps: [
      {
        title: 'A trit is a voltage',
        text: `On this board a wire at +5 volts means {+}, one at 0 volts means {0}, and one at -5 volts means {-}. Three supply lines
          bring these voltages to every chip.

          The circuits show it in colour: {+} is red, {-} is blue, {0} is pale. Nothing else in this program is red or blue, so a coloured
          wire always shows you a real voltage at this moment.`,
        task: {
          text: 'Put the circuits beside this lesson and look around. Drag to move, turn the wheel to go deeper.',
          done: { when: 'view', view: 'explorer' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }],
        },
      },
      {
        title: 'Two kinds of transistor',
        text: `A transistor is a switch that a voltage closes. An **N** transistor closes when its gate is clearly higher than its lower end.
          A **P** transistor closes when its gate is clearly lower than its upper end.

          How much is "clearly"? That is its threshold, and this computer uses two kinds. Some transistors close at a difference of one level,
          5 volts. Others need two levels, 10 volts, and are drawn with a thick bar. The second kind ignores the middle voltage, and that is
          the whole trick behind three-valued circuits.`,
      },
      {
        title: 'The inverter from inside',
        text: `Here are the eight transistors of a **ternary inverter**. It turns {+} into {-}, {-} into {+}, and leaves {0} alone.

          With {+} at the input, the thick N transistor beside the output closes and pulls it down to -5 V. With {-}, the thick P transistor
          pulls it up to +5 V. With {0}, neither of them sees a difference of two levels, so both stay open. The two in the middle, one behind
          the other, now close together and connect the output to 0 V.`,
        task: {
          text: 'Open the inverter that keeps the clock crystal swinging, and go inside.',
          done: { when: 'circuit', path: 'u2/oscillator/amplifier', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u2/oscillator/amplifier', inside: true }],
        },
      },
      {
        title: 'No current at rest',
        text: `Exactly one of the three ways to the supplies is open to the output at any time. So no electrons can run straight from the
          -5 V line to the +5 V line. They only move for a moment, when the output changes, to fill or empty the wire behind it. This idea
          is called CMOS, and it is why a phone does not melt.

          It also means that every change costs energy. That is one reason why faster clocks make chips hot.`,
        widget: {
          kind: 'quiz',
          question: 'The input rises from {0} to {+}. Where do electrons flow at the output?',
          answers: [
            { text: 'From the -5 V line into the output', right: true, why: 'The output falls from 0 V to -5 V. Lower means more electrons, and they come from the most negative line.' },
            { text: 'From the output to the +5 V line', why: 'That would raise the output. But the inverter answers {+} with {-}.' },
            { text: 'From the -5 V line to the +5 V line', why: 'That way is never open: it would be a short circuit.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'gates',
    track: 'first',
    title: 'Gates with three answers',
    minutes: 8,
    summary: 'The handful of gates from which the whole computer is made.',
    steps: [
      {
        title: 'Not, and, or',
        text: `With two values there are 16 different gates with two inputs. With three values there are 19,683. A handful is enough to build a
          computer.

          <STI> turns a trit around, like NOT. <MIN> gives the lower of its two inputs, like AND. <MAX> gives the higher one, like OR. If you
          only use {-} and {+}, they behave exactly like their binary cousins.`,
        widget: { kind: 'gates', names: ['STI', 'MIN', 'MAX'] },
      },
      {
        title: 'Two gates that can add',
        text: `<SUM> adds two trits and forgets the carry: {+} and {+} make 2, which is {+-}, and the last digit is {-}. In binary this job is
          done by XOR.

          <CONS> stands for consensus. It gives the value on which both inputs agree, and {0} when they do not. That is exactly the carry. <ANY>
          gives the input that is not {0}.`,
        widget: { kind: 'gates', names: ['SUM', 'CONS', 'ANY'] },
      },
      {
        title: 'Which gate is it?',
        text: `Try to answer without going back. If you get stuck, think of an example with real trits and check each gate in turn.`,
        widget: {
          kind: 'quiz',
          question: 'Three judges vote {-}, {0} or {+}. Which gate tells you what two of them agree on, and {0} if they do not?',
          answers: [
            { text: 'MIN', why: 'MIN of {0} and {-} is {-}, although the two do not agree.' },
            { text: 'SUM', why: 'SUM of {+} and {+} is {-}: that is the last digit of 2, not an agreement.' },
            { text: 'CONS', right: true, why: 'Consensus: the common value, or {0}.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Choosing one of three',
        text: `A trit can choose between three things at once. The gate for that is the three-way selector <MUX3>: its control input decides which
          of three data inputs goes through.

          It is the most useful part of this computer. The table that translates instructions into control signals consists of almost nothing
          else: [[u1/core/decode/control|the control table]] asks one trit of the instruction after another and follows the answers.`,
        task: {
          text: 'Look at the control table inside the processor.',
          done: { when: 'circuit', path: 'u1/core/decode/control' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/decode/control' }],
        },
      },
      {
        title: 'Binary has its place',
        text: `Many questions inside a computer have only two answers: is the bus busy, was there a hit in the cache? For them a third value
          would be a waste, and a binary inverter needs two transistors where a ternary one needs eight.

          So this machine uses both. Yes-or-no signals run on {-} and {+} only and go through ordinary binary gates. Two small gates translate:
          <ISZ> answers {+} when a trit is {0}, and <ISP> answers {+} when it is {+}.`,
        widget: { kind: 'gates', names: ['NAND2', 'NOR2', 'XOR2', 'ISZ', 'ISP'] },
      },
    ],
  },
  {
    id: 'adding',
    track: 'first',
    title: 'An adder from five gates',
    minutes: 10,
    summary: 'Follow a carry from place to place, on paper, in the circuit and in a program.',
    steps: [
      {
        title: 'Place by place',
        text: `Adding works as you learned it at school: start at the right, write down the last digit, carry the rest. Two trits and a carry add
          up to something between -3 and 3, so the carry is never more than one trit.

          Click the trits of both numbers and watch the carries, which run from right to left.`,
        widget: { kind: 'adder', trits: 4 },
      },
      {
        title: 'Make it carry',
        text: `In balanced ternary a carry is rarer than in binary. Of the nine pairs of trits only two produce one, {+} with {+} and {-} with {-}.
          In binary it is one pair of four.`,
        widget: { kind: 'adder', trits: 4, goal: [13, 1] },
        task: { text: 'Add 13 and 1. The carry has to run through three places.', done: { when: 'solved' } },
      },
      {
        title: 'The same in hardware',
        text: `One place of the adder is a **full adder**: two times SUM, two times CONS and one ANY. The first pair adds the two trits, the
          second pair adds the carry, and ANY joins the two possible carries. At most one of them is not {0}.

          Full adders in rows form [[u1/core/execute/alu/adder|the adder]] of the processor. It computes every sum, every difference and every
          address that programs ask for. Its first block is a plain row of three.`,
        task: {
          text: 'Go into the first full adder of the first block.',
          done: { when: 'circuit', path: 'u1/core/execute/alu/adder/block0/fa0', simple: 'u1/core/execute/alu/adder/fa0' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/execute/alu/adder/block0/fa0', simple: 'u1/core/execute/alu/adder/fa0' }],
        },
      },
      {
        title: 'The same in software',
        text: `The program <ADDER> does with C statements what the circuit does with gates and prints every step. Compare its table with the
          circuit you just saw. Its source is in <C:\\SAMPLES\\ADDER.C>.`,
        task: {
          text: 'Type ADDER 25 38 on the screen.',
          done: { when: 'screen', shows: 'The gates say 63' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'ADDER 25 38' }],
        },
      },
      {
        title: 'Waiting for the carry',
        text: `The last place can only be right when the carry has passed through all places before it. In one row of 18 full adders that is a way
          through 37 gates, and the clock has to wait for it in every cycle.

          The processor has a faster one, the **carry-select** adder. Every block after the first calculates three results at once, for a carry of
          {-}, {0} and {+}, and picks the right one when the carry arrives.`,
        widget: {
          kind: 'quiz',
          question: 'The fast adder needs a way of only 14 gates. What does it cost?',
          answers: [
            { text: 'Nothing, it is simply better', why: 'It calculates two results per block that are thrown away. That takes gates.' },
            { text: 'Almost three times as many gates', right: true, why: '258 instead of 90. More gates for less waiting is one of the oldest trades in computer design.' },
            { text: 'Sometimes a wrong result', why: 'Both adders are exact for every pair of numbers.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'keeping',
    track: 'first',
    title: 'Keeping a trit',
    minutes: 8,
    summary: 'How a circuit remembers, and why this clock has four steps.',
    steps: [
      {
        title: 'A ring that remembers',
        text: `Gates forget at once: when the inputs change, the output follows. To keep a trit, connect two inverters in a ring. The first turns
          {+} into {-}, the second turns it back into {+}, and so each holds the other in place. The same works for {-}, and because these are
          ternary inverters it also works for {0}.

          A **latch** is such a ring with a switch at its entrance. Open the switch, and a new trit walks in. Close it, and the ring keeps it.`,
      },
      {
        title: 'Two latches, one moment',
        text: `If all latches were open at the same time, a new value could race through several of them. So a **flip-flop** uses two, one behind
          the other, which are never open together. The outside sees a change at one precise moment.

          A binary designer needs two clock signals with a pause between them. The clock of this computer is a trit and steps {-}, {0}, {+}, {0}.
          The first latch is open at {-}, the second at {+}, and the pause is the {0} in between.`,
        task: {
          text: 'Pause the machine and make two full clock cycles, a quarter at a time if you like.',
          done: { when: 'stepped', count: 'cycles', times: 2 },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'pause' }, { do: 'step', unit: 'cycle' }, { do: 'step', unit: 'cycle' }],
        },
      },
      {
        title: 'Eighteen in a row',
        text: `A register is a row of 18 flip-flops with a common signal that says "take the new value now". The processor has nine such registers:
          A, B, C, D, E, X, Y, the frame pointer FP and the stack pointer SP. Nine is what two trits can tell apart, and that is why every
          instruction uses two trits to name a register.`,
        task: {
          text: 'Open register A in the register file.',
          done: { when: 'circuit', path: 'u1/core/registers/a' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/registers/a' }],
        },
      },
      {
        title: 'Memory for more',
        text: `A flip-flop takes about 50 transistors for one trit. The memory of this computer holds more than 57 million trits, so real memory chips use much
          smaller cells and read them in rows.

          Millions of equal cells are too many to simulate one by one. So the RAM chips open into a block diagram, worked out from their pins:
          you see which row opens and which column is taken. Everything that thinks, on the other hand, is built from transistors you can visit.`,
        actions: [
          { label: 'Look into a RAM chip', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u5', inside: true }] },
          { label: 'Let the machine run again', run: [{ do: 'run' }] },
        ],
        widget: {
          kind: 'quiz',
          question: 'What would happen if both latches of a flip-flop were open at the same time?',
          answers: [
            { text: 'The value would be lost', why: 'Nothing gets lost, but it would not stop where it should.' },
            { text: 'A new value could run straight through', right: true, why: 'It could even run on into the next flip-flop, and the machine would lose its steps.' },
            { text: 'Nothing, that is how it works', why: 'The {0} in the clock exists precisely to keep that from happening.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
];
