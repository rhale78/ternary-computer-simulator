import type { Lesson } from '../model';

export const THREADS: Lesson[] = [
  {
    id: 'threads',
    track: 'computer',
    title: 'Two threads and one counter',
    minutes: 15,
    summary: 'Several threads in one program, how an addition gets lost between three instructions, and how two locks can stop everything.',
    steps: [
      {
        title: 'Several things at once',
        text: `So far every program did one thing after the other. A program can also start **threads**. Each is a run through the same code, with registers and
          a stack of its own. The variables of the program belong to all of them.

          <THREADS> starts six. Each looks for prime numbers in its own part of the numbers and draws its own bar. There is still only one processor: the timer
          interrupts one thread, and the kernel lets another go on.`,
        task: {
          text: 'Type THREADS and watch the bars grow.',
          done: { when: 'screen', shows: 'Six threads count prime numbers' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'break' }, { do: 'type', text: 'THREADS' }],
        },
      },
      {
        title: 'Count together',
        text: `Six bars are easy, because each thread has its own numbers. Now two threads add 1 to the **same** variable, half a million times each. That makes a
          million.

          It should. <RACE> tries it twice, the second time with a remedy that comes later. Look at the first line, and run it more than once: the
          number that is missing changes. Nobody has planted the mistake.`,
        task: {
          text: 'Type RACE and wait for the first line.',
          done: { when: 'screen', shows: ' lost' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'break' }, { do: 'type', text: 'RACE' }],
        },
      },
      {
        title: 'Three instructions',
        text: `In C the addition is one line, <counter++>. The compiler makes three instructions of it: load the counter into register B, add 1, store B. Between any
          two of them the timer can strike.

          Each thread has its own register B, because the kernel puts the registers away when it switches, and brings them back later. The counter in
          memory exists only once.`,
        widget: { kind: 'threads', program: 'counter', goal: 'lost' },
        task: { text: 'Let both threads finish so that the counter says 1 in the end, not 2.', done: { when: 'solved' } },
      },
      {
        title: 'Catch it in the act',
        text: `That was a model. Now the real machine. The button starts <RACE> and stops it in front of a store that does damage: B should be one more than the
          counter in memory, and is not.

          The code view shows the three instructions. Beside it are B and, in the line above the memory table, the counter as a word. This thread had to
          pause while the other one was counting, and knows nothing of it.`,
        task: {
          text: 'Stop the machine at the bad moment.',
          done: { when: 'paused' },
          help: [
            { do: 'views', views: ['lessons', 'code', 'machine'] },
            { do: 'break' },
            { do: 'type', text: 'RACE' },
            { do: 'await', program: 'RACE' },
            { do: 'stopAt', program: 'RACE', function: 'count', instruction: 'ST', condition: '[counter] != B - 1', show: 'counter' },
          ],
        },
      },
      {
        title: 'The damage is done',
        text: `Let the thread finish this line, and watch the counter. It jumps back to the number in B. All that the other thread has counted in its time is gone,
          often tens of thousands of additions at once.

          The processor did nothing wrong, and neither did the kernel. The program relied on three instructions being one.`,
        task: {
          text: 'Step one line further.',
          done: { when: 'stepped', count: 'instructions', times: 1 },
          help: [{ do: 'step', unit: 'line' }],
        },
      },
      {
        title: 'One at a time',
        text: `The remedy is a **mutex**, short for mutual exclusion. It is a variable that at most one thread can have. <mutex_lock> takes it, or sleeps until it is
          free. <mutex_unlock> gives it back, straight to whoever waits longest.

          The timer still strikes between load and store. But the other thread then stops at the door. Try to lose an addition now.`,
        widget: { kind: 'threads', program: 'mutex', goal: 'correct' },
        task: { text: 'Bring both threads to the end, in any order you like.', done: { when: 'solved' } },
      },
      {
        title: 'What it costs',
        text: `The second line of <RACE> does only a tenth of the additions and takes longer all the same. Taking a mutex and giving it back costs about 170 cycles here, even
          when nobody else wants it. The addition itself costs a few.

          So a good program holds a mutex rarely, and for a short time, but always when it changes something that others change too.`,
        widget: {
          kind: 'quiz',
          question: 'One thread changes the counter, the other one only prints it now and then. Must both take the mutex?',
          answers: [
            { text: 'No. Reading one word is a single load, so it gets the old number or the new one', right: true, why: 'Either is a number that the counter really had. With two variables that belong together it would be different.' },
            { text: 'Yes, or the counter loses additions', why: 'Additions get lost when two threads store. The one that only reads never overwrites anything.' },
            { text: 'Yes, or it may print half a number', why: 'A word is loaded in one piece. That can happen with something larger, such as a text that is just being changed.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Two things in one step',
        text: `A mutex sends those who wait to sleep, and needs the kernel for that. The simplest lock of all is one word and one instruction: <SWP A, [X]>. It puts A into the word and brings
          back what stood there, and no interrupt can come in between. In C it is called <__swap>.

          Whoever wants to go in writes a 1 and looks what came back. A 0 means: it was free, and now it is mine. <SPIN> tries it three times: first look and then close, then with the
          exchange, then with the exchange and good manners.`,
        task: {
          text: 'Type SPIN and compare the three lines.',
          done: { when: 'screen', shows: 'times in vain: correct' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'break' }, { do: 'type', text: 'SPIN' }],
        },
      },
      {
        title: 'Two doors',
        text: `With two mutexes there is a new trap. The first thread takes <left> and then wants <right>. The second one takes them the other way round.

          Most of the time that goes well. You are the timer again: find the order in which it does not.`,
        widget: { kind: 'threads', program: 'two', goal: 'stuck' },
        task: { text: 'Bring both threads to a point where neither can go on.', done: { when: 'solved' } },
      },
      {
        title: 'Five philosophers',
        text: `What you have built is called a **deadlock**. The best-known one sits at a round table: five philosophers, and one fork between every two plates. Whoever wants to
          eat needs both forks, and takes the left one first.

          In <PHILO> every philosopher is a thread and every fork a mutex. For some seconds, or half a minute, they think and eat. Then all five have a left fork in
          the same moment.`,
        task: {
          text: 'Type PHILO and wait until nobody moves.',
          done: { when: 'screen', shows: 'This is a deadlock' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'run' }, { do: 'break' }, { do: 'type', text: 'PHILO' }],
        },
      },
      {
        title: 'Who waits for whom',
        text: `The kernel knows which mutex a sleeping thread waits for, and who has it. Follow that from one thread to the next: when you come back to the first, none of
          them will ever wake up.

          The operating system view does this and names the circle. <PS> on another screen does it too: press Alt+F2 there and type it.`,
        task: {
          text: 'Open the operating system view and find the five threads.',
          done: { when: 'view', view: 'system' },
          help: [{ do: 'views', views: ['lessons', 'system', 'screen'] }],
        },
      },
      {
        title: 'A way out',
        text: `The kernel does not help them. It could only take a fork away from somebody, who is not prepared for that. The program has to be written so that there can be no
          circle.

          <PHILO SAFE> numbers the forks and has everybody take the lower number first. For four philosophers that is the left fork. For the fifth it is the right
          one.`,
        actions: [{ label: 'Start PHILO SAFE', run: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'break' }, { do: 'type', text: 'PHILO SAFE' }] }],
        widget: {
          kind: 'quiz',
          question: 'Why can there be no circle any more?',
          answers: [
            { text: 'Because there are more forks now', why: 'There are still five. Only the order has changed.' },
            { text: 'Because everybody who waits for a fork has only forks with lower numbers', right: true, why: 'So along the chain of those who wait the numbers always rise. A circle would have to come down again somewhere.' },
            { text: 'Because the fifth philosopher never eats', why: 'All five eat. The fifth one only reaches for the other side first.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
];
