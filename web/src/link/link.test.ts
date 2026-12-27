import { describe, expect, it } from 'vitest';
import { countText, describeLink, type LinkStatus } from './link';

const status = (change: Partial<LinkStatus>): LinkStatus => ({
  kind: 'none',
  port: null,
  state: 'none',
  partner: null,
  ownPort: 5117,
  sent: 0,
  received: 0,
  errors: 0,
  note: null,
  ...change,
});

describe('the serial cable in words', () => {
  it('says what is plugged in', () => {
    expect(describeLink(status({}))).toBe('Nothing is plugged in.');
    expect(describeLink(status({ kind: 'loopback', state: 'loopback' }))).toBe('What this computer sends comes back to it.');
    expect(describeLink(status({ kind: 'cable', port: 5118, state: 'connected', partner: 5118 }))).toBe('Connected to port 5118.');
  });

  it('names the other computer when the cable was plugged in over there', () => {
    expect(describeLink(status({ state: 'connected', partner: 5118 }))).toBe('Connected to port 5118, which plugged the cable in.');
  });

  it('gives the reason while there is no connection', () => {
    expect(describeLink(status({ kind: 'cable', port: 5118, state: 'connecting' }))).toBe('Calling port 5118.');
    expect(describeLink(status({ kind: 'cable', port: 5118, state: 'connecting', note: 'Nothing answers at port 5118 yet.' }))).toBe(
      'Nothing answers at port 5118 yet. It is called again every few seconds.',
    );
    expect(describeLink(status({ note: 'The cable was pulled out at port 5118.' }))).toBe('Nothing is plugged in. The cable was pulled out at port 5118.');
  });

  it('counts the characters each way, and errors only when there are some', () => {
    expect(countText(status({}))).toBe('0 characters sent, 0 received');
    expect(countText(status({ sent: 1, received: 12345 }))).toBe('1 character sent, 12,345 received');
    expect(countText(status({ sent: 2, received: 3, errors: 1 }))).toBe('2 characters sent, 3 received, 1 lost or damaged');
  });
});
