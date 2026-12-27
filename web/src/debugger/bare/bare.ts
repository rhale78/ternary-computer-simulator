import { create } from 'zustand';
import { useNavigation } from '../../app/navigation';
import { toast } from '../../design/Toast';
import { api, ApiError } from '../../net/api';
import { connection } from '../../net/client';
import type { BareRequest, BareResult, BareSample } from '../../net/protocol';
import { EMPTY, type Draft } from './model';

/** The dialog keeps what was written in it as long as the page is open. */
export const useBare = create<{ open: boolean; draft: Draft; last: BareRequest | null }>(() => ({ open: false, draft: EMPTY, last: null }));

export const openBare = (): void => useBare.setState({ open: true });
export const closeBare = (): void => useBare.setState({ open: false });

export const reasonOf = (error: unknown): string => (error instanceof ApiError ? error.message : 'The simulator does not answer.');

export async function loadBare(request: BareRequest): Promise<BareResult> {
  const result = await api.post<BareResult>('/bare', request);
  if (result.success) {
    useBare.setState({ last: request });
    useNavigation.setState({ codeAddress: null });
    useNavigation.getState().show('code');
  }
  return result;
}

/** For the lessons: one of the programs in os/bare. */
export async function loadSample(name: string): Promise<void> {
  try {
    const sample = (await api.get<BareSample[]>('/bare/samples')).find((item) => item.name === name);
    if (!sample || !(await loadBare({ name, text: sample.text })).success) {
      toast({ level: 'error', text: `The program ${name} could not be loaded.` });
    }
  } catch (error) {
    toast({ level: 'error', text: `The program ${name} could not be loaded. ${reasonOf(error)}` });
  }
}

/** A file is read again, because it may have been changed meanwhile. */
export async function loadAgain(): Promise<void> {
  const { last } = useBare.getState();
  if (!last) {
    // Another window has loaded it. The machine still knows the program.
    connection.send({ t: 'reset' });
    return;
  }
  try {
    const result = await loadBare(last);
    if (!result.success) {
      const first = result.diagnostics.find((message) => message.isError);
      toast({ level: 'error', text: `The program was not loaded again. ${first ? `${first.line > 0 ? `Line ${first.line}: ` : ''}${first.message}` : ''}` });
    }
  } catch (error) {
    toast({ level: 'error', text: `The program was not loaded again. ${reasonOf(error)}` });
  }
}

export async function leaveBare(): Promise<void> {
  try {
    await api.post<void>('/bare/leave');
  } catch (error) {
    toast({ level: 'error', text: `The way back to TernDOS did not work. ${reasonOf(error)}` });
  }
}
