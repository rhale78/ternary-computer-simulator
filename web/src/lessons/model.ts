import type { ViewId } from '../app/navigation';
import type { EngineMode, Features, StepUnit, Trit } from '../net/protocol';

/** Something a lesson can do for the learner. */
export type Action =
  /** Types a line at the TernDOS prompt, Enter included. */
  | { do: 'type'; text: string }
  /** Waits until this program has started, but not forever. */
  | { do: 'await'; program: string }
  /** Presses keys for the program that is running, whichever it is. */
  | { do: 'keys'; text: string }
  /** Ctrl+C: ends the program that is running, and does nothing at the prompt. */
  | { do: 'break' }
  /**
   * Lets the program run on, and stops it in front of the first instruction of this kind in one of its functions when the condition holds.
   * It is a breakpoint, and it is gone again afterwards. The memory view then goes to the variable `show`.
   */
  | { do: 'stopAt'; program: string; function: string; instruction: string; condition: string; show: string }
  /** Moves a switch outside the header J10; pins 0 to 17 are A0 to B8. Null takes the wire off. */
  | { do: 'pin'; pin: number; level: Trit | null }
  /**
   * `simple`: where the part is when the processor is built with the simple adder.
   * `deeper`: a part inside `path` that only the board with every gate has.
   */
  | { do: 'circuit'; path: string; simple?: string; deeper?: string; inside?: boolean }
  | { do: 'views'; views: ViewId[] }
  | { do: 'clock'; hz: number }
  | { do: 'features'; change: Partial<Features> }
  | { do: 'engine'; mode: EngineMode }
  | { do: 'run' }
  | { do: 'pause' }
  | { do: 'step'; unit: StepUnit }
  /** Puts TernDOS aside and loads a program of os/bare or of content/programs. Null brings TernDOS back. */
  | { do: 'bare'; sample: string | null };

/** How a lesson notices that a task is done. */
export type Check =
  | { when: 'screen'; shows: string }
  | { when: 'circuit'; path: string; simple?: string; deeper?: string; inside?: boolean }
  | { when: 'clock'; atMost: number }
  | { when: 'paused' }
  | { when: 'stepped'; count: 'cycles' | 'instructions'; times: number }
  | { when: 'feature'; name: keyof Features; is: boolean }
  | { when: 'program'; name: string }
  | { when: 'view'; view: ViewId }
  /** This program has the machine to itself, and has come to its end. Null: TernDOS is back. */
  | { when: 'bare'; sample: string | null; ended?: boolean }
  /** The switch at this pin stands on this level. */
  | { when: 'pin'; pin: number; outside: Trit }
  /** The small machine in this step has been brought to its goal. */
  | { when: 'solved' };

export type Widget =
  | { kind: 'weights'; trits: number; goal?: number }
  | { kind: 'gates'; names: string[] }
  | { kind: 'adder'; trits: number; goal?: [number, number] }
  /** Two threads that the learner lets go on one instruction at a time, until this has come about. */
  | { kind: 'threads'; program: 'counter' | 'mutex' | 'two'; goal: 'lost' | 'correct' | 'stuck' }
  | { kind: 'quiz'; question: string; answers: { text: string; right?: boolean; why: string }[] };

export interface Step {
  title: string;
  /** Paragraphs with the small markup of markup.ts. */
  text: string;
  widget?: Widget;
  /** Prepares the machine when the learner asks for it. */
  actions?: { label: string; run: Action[] }[];
  task?: { text: string; done: Check; help?: Action[] };
}

export interface Lesson {
  id: string;
  track: string;
  title: string;
  minutes: number;
  summary: string;
  steps: Step[];
}

export interface Track {
  id: string;
  title: string;
  summary: string;
}
