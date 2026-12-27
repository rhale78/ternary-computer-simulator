import { useNavigation } from '../app/navigation';
import { pause, run, step } from '../app/commands';
import { leaveBare, loadBare, loadSample, reasonOf } from '../debugger/bare/bare';
import { addBreakpoint, removeBreakpoint } from '../debugger/breakpoints';
import { disassemble, findPlace } from '../debugger/programs';
import { toast } from '../design/Toast';
import { api } from '../net/api';
import { connection } from '../net/client';
import type { ImageDto } from '../net/protocol';
import { useMachine } from '../net/stores';
import { moved } from '../pins/model';
import { latestPicture } from '../screen/feed';
import { placeOf } from './checks';
import { PROGRAMS } from './content/programs';
import type { Action } from './model';
import { atPrompt, inPager } from './prompt';

const NOMINAL_HZ = 5_000_000;
/** Below this the prompt would need minutes to read a line. */
const LIVELY_HZ = 500_000;
const PATIENCE = 6000;
/** A command that still runs gets this long to come back to the prompt. */
const PROMPT_PATIENCE = 3000;

const sleep = (milliseconds: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, milliseconds));

/** The name of a program without folder and ending: C:\SAMPLES\LOCKS.EXE is LOCKS. */
export const programName = (path: string): string => (path.split(/[\\/]/).pop() ?? path).replace(/\.\w+$/, '').toUpperCase();

function started(program: string): Promise<void> {
  return new Promise((resolve) => {
    const finish = (): void => {
      clearTimeout(timer);
      stop();
      resolve();
    };
    const stop = connection.onEvent((event) => {
      if (event.t === 'program' && event.kind !== 'ended' && programName(event.program.name) === program.toUpperCase()) {
        finish();
      }
    });
    const timer = setTimeout(finish, PATIENCE);
  });
}

/** Somebody who types needs a machine that is awake. */
function wake(): void {
  const status = useMachine.getState().status;
  if (status && !status.running) {
    run();
  }
  if (status && status.clockHz > 0 && status.clockHz < LIVELY_HZ) {
    connection.send({ t: 'clock', hz: NOMINAL_HZ });
  }
}

const CTRL_C = { code: 67, char: 99, shift: false, ctrl: true, alt: false };

function pressCtrlC(): void {
  connection.send({ t: 'key', down: true, ...CTRL_C });
  connection.send({ t: 'key', down: false, ...CTRL_C });
}

/** Address of the first instruction of this kind in a function of a program that runs. The server needs a moment to read its symbols. */
async function find(program: string, name: string, instruction: string): Promise<{ address: number; image: ImageDto } | null> {
  for (let tries = 0; tries < 20; tries++) {
    const images = await api.get<ImageDto[]>('/images');
    const image = images.find((candidate) => candidate.pid !== null && programName(candidate.name) === program);
    const start = image?.functions.find((candidate) => candidate.name === name)?.address;
    if (image && start !== undefined) {
      const line = (await disassemble(start, 30)).find((candidate) => candidate.text.split(/\s/)[0] === instruction);
      return line ? { address: line.address, image } : null;
    }
    await sleep(100);
  }
  return null;
}

async function stopAt({ program, function: name, instruction, condition, show }: Extract<Action, { do: 'stopAt' }>): Promise<void> {
  const place = await find(program, name, instruction);
  if (place === null) {
    toast(`${program} is not running any more. Try again.`);
    return;
  }
  const { address, image } = place;
  await addBreakpoint({ address, condition });
  for (let waited = 0; waited < PATIENCE && useMachine.getState().status?.running; waited += 100) {
    await sleep(100);
  }
  const point = useMachine.getState().breakpoints.find((item) => item.address === address && item.condition === condition);
  if (point) {
    await removeBreakpoint(point.id);
  }
  const shown = await findPlace(show, () => null, image);
  if (shown !== null) {
    useNavigation.getState().select({ kind: 'address', address: shown });
  }
}

/** Typing into a program that happens to be open would only do harm. Only a text shown page by page is closed. */
async function promptIsThere(): Promise<boolean> {
  if (inPager(latestPicture())) {
    pressCtrlC();
  }
  for (let waited = 0; waited < PROMPT_PATIENCE; waited += 100) {
    if (atPrompt(latestPicture())) {
      return true;
    }
    await sleep(100);
  }
  toast('Another program is using the screen. Leave it first, with Alt+X in the editor or Ctrl+C elsewhere, then try again.');
  return false;
}

/** A program of its own comes with the lesson, all others from os/bare. */
async function loadProgram(name: string): Promise<void> {
  const own = PROGRAMS[name];
  if (!own) {
    await loadSample(name);
    return;
  }
  try {
    if (!(await loadBare({ name, ...own })).success) {
      toast({ level: 'error', text: `The program ${name} could not be loaded.` });
    }
  } catch (error) {
    toast({ level: 'error', text: `The program ${name} could not be loaded. ${reasonOf(error)}` });
  }
}

/** Does some things for the learner, one after the other. */
export async function perform(actions: readonly Action[]): Promise<void> {
  const navigation = useNavigation.getState();
  for (let i = 0; i < actions.length; i++) {
    const action = actions[i];
    switch (action.do) {
      case 'type': {
        wake();
        if (!(await promptIsThere())) {
          return;
        }
        const next = actions[i + 1];
        const ready = next?.do === 'await' ? started(next.program) : null;
        connection.send({ t: 'text', text: `${action.text}\r` });
        await ready;
        break;
      }
      case 'await':
        break;
      case 'keys':
        connection.send({ t: 'text', text: action.text });
        // Time for the program to end, and for the prompt to come back.
        await sleep(600);
        break;
      case 'break':
        wake();
        pressCtrlC();
        await sleep(400);
        break;
      case 'stopAt':
        await stopAt(action);
        break;
      case 'pin':
        connection.send({ t: 'pins', levels: moved(useMachine.getState().devices?.pins.outside, action.pin, action.level) });
        break;
      case 'circuit':
        navigation.showCircuit((!useMachine.getState().status?.features.fastAdder && action.simple) || placeOf(action), action.inside);
        break;
      case 'views':
        navigation.setPanes(action.views);
        break;
      case 'clock':
        connection.send({ t: 'clock', hz: action.hz });
        break;
      case 'features': {
        const features = useMachine.getState().status?.features;
        if (features) {
          connection.send({ t: 'features', features: { ...features, ...action.change } });
        }
        break;
      }
      case 'engine':
        connection.send({ t: 'engine', mode: action.mode });
        break;
      case 'run':
        run();
        break;
      case 'pause':
        pause();
        // A step sent in the same moment would find the machine still running.
        await sleep(150);
        break;
      case 'step':
        step(action.unit);
        await sleep(120);
        break;
      case 'bare':
        await (action.sample === null ? leaveBare() : loadProgram(action.sample));
        break;
    }
  }
}
