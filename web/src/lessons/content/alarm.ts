import type { Lesson } from '../model';

/** Track 2: the chip that knows the time of day. */
export const ALARM: Lesson[] = [
  {
    id: 'alarm',
    track: 'computer',
    title: 'A clock with an alarm',
    minutes: 12,
    summary: 'Seven counters that know the date, one alarm for everybody, and why a leap year is hard work in ternary.',
    steps: [
      {
        title: 'What day is it?',
        text: `Your computer knows the time as soon as you switch it on. How? The timer [[u10|U10]] beats a hundred times a second, but it has never heard of
          Tuesday.

          That is the job of another chip, [[u23|U23]]. It holds the date, the time of day and one alarm. A real chip of this kind has a small crystal of
          its own and a battery like a coin, so it goes on while everything else is off. The simulator plays both.`,
        task: {
          text: 'Type DATE',
          done: { when: 'screen', shows: 'Today is' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DATE' }],
        },
      },
      {
        title: 'Seven counters',
        text: `Inside U23 a divider counts five million clock cycles. Then one second is over, and the counter for the seconds takes a step.

          After 59 comes 0, and a carry goes to the minutes, just as with an old mileage counter in a car. Hour, day, weekday, month and year follow in the
          same way. At midnight on New Year's Eve all seven change on one clock edge.

          Go into the part and look for the wires that lead from one counter to the next.`,
        task: {
          text: 'Open the seven counters.',
          done: { when: 'circuit', path: 'u23/time', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u23/time', inside: true }],
        },
      },
      {
        title: 'The 29th of February',
        text: `A leap year can be divided by four. A binary chip sees that at a glance: the two lowest bits are 0. Here ternary is **worse**. The places of a
          number are worth 1, 3, 9, 27 and so on, and divided by four they leave 1, -1, 1, -1. So the part [[u23/time/leap|leap]] has to look at every trit of the
          year, and adds and takes away in turn.

          From 1980 to 2099, the years that TernDOS allows, "every fourth year" is the whole rule.`,
        widget: {
          kind: 'quiz',
          question: 'Try it with a small number: {+0+} is 10. Which remainder does the rule give?',
          answers: [
            { text: '2', right: true, why: 'The + at 1 counts 1, and the + at 9 counts 1 again. Together 2, and 10 is 2 times 4 and 2 more.' },
            { text: '0', why: 'That would be right if 9 counted -1. But 9 is 2 times 4 and 1 more, so it counts 1.' },
            { text: '1', why: 'You have found one of the two {+}. The other one counts as well.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'One comparison is enough',
        text: `The alarm is a second row of registers: year, month, day, hour, minute, second. How does the chip compare six numbers with six others?

          It does not. Written side by side they are **one** number of 29 trits, and the later moment is the larger number. So one subtraction tells everything.
          To subtract, the alarm goes through one inverter for each trit. A binary chip would have to add 1 as well.`,
        task: {
          text: 'Open the alarm, and find the inverters called minus_alarm.',
          done: { when: 'circuit', path: 'u23/alarm', inside: true },
          help: [{ do: 'views', views: ['lessons', 'explorer'] }, { do: 'circuit', path: 'u23/alarm', inside: true }],
        },
      },
      {
        title: 'Set it and wait',
        text: `Now use it. <AT> waits for a time and then runs a command. So that you need not wait until noon, make it noon: <TIME> sets the clock. Do not worry, we
          put it right at the end.

          While <AT> waits, it does nothing at all. It does not look at the clock again and again. It sleeps, and the chip will ring.`,
        task: {
          text: 'Type TIME 12:00, then AT 12:00:05 CALC 6*7, and wait five seconds.',
          done: { when: 'program', name: 'CALC' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'TIME 12:00' },
            { do: 'type', text: 'AT 12:00:05 CALC 6*7' },
          ],
        },
      },
      {
        title: 'Who hears it ring?',
        text: `The alarm raises interrupt line 9. It leads to [[u24|U24]], the second interrupt controller, which passes it on to the processor through the first one,
          U9. The kernel wakes up.

          There is only one alarm, but many programs may wait. So the kernel keeps a list and always sets the chip to the earliest time on it. When it rings, the
          kernel wakes that program and sets the next time.`,
        widget: {
          kind: 'quiz',
          question: 'One program waits for 9:00. Now a second one wants to be woken at 8:30. What does the kernel do?',
          answers: [
            { text: 'It sets the chip to 8:30, and to 9:00 after that', right: true, why: 'The earliest time goes into the chip. The list remembers the other one.' },
            { text: 'It refuses, because the alarm is taken', why: 'Then one waiting program would lock out all others. The list is there to avoid that.' },
            { text: 'It looks at the clock every second from now on', why: 'It could, but then it would wake up 1,800 times for nothing.' },
          ],
        },
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
      {
        title: 'Somebody turns the hands',
        text: `Suppose the alarm is set to 13:00, and at 12:10 somebody sets the clock to 13:05. The moment 13:00 never comes. Is the alarm lost?

          Only if the chip asked "equal?". It asks "**reached?**", so 13:05 is good enough. Try it: the & at the end lets <AT> wait in the background, so that you
          can go on typing. <PS> shows it sleeping.`,
        task: {
          text: 'Type TIME 12:10, then AT 13:00 CALC 1+1 > NUL & and PS, and then TIME 13:05',
          done: { when: 'program', name: 'CALC' },
          help: [
            { do: 'views', views: ['lessons', 'screen'] },
            { do: 'type', text: 'TIME 12:10' },
            { do: 'type', text: 'AT 13:00 CALC 1+1 > NUL &' },
            { do: 'type', text: 'PS' },
            { do: 'type', text: 'TIME 13:05' },
          ],
        },
      },
      {
        title: 'The real time again',
        text: `The clock now goes wrong by hours, and it would stay so. <DATE /HOST> takes the time of your real computer again. The part [[u23/receiver|receiver]] brings
          it in, as a radio clock gets it from a transmitter. It is the one part of U23 that is not made of gates.

          The panel **Hardware** says how often it does so. With **Never** the chip counts by itself. Slow the machine down to 1 MHz then, and one of its seconds
          takes five of yours. More about interrupts is in [[book:4-machine/11-bus-interrupts-dma|the book]].`,
        task: {
          text: 'Type DATE /HOST',
          done: { when: 'screen', shows: 'DATE /HOST' },
          help: [{ do: 'views', views: ['lessons', 'screen'] }, { do: 'type', text: 'DATE /HOST' }],
        },
      },
    ],
  },
];
