import type { Lesson } from '../model';

/** Track 2: from the board to the operating system. */
export const COMPUTER: Lesson[] = [
  {
    id: 'board',
    track: 'computer',
    title: 'A walk over the board',
    minutes: 8,
    summary: 'Twenty-five chips, three groups of wires, and who talks to whom.',
    steps: [
      {
        title: 'The parts',
        text: `U1 is the processor. U3 leads to the memory: six chips of RAM, U4 to U6 and U20 to U22, the ROM U7 with the first program after power-on, and the
          video chip U8, which reads its own memory sixty times a second and paints the screen.

          The others belong to the outside world: U9 and U24 collect requests for attention, U10 is the timer, U11 the keyboard and mouse, U12 the
          disk, U13 the shared folder, U14 the loudspeaker, U15 the serial port, U16 the network, U23 the clock with the date. U17 counts, and U18 has pins for
          whatever you want to connect. Two help the processor: U19 moves blocks of memory, and U25 calculates with a point. U2 gives them all their beat.`,
        task: {
          text: 'Open the board beside this lesson.',
          done: { when: 'view', view: 'explorer' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: '' }],
        },
      },
      {
        title: 'Where, what and how',
        text: `The chips share three groups of wires. The **address** wires say where: 18 trits can name 387 million places. The **data** wires carry
          the contents. The **control** wires say whether to read or to write, and when the answer is ready.

          You can hide each group above the drawing. Leave only the address wires on, then only the data wires, and watch how the same few lines
          serve everybody in turn. A chip that is not asked lets go of the data wires, and a weak resistor keeps them at 0 volts.`,
      },
      {
        title: 'Three trytes at a time',
        text: `The memory is split into three banks, and the lowest trit of an address says which bank holds it. Three neighbouring trytes therefore
          always lie in three different banks and can be fetched at the same moment, over 27 data wires.

          An instruction is never longer than three trytes. So one fetch always brings a whole one, wherever it starts. [[u3|The memory
          controller]] only has to work out the rows and turn the three pieces into the right order.`,
        task: {
          text: 'Go into the memory controller.',
          done: { when: 'circuit', path: 'u3' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u3', inside: true }],
        },
      },
      {
        title: 'Slow enough to see',
        text: `At 5 MHz the wires change five million times a second, and you only see a blur. The slider at the top slows the clock down, to one cycle
          per second if you like. The computer keeps working, just very patiently.

          Below about ten thousand cycles per second every single cycle is really worked out by the circuit you are looking at.`,
        actions: [{ label: 'Back to 5 MHz', run: [{ do: 'clock', hz: 5_000_000 }] }],
        task: {
          text: 'Set the clock to 10 Hz or less and watch the wires between U1 and U3.',
          done: { when: 'clock', atMost: 10 },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: '' }, { do: 'clock', hz: 10 }],
        },
      },
    ],
  },
  {
    id: 'instruction',
    track: 'computer',
    title: 'One instruction at a time',
    minutes: 10,
    summary: 'Stop the machine, look at its registers, and let it take single steps.',
    steps: [
      {
        title: 'Stop',
        text: `The processor does the same thing over and over: fetch an instruction, find out what it means, carry it out, go on to the next. To see it
          you have to stop it first.

          The code view shows the instruction it is about to carry out in gold. Beside it are the registers, each with its 18 trits.`,
        actions: [{ label: 'Back to 5 MHz', run: [{ do: 'clock', hz: 5_000_000 }, { do: 'run' }] }],
        task: {
          text: 'Pause the machine.',
          done: { when: 'paused' },
          help: [{ do: 'views', views: ['lessons', 'code', 'machine'] }, { do: 'pause' }],
        },
      },
      {
        title: 'Three steps',
        text: `Each step carries out one instruction. Look at what changes: often it is one register, sometimes a place in memory, and always the
          program counter PC, which says where the next instruction is.

          If the machine is asleep, waiting for a key, the steps lead through the kernel, which wakes up a hundred times a second to look after
          its programs.`,
        task: {
          text: 'Make at least three steps.',
          done: { when: 'stepped', count: 'instructions', times: 3 },
          help: [{ do: 'pause' }, { do: 'step', unit: 'instruction' }, { do: 'step', unit: 'instruction' }, { do: 'step', unit: 'instruction' }],
        },
      },
      {
        title: 'What an instruction is made of',
        text: `An instruction is a number like any other. The highest trit of its first tryte gives the form. {-} means registers only. {0} means that
          a constant of one tryte follows, {+} one of two trytes. The next four trits name the operation, and the last two pairs name registers.

          So the length is the form plus two. The hardware feeds that trit straight into the adder that works out the next address, as its carry.`,
        widget: {
          kind: 'quiz',
          question: 'ADD A, B adds two registers. How many trytes does it take?',
          answers: [
            { text: 'One', right: true, why: 'Registers only: the form is {-}, and -1 + 2 = 1.' },
            { text: 'Two', why: 'That would be ADD A, B, 5 with a small constant, form {0}.' },
            { text: 'Three', why: 'That is the form {+}, for constants that need a whole word.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Less, equal, greater',
        text: `After a calculation the flag S holds the sign of the result, and a sign is a trit. So one comparison gives one of three answers.

          <CMP A, B> compares, and <BR3 less, greater> then goes one of three ways: to the first address for {-}, to the second for {+}, and simply
          on for {0}. A binary processor needs two branches for that. In Tern C the statement is called <branch>.`,
        actions: [{ label: 'Let the machine run', run: [{ do: 'run' }] }],
        widget: {
          kind: 'quiz',
          question: 'A is 7 and B is 12. What is in flag S after CMP A, B?',
          answers: [
            { text: '{-}', right: true, why: '7 - 12 = -5, and the sign of -5 is {-}: A is less than B.' },
            { text: '{0}', why: 'That would mean that A and B are equal.' },
            { text: '{+}', why: 'That would mean that A is greater. CMP subtracts B from A.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'program',
    track: 'computer',
    title: 'From C to the screen',
    minutes: 10,
    summary: 'Write a program, translate it, and follow one letter down to the pixels.',
    steps: [
      {
        title: 'Read it',
        text: `This is an ordinary C program, with one addition: <%t> prints a number in ternary. It lies on the disk of the simulated computer, and
          everything you need to change it is there too: an editor, a compiler and an assembler, all running on ternary hardware.`,
        task: {
          text: 'Show the program with TYPE C:\\SAMPLES\\HELLO.C',
          done: { when: 'screen', shows: 'int main(void)' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'TYPE C:\\SAMPLES\\HELLO.C' }],
        },
      },
      {
        title: 'Run it',
        text: `The compiler has already turned the text into machine instructions and saved them as <HELLO.EXE>. When you type its name, the system
          looks for the file, finds free memory, copies the program there, corrects all addresses in it and jumps to its first instruction.`,
        task: {
          text: 'Type HELLO',
          done: { when: 'screen', shows: 'Hello from a computer' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'HELLO' }],
        },
      },
      {
        title: 'See the instructions',
        text: `<DUMP> shows the file as the machine sees it: numbers. Each tryte appears three times, in decimal, in trits and in base 27.

          In the debugger you can see the same numbers as assembly, line by line below the C code they came from. Stop at a line by clicking into
          the margin beside it, then run the program again. **Variables** beside or under the code then lists what each variable holds, and F10 goes
          to the next line.`,
        task: {
          text: 'Type DUMP C:\\SAMPLES\\HELLO.EXE 0 54',
          done: { when: 'screen', shows: '0000101T1' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DUMP C:\\SAMPLES\\HELLO.EXE 0 54' }],
        },
      },
      {
        title: 'The way of a letter',
        text: `How does the H get onto the screen? The program calls <puts>, which collects the text and asks the kernel to write it, with the instruction
          <INT 33>. The kernel finds the console of the program and stores the H and its colour in the memory of [[u8|the video chip]].

          The video chip reads that place sixty times a second, looks up the shape of the letter in its character memory, and sends nine pixels per
          line to the monitor. From there on it is up to your eyes.`,
        actions: [{ label: 'Show the video chip', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8', inside: true }] }],
      },
      {
        title: 'Your own',
        text: `<EDIT> is the editor. Write a small program, or change HELLO.C, and press F5: the compiler runs, and if it finds a mistake, the editor
          takes you to the line. Alt opens the menus, and Alt with X leaves the editor.

          <EDIT> <FIRST.C> starts with an empty file of that name.`,
        task: {
          text: 'Start the editor with EDIT FIRST.C',
          done: { when: 'program', name: 'EDIT' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'EDIT FIRST.C' }],
        },
      },
    ],
  },
  {
    id: 'picture',
    track: 'computer',
    title: 'From memory to the screen',
    minutes: 8,
    summary: 'How two trytes become a letter of light, and what travels through the monitor cable.',
    steps: [
      {
        title: 'Two trytes per character',
        text: `The screen has 80 columns and 25 lines, and each place has two trytes in the video memory: the number of the character and its colours. That
          is all the processor writes. It never touches a single dot.

          The number is the one from Unicode, so H is 72. Three trits choose one of 27 colours for the character, three more one for the ground
          behind it, and the last three make it underlined or struck through, blinking or italic, bold or dim.`,
        actions: [{ label: 'Show the video chip', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8' }] }],
        widget: {
          kind: 'quiz',
          question: 'How many trytes does the picture of a full text screen take?',
          answers: [
            { text: '4,000', right: true, why: '80 times 25 are 2,000 places, with two trytes each.' },
            { text: '2,000', why: 'That would be the characters without their colours.' },
            { text: '288,000', why: 'That is the number of dots, 720 times 400. Text does not store them, it looks them up.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'From a number to dots',
        text: `The dots come from the character generator, a small memory inside the video chip. It holds sixteen rows of nine trits for each
          character. A trit is one dot: {-} is dark, {+} is bright, and {0} is half bright, which makes slanted lines look smooth.

          The chip counts lines and dots, works out which character is there, fetches its row, and finds the colours in the palette.`,
        task: {
          text: 'Open the inside of the video chip and follow the way from the memory to the four wires.',
          done: { when: 'circuit', path: 'u8', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u8', inside: true }],
        },
      },
      {
        title: 'One line after the other',
        text: `The cable does not carry a picture, it carries one dot after the other. A beam goes through 525 lines, sixty times per second, and
          the three wires for red, green and blue say how bright it is at this moment.

          The view **Video signals** shows these wires as an oscilloscope does. Each peak is a bright dot, and the strip above the curves is
          the piece of the picture they draw. Click into the small screen to choose another line.`,
        task: {
          text: 'Open the video signals.',
          done: { when: 'view', view: 'signals' },
          help: [{ do: 'views', views: ['lessons', 'signals'] }],
        },
      },
      {
        title: 'The wire that keeps time',
        text: `The monitor has to know where a line and a picture begin. The wire SYNC tells it. It is {0} while the picture is drawn, {-} in the
          pause at the end of a line and {+} in the pause at the end of a picture.

          In the pauses the beam runs back, and the colours are black. A VGA cable needs two wires for the same message, because a binary wire
          has only two states.`,
        widget: {
          kind: 'quiz',
          question: 'SYNC goes from {0} to {-}. What does the monitor do?',
          answers: [
            { text: 'It brings the beam back to the left edge.', right: true, why: 'The line is over. The next one begins a little lower.' },
            { text: 'It brings the beam back to the top.', why: 'That is the end of the whole picture, and SYNC is {+} then.' },
            { text: 'It draws a dark dot.', why: 'Dark dots are said by the colour wires, with {-} in all their trits.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Catch the beam',
        text: `At full speed a line is over in 32 millionths of a second. Stop the machine, and the beam stops too. The gold mark shows where it is,
          and the table **On the wires in this cycle** says what the chip sends.

          One clock cycle later the beam is five or six dots further on. That is why the picture needs a chip of its own: the processor
          could never bring the dots fast enough.`,
        actions: [{ label: 'Let the machine run again', run: [{ do: 'run' }] }],
        task: {
          text: 'Pause, then step at least five clock cycles and watch the mark move.',
          done: { when: 'stepped', count: 'cycles', times: 5 },
          help: [
            { do: 'views', views: ['lessons', 'signals'] },
            { do: 'pause' },
            { do: 'step', unit: 'cycle' },
            { do: 'step', unit: 'cycle' },
            { do: 'step', unit: 'cycle' },
            { do: 'step', unit: 'cycle' },
            { do: 'step', unit: 'cycle' },
          ],
        },
      },
    ],
  },
  {
    id: 'processes',
    track: 'computer',
    title: 'Many programs, one processor',
    minutes: 8,
    summary: 'How a hundred interruptions per second make several programs run at once.',
    steps: [
      {
        title: 'Who is running?',
        text: `The processor carries out one instruction after another and knows nothing about programs. The impression that several run at once is the
          work of the operating system.

          <PS> lists all processes. Three of them are command shells, one for each screen: Alt+F1, Alt+F2 and Alt+F3 switch between them. Most
          processes sleep until something happens.`,
        task: {
          text: 'Leave the editor if it is open, and type PS',
          done: { when: 'screen', shows: 'IDLE' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'PS' }],
        },
      },
      {
        title: 'The beat',
        text: `The timer U10 counts clock cycles down to zero, a hundred times a second, and then raises a wire. The processor finishes what it is doing,
          saves the program counter and the flags, and jumps into the kernel. That is an **interrupt**.

          After nine such beats a program has used up its slice. The kernel stores its registers, takes those of the next program that is ready, and
          returns. The interrupted program never notices.`,
        actions: [{ label: 'Show the timer', run: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u10', inside: true }] }],
      },
      {
        title: 'Watch them share',
        text: `The view of the operating system shows every process with its state, what it waits for, its share of the processor, and the map of the memory.

          <PIPES> starts two helpers. One produces numbers, one filters the primes, and the third prints them. A pipe connects each with the next, and
          whoever is too fast has to wait.`,
        task: {
          text: 'Open the operating system view and start PIPES.',
          done: { when: 'program', name: 'PIPES' },
          help: [{ do: 'views', views: ['lessons', 'system', 'screen'] }, { do: 'type', text: 'PIPES' }],
        },
      },
      {
        title: 'Doing nothing well',
        text: `Most of the time nobody has anything to do. Then the kernel runs the process <IDLE>, which consists of little more than the instruction
          <HLT>. The processor stops, and no wire changes until the next interrupt.`,
        widget: {
          kind: 'quiz',
          question: 'Why not simply let IDLE run around in a loop?',
          answers: [
            { text: 'A loop would fill the memory', why: 'A loop needs no memory at all. It is the same few instructions again and again.' },
            { text: 'A loop makes wires change, and that costs energy', right: true, why: 'Electrons only move when something changes. A sleeping processor is a cool processor.' },
            { text: 'The timer could not interrupt a loop', why: 'It could. Interrupts come between any two instructions.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
  {
    id: 'locks',
    track: 'computer',
    title: 'Locks, from C to transistors',
    minutes: 12,
    summary: 'Why two programs that share something get in each other\'s way, and what helps.',
    steps: [
      {
        title: 'The lost update',
        text: `Two processes count to 18,000 together. Each adds 1 to the same number, 9,000 times. The first line of the output says that a good part
          of the additions is lost, and every run loses a different number.`,
        task: {
          text: 'Type LOCKS and wait for all three lines.',
          done: { when: 'screen', shows: 'additions are lost' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'LOCKS' }],
        },
      },
      {
        title: 'What went wrong',
        text: `Adding 1 to a number in memory takes three steps: read it, add, write it back. Suppose the first process has just read 500 when its time is
          up. The second one gets the processor and counts up to 900. Then the first one goes on where it was, adds 1 to its 500, and writes 501.

          Four hundred additions are gone. Nobody made a mistake, only the moment was unlucky.`,
        widget: {
          kind: 'quiz',
          question: 'At which moment is it harmless to interrupt the first process?',
          answers: [
            { text: 'Between reading and adding', why: 'It then holds an old number and will write it back later.' },
            { text: 'Between adding and writing', why: 'That is the worst moment. The finished sum is already out of date when it is written.' },
            { text: 'After writing, before reading again', right: true, why: 'It holds nothing in its hands. The next thing it does is to read the latest number.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Take turns',
        text: `A **lock** makes the three steps one: whoever wants to count takes the lock, and everybody else waits until it is given back.

          In the last line of the output two processes manage that with ordinary memory. Each one says "I want to", then "after you", and waits while
          the other one wants to and it is the other one's turn. Gary Peterson found this in 1981. It works because at most one of them can be
          the last to say "after you".`,
        actions: [{ label: 'Show the source', run: [{ do: 'type', text: 'TYPE C:\\SAMPLES\\LOCKS.C | MORE' }] }],
      },
      {
        title: 'Locks in the kernel',
        text: `The kernel has the same problem. While it writes a directory to the disk, another process may want to change the same directory. So it has
          locks with names: file system, disk, host bridge, sound, loader and one per screen.

          A process that finds a lock taken goes to sleep and is put into the queue of that lock. The view shows who holds each lock, who waits, and
          how often there was a queue.`,
        task: {
          text: 'Open the operating system view and find the locks.',
          done: { when: 'view', view: 'system' },
          help: [{ do: 'views', views: ['lessons', 'system', 'screen'] }],
        },
      },
      {
        title: 'Down to the transistors',
        text: `And how does the kernel protect its own list of locks? With the instruction <DI>: from now on, no interrupts. It sets one trit in the flag
          register to {-}.

          That trit runs to [[u1/core/control/interrupt|the interrupt gate]] of the processor. As long as it is not {+}, the request from the timer
          does not get through, whatever it does. So the deepest foundation of every lock in this system is a handful of transistors, and you can
          look at them.`,
        task: {
          text: 'Go to the interrupt gate.',
          done: { when: 'circuit', path: 'u1/core/control/interrupt' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/control/interrupt', inside: true }],
        },
      },
    ],
  },
  {
    id: 'protection',
    track: 'computer',
    title: 'Keeping programs apart',
    minutes: 10,
    summary: 'A wild pointer, the page guard that stops it, and a trit that says who is in charge.',
    steps: [
      {
        title: 'A wild pointer',
        text: `All programs lie in the same memory, and a pointer is only a number. With one wrong number a program writes into another one, or into the
          kernel. On early home computers that was the end: the whole machine stood still.

          <OUTSIDE> does it on purpose. It reads a variable of its own, and then writes to address 400,000, where nothing belongs to it.`,
        actions: [{ label: 'Show the source', run: [{ do: 'type', text: 'TYPE C:\\SAMPLES\\OUTSIDE.C | MORE' }] }],
        task: {
          text: 'Type OUTSIDE and see how far it gets.',
          done: { when: 'screen', shows: 'OUTSIDE was stopped' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'OUTSIDE' }],
        },
      },
      {
        title: 'The page guard',
        text: `The kernel did not watch the program. It cannot, because while a program runs, the kernel does not. The processor did it.

          Memory is divided into **pages** of 729 trytes. The [[u1/core/guard|page guard]] has 27 entries. Each holds the number of a page and one trit: {+} for
          reading and writing, {0} for reading only. It compares the address of every load and store with three of them, in the same cycle in
          which the access would begin. If nothing fits, the access never reaches the bus.`,
        task: {
          text: 'Open the page guard in the circuits.',
          done: { when: 'circuit', path: 'u1/core/guard' },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u1/core/guard', inside: true }],
        },
      },
      {
        title: 'Asking the kernel',
        text: `27 entries are not many: the memory has more than a thousand pages. So the guard is only a short list of the pages used last. The full table is
          kept by the kernel.

          When an access is refused, the processor traps into the kernel. If the page belongs to the program, the kernel writes an entry and
          returns to the same instruction, which now succeeds. That takes a few dozen cycles, and the program notices nothing. If it does not, the
          kernel stops the program and says so.`,
        widget: {
          kind: 'quiz',
          question: 'A program goes through a large table of its own, page after page. What happens at each new page?',
          answers: [
            { text: 'It is stopped, because the guard does not know the page', why: 'The guard asks first. The kernel finds the page in its table and allows it.' },
            { text: 'One access is refused, the kernel adds an entry, and it goes on', right: true, why: 'And the next 728 trytes of that page cost nothing extra.' },
            { text: 'Nothing, the guard knows all pages of a program', why: 'It has only 27 entries, and a program can have hundreds of pages.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Who is in charge',
        text: `A lock is worth little if everybody has the key. If any program could write entries into the guard, it could let itself in everywhere.

          So the processor knows its **mode**. It is one trit of the flags: {-} the kernel, {0} a trusted program, {+} an ordinary one. In mode {+} the
          instructions <MTS>, <OUT>, <DI> and <HLT> are forbidden. Every trap switches to {-}, and the way back restores the old mode. The only
          door into the kernel is a system call, and behind it stands the kernel's own code.

          The register view shows the mode among the flags.`,
        widget: {
          kind: 'quiz',
          question: 'Why must <DI> be forbidden, although it touches no memory?',
          answers: [
            { text: 'Because it is slow', why: 'It takes one cycle, like most instructions.' },
            { text: 'Because without interrupts the kernel would never get the processor back', right: true, why: 'The timer interrupt is what ends a time slice. A program that turns it off keeps the machine for itself.' },
            { text: 'Because it changes the flags', why: 'So does every addition.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Without the guard',
        text: `The panel **Hardware** at the top has a switch for the page guard. It is a trit of the register CFG, and the kernel sets it when it starts.

          Switch it off and run <OUTSIDE> again. Now it gets to its last line. This time nobody needed that memory. With another address it
          would have been a text that you had not saved.`,
        task: {
          text: 'Switch the page guard off, and type OUTSIDE again.',
          done: { when: 'screen', shows: 'Nobody has stopped me' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'features', change: { guard: false } },
            { do: 'type', text: 'OUTSIDE' },
          ],
        },
      },
      {
        title: 'What it costs, and what it does not do',
        text: `Switch the guard on again. It is made of 47,000 transistors, more than the register file, and a program that uses many pages runs a little slower,
          because the kernel has to fill in entries. For BASIC with a program of 1,000 lines it is 3 percent.

          It protects against mistakes, not against malice. A program that calls itself trusted is believed here, as <LOCKS> and <SPEED> are,
          because they have to switch interrupts off. A system for many users would ask who has written the program.`,
        actions: [{ label: 'Switch the page guard on', run: [{ do: 'features', change: { guard: true } }] }],
        task: {
          text: 'Switch the page guard on again.',
          done: { when: 'feature', name: 'guard', is: true },
          help: [{ do: 'features', change: { guard: true } }],
        },
      },
    ],
  },
];
