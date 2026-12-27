import { toast } from '../design/Toast';
import { connection } from '../net/client';
import type { StepUnit } from '../net/protocol';
import { useMachine } from '../net/stores';

export const STEP_UNITS: { unit: StepUnit; label: string; help: string }[] = [
  { unit: 'phase', label: 'Quarter of a clock cycle', help: 'The clock itself steps -, 0, +, 0. Needs circuits on show.' },
  { unit: 'cycle', label: 'Clock cycle', help: 'Everything between two moments when registers change' },
  { unit: 'instruction', label: 'Instruction', help: 'One line of assembly' },
  { unit: 'line', label: 'Line of C', help: 'Until another source line begins' },
  { unit: 'into', label: 'Line of C, into functions', help: 'The same, but stops at the first line of a function it calls' },
  { unit: 'over', label: 'Over a call', help: 'One instruction, but called functions run to their end' },
  { unit: 'out', label: 'Out of this function', help: 'Until it returns to its caller' },
];

export const run = (): void => connection.send({ t: 'run' });
export const pause = (): void => connection.send({ t: 'pause' });
export const runOrPause = (): void => (useMachine.getState().status?.running ? pause() : run());
export const step = (unit: StepUnit): void => connection.send({ t: 'step', unit });

/** Going back needs a recording, so the first request starts one instead of failing silently. */
export function stepBack(): void {
  if (useMachine.getState().status?.recording) {
    step('back');
  } else {
    connection.send({ t: 'record', on: true });
    toast('Recording starts now. From here on you can step back.');
  }
}
