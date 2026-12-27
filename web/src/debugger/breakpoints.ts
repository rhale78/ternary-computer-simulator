import { toast } from '../design';
import { api, ApiError } from '../net/api';
import type { Breakpoint } from '../net/protocol';
import { useMachine } from '../net/stores';

const blank: Breakpoint = { id: 0, enabled: true, kind: 'code', address: 0, length: 1, condition: '', file: null, line: null, hits: 0, error: null };

let queue: Promise<void> = Promise.resolve();

/**
 * The server owns the list; it answers with ids and with what is wrong with a condition. The list is always sent as a whole, so
 * each change waits for the answer to the one before. Otherwise the second of two quick clicks would undo the first.
 */
function edit(change: (items: Breakpoint[]) => Breakpoint[]): Promise<void> {
  queue = queue.then(async () => {
    try {
      useMachine.setState({ breakpoints: await api.put<Breakpoint[]>('/breakpoints', change(useMachine.getState().breakpoints)) });
    } catch (error) {
      toast({ text: error instanceof ApiError ? error.message : 'The breakpoint could not be set.', level: 'error' });
    }
  });
  return queue;
}

export const addBreakpoint = (item: Partial<Breakpoint>): Promise<void> => edit((items) => [...items, { ...blank, ...item }]);

export const changeBreakpoint = (id: number, change: Partial<Breakpoint>): Promise<void> => edit((items) => items.map((item) => (item.id === id ? { ...item, ...change } : item)));

export const removeBreakpoint = (id: number): Promise<void> => edit((items) => items.filter((item) => item.id !== id));

export function toggleCodeBreakpoint(address: number, file: string | null = null, line: number | null = null): Promise<void> {
  return edit((items) => {
    const others = items.filter((item) => item.kind !== 'code' || item.address !== address);
    return others.length < items.length ? others : [...items, { ...blank, address, file, line }];
  });
}
