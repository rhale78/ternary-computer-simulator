import type { Lesson } from '../model';

const B0 = 9;

/** Track 2: wires to the world outside. */
export const PINS: Lesson[] = [
  {
    id: 'pins',
    track: 'computer',
    title: 'Pins and counters',
    minutes: 9,
    summary: 'Lamps and switches on the computer, and pulses that nobody has to make.',
    steps: [
      {
        title: 'A pin is a wire of your own',
        text: `Most wires of the board already have a job. The chip U18 has 18 pins that have none: whatever you connect to them is up to you. Each pin
          carries one trit, {+}, {0} or {-}.

          A pin works in one of two ways. As an **output** the computer sets its level, for example for a lamp. As an **input** the level comes
          from outside, for example from a switch. An input without a wire is pulled to {0} by a resistor.`,
        task: {
          text: 'Open the view **Pins**, a test bench with switches and lamps.',
          done: { when: 'view', view: 'pins' },
          help: [{ do: 'views', views: ['lessons', 'pins'] }],
        },
      },
      {
        title: 'A light that runs',
        text: `The sample LIGHTS makes the nine pins of bank A outputs. In each step it writes one word, and that word has a trit for every pin: {+} for
          the lamp in front, {-} for the one behind it, {0} for the rest.

          Bank B stays as it was, all inputs.`,
        task: {
          text: 'Start LIGHTS.',
          done: { when: 'program', name: 'LIGHTS' },
          help: [
            { do: 'views', views: ['lessons', 'pins'] },
            { do: 'type', text: '\\SAMPLES\\LIGHTS' },
            { do: 'await', program: 'LIGHTS' },
          ],
        },
      },
      {
        title: 'A switch that is heard at once',
        text: `Now you are the world outside. LIGHTS reads the switch at B0: on {-} the light runs down, on {+} it runs up again.

          Beside B0 it says **input, awaited**. The program sleeps, and it does not ask the pin over and over. U18 remembers that a pin has
          changed and asks for an interrupt, and that wakes the program.`,
        task: {
          text: 'Put the switch at B0 on {-} and watch the light turn round.',
          done: { when: 'pin', pin: B0, outside: -1 },
          help: [
            { do: 'views', views: ['lessons', 'pins'] },
            { do: 'pin', pin: B0, level: -1 },
          ],
        },
      },
      {
        title: 'The outside knows no clock',
        text: `Inside the computer everything changes at the tick of one clock. You press a switch whenever you like, maybe at the very moment in
          which a flip-flop looks at the wire. It could then stay undecided for a while, and one part of the chip would see the old level and
          another part the new one.

          So every input goes through two flip-flops in a row. The first may hesitate, the second gets a clean level a cycle later.`,
        task: {
          text: 'Find the two flip-flops of bank A in the circuit.',
          done: { when: 'circuit', path: 'u18/bank_a/inputs' },
          help: [
            { do: 'views', views: ['lessons', 'explorer'] },
            { do: 'circuit', path: 'u18/bank_a/inputs', inside: true },
          ],
        },
      },
      {
        title: 'Pulses without a program',
        text: `A lamp that is on for a third of the time looks a third as bright, if it blinks fast enough. A program could switch it on and off,
          but then it would have little time for anything else.

          A counter of U17 does it alone. It counts from its period down and begins again. Its pin OUT is {+} while more than **compare** is
          left, and {-} for the rest. The sample PULSE only changes compare now and then.`,
        task: {
          text: 'End LIGHTS with any key, start PULSE and look at counter 0.',
          done: { when: 'program', name: 'PULSE' },
          help: [
            { do: 'views', views: ['lessons', 'pins'] },
            { do: 'keys', text: ' ' },
            { do: 'type', text: '\\SAMPLES\\PULSE' },
            { do: 'await', program: 'PULSE' },
          ],
        },
      },
      {
        title: 'How wide is the pulse?',
        text: `A counter has the period 90 and compare 60. It counts 90, 89, 88 and so on down to 1, one step in each cycle, and then begins at 90
          again.`,
        widget: {
          kind: 'quiz',
          question: 'For how much of the time is its pin on {+}?',
          answers: [
            { text: 'A third', right: true, why: 'From 90 down to 61 more than 60 is left. That is 30 steps of 90.' },
            { text: 'Two thirds', why: 'For 60 steps of 90 the count is 60 or less, and the pin is on {-} then.' },
            { text: 'Half', why: 'That would need compare 45.' },
          ],
        },
        actions: [
          {
            label: 'Tidy up',
            run: [
              { do: 'keys', text: ' ' },
              { do: 'pin', pin: B0, level: null },
            ],
          },
        ],
        task: { text: 'Answer the question.', done: { when: 'solved' } },
      },
    ],
  },
];
