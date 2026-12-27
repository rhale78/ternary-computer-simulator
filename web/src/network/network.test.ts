import { describe, expect, it } from 'vitest';
import { describeFrames, describeNetwork, type NetworkStatus } from './network';

const status = (change: Partial<NetworkStatus>): NetworkStatus => ({
  kind: 'none',
  port: null,
  state: 'none',
  station: 0,
  ownPort: 5117,
  others: [],
  sent: 0,
  received: 0,
  errors: 0,
  note: null,
  ...change,
});

describe('the network in words', () => {
  it('tells the switch who is there, and what the others need', () => {
    const own = status({ kind: 'switch', state: 'switch', station: 1 });
    expect(describeNetwork(own)).toBe('This is the switch, and station 1. Nobody has plugged in yet: choose the plug on the others, with port 5117.');
    expect(describeNetwork({ ...own, others: [{ station: 2, port: 5118 }, { station: 4, port: 5120 }] })).toBe(
      'This is the switch, and station 1. Plugged in: station 2 (port 5118), station 4 (port 5120).',
    );
  });

  it('tells the others their station, or why there is none', () => {
    const own = status({ kind: 'plug', port: 5117, ownPort: 5118 });
    expect(describeNetwork(status({}))).toBe('Nothing is plugged in.');
    expect(describeNetwork(status({ station: 1 }))).toBe(
      'Nothing is plugged in. Because the internet gateway is on, this computer is station 1 of a network of its own.',
    );
    expect(describeNetwork({ ...own, state: 'connected', station: 3 })).toBe('Connected to the switch at port 5117. This is station 3.');
    expect(describeNetwork({ ...own, state: 'connecting' })).toBe('Calling port 5117.');
    expect(describeNetwork({ ...own, state: 'connecting', note: 'Nothing answers at port 5117 yet.' })).toBe(
      'Nothing answers at port 5117 yet. It is called again every few seconds.',
    );
  });

  it('counts the frames each way, and lost ones only when there are some', () => {
    expect(describeFrames(status({ sent: 1, received: 12345 }))).toBe('1 frame sent, 12,345 received');
    expect(describeFrames(status({ sent: 2, received: 3, errors: 1 }))).toBe('2 frames sent, 3 received, 1 lost');
  });
});
