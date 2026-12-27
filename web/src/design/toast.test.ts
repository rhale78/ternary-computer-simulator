import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { toast, useToasts } from './Toast';

const shown = (): string[] => useToasts.getState().items.map((item) => item.text);

describe('messages', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    useToasts.setState({ items: [] });
  });

  it('leave by themselves, later when there is something to press', () => {
    toast('Saved');
    toast({ text: 'Deleted', action: { label: 'Undo', run: () => undefined } });
    vi.advanceTimersByTime(6000);
    expect(shown()).toEqual(['Deleted']);
    vi.advanceTimersByTime(6000);
    expect(shown()).toEqual([]);
  });

  it('stay when they are asked to, until the next one of their kind', () => {
    toast({ text: 'At one', keep: 'moment', action: { label: 'Back', run: () => undefined } });
    vi.advanceTimersByTime(3_600_000);
    expect(shown()).toEqual(['At one']);
    toast('Something else');
    toast({ text: 'At two', keep: 'moment', action: { label: 'Back', run: () => undefined } });
    expect(shown()).toEqual(['Something else', 'At two']);
  });

  it('that stay are not pushed out by others', () => {
    toast({ text: 'At one', keep: 'moment' });
    ['a', 'b', 'c', 'd', 'e'].forEach((text) => toast(text));
    expect(shown()).toEqual(['At one', 'c', 'd', 'e']);
  });
});
