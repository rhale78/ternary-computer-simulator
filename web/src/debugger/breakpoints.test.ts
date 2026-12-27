import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import type { Breakpoint } from '../net/protocol';

const server = vi.hoisted(() => ({ list: [] as unknown[], next: 1 }));
vi.mock('../net/api', () => ({
  ApiError: class extends Error {},
  api: {
    put: async (_path: string, items: Breakpoint[]) => {
      await new Promise((done) => setTimeout(done, 5));
      server.list = items.map((item) => (item.id === 0 ? { ...item, id: server.next++ } : item));
      return server.list;
    },
  },
}));
vi.mock('../design', () => ({ toast: () => undefined }));

import { useMachine } from '../net/stores';
import { changeBreakpoint, toggleCodeBreakpoint } from './breakpoints';

const addresses = (): number[] => useMachine.getState().breakpoints.map((item) => item.address);

beforeEach(() => {
  server.list = [];
  useMachine.setState({ breakpoints: [] });
});
afterEach(() => useMachine.setState({ breakpoints: [] }));

it('keeps both breakpoints when two are set in quick succession', async () => {
  await Promise.all([toggleCodeBreakpoint(10), toggleCodeBreakpoint(20)]);
  expect(addresses()).toEqual([10, 20]);
});

it('takes a breakpoint away again when the same line is clicked twice quickly', async () => {
  await Promise.all([toggleCodeBreakpoint(10), toggleCodeBreakpoint(10)]);
  expect(addresses()).toEqual([]);
});

it('changes one breakpoint and leaves the others', async () => {
  await toggleCodeBreakpoint(10);
  await toggleCodeBreakpoint(20);
  const [first] = useMachine.getState().breakpoints;
  await Promise.all([changeBreakpoint(first.id, { condition: 'A > 1' }), toggleCodeBreakpoint(30)]);
  expect(useMachine.getState().breakpoints.map((item) => [item.address, item.condition])).toEqual([[10, 'A > 1'], [20, ''], [30, '']]);
});
