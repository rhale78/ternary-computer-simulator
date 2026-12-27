import { describe, expect, it } from 'vitest';
import { describeEnd, describeGateway, describeLimits, describeTarget, readPorts, signOf, type GatewayStatus, type LogEntry } from './gateway';

const status = (change: Partial<GatewayStatus>): GatewayStatus => ({
  on: false,
  anyPublic: false,
  entries: [],
  works: false,
  locked: false,
  connections: 0,
  flows: 0,
  limits: { connections: 32, flows: 32, newPerSecond: 8, newBurst: 16, pingsPerSecond: 10, bytesPerSecond: 524288, silenceSeconds: 300 },
  ...change,
});

const entry = (change: Partial<LogEntry>): LogEntry => ({
  id: 1,
  at: '2026-12-25T12:00:00Z',
  station: 1,
  protocol: 'tcp',
  name: null,
  address: '93.184.216.34',
  port: 80,
  allowed: true,
  reason: null,
  sent: 0,
  received: 0,
  times: 1,
  open: false,
  ...change,
});

describe('ports as the user writes them', () => {
  it('takes numbers with commas or blanks between them', () => {
    expect(readPorts('80')).toEqual([80]);
    expect(readPorts(' 80, 443 8080,')).toEqual([80, 443, 8080]);
    expect(readPorts('1;65535')).toEqual([1, 65535]);
  });

  it('refuses everything else instead of guessing', () => {
    for (const text of ['', ' ', ',', '0', '65536', '-1', '80-90', 'http', '8e1', '0x50', '80.5', '80, x', '123456789012345678901']) {
      expect(readPorts(text), text).toBeNull();
    }
  });
});

describe('the gateway in words', () => {
  it('says what programs can reach', () => {
    expect(describeGateway(status({}))).toBe('Off. Programs in the machine cannot reach the internet or your home network.');
    expect(describeGateway(status({ on: true, works: true }))).toBe('On, but nothing is in the list yet, so nothing can be reached.');
    const listed = status({ on: true, works: true, entries: [{ host: 'example.org', ports: [80] }] });
    expect(describeGateway(listed)).toBe('On. Programs in the machine can reach the 1 entry of the list.');
    expect(describeGateway({ ...listed, entries: [...listed.entries, { host: '192.168.1.9', ports: null }], connections: 2 })).toBe(
      'On. Programs in the machine can reach the 2 entries of the list. 2 connections are open.',
    );
    expect(describeGateway({ ...listed, anyPublic: true, connections: 1 })).toBe('On. Programs in the machine can reach every public address on the internet. 1 connection is open.');
  });

  it('says that it is locked, and what that does not stop', () => {
    const text = describeGateway(status({ locked: true, entries: [{ host: 'example.org', ports: null }] }));
    expect(text).toContain('Locked off');
    expect(text).toContain('-NoInternet');
    expect(text).toContain('Machines that are joined with NET or LINK');
    expect(signOf(status({ locked: true }))).toBeNull();
  });

  it('says when another gateway counts', () => {
    expect(describeGateway(status({ on: true, works: false }))).toBe(
      'On, but without effect: this computer is plugged into the switch of another TernarySim, and the gateway there counts.',
    );
  });

  it('has a sign for the page exactly while it is on', () => {
    expect(signOf(null)).toBeNull();
    expect(signOf(status({ anyPublic: true, entries: [{ host: 'example.org', ports: null }] }))).toBeNull();
    expect(signOf(status({ on: true, works: true }))).toBe('Internet on');
    expect(signOf(status({ on: true, works: true, anyPublic: true }))).toBe('Internet on: any address');
    expect(signOf(status({ on: true, works: false }))).toBe('Internet on at the switch only');
  });

  it('shows the limits of the server, not a copy of them', () => {
    const text = describeLimits(status({}).limits);
    expect(text).toBe(
      'All programs together: 32 connections and 32 pairs of UDP ports at a time, 8 new ones a second (16 at once after a pause), 10 pings a second, 512 KB a second in each direction. A connection ends after 5 minutes of silence.',
    );
    expect(describeLimits({ ...status({}).limits, connections: 7 })).toContain('7 connections');
  });
});

describe('a line of the log', () => {
  it('names the target as far as it is known', () => {
    expect(describeTarget(entry({}))).toBe('93.184.216.34, port 80');
    expect(describeTarget(entry({ name: 'example.org' }))).toBe('example.org (93.184.216.34), port 80');
    expect(describeTarget(entry({ protocol: 'dns', name: 'example.org', address: null, port: 0 }))).toBe('example.org');
    expect(describeTarget(entry({ protocol: 'dns', address: null, port: 0 }))).toBe('no usable name');
    expect(describeTarget(entry({ protocol: 'ping', port: 0 }))).toBe('93.184.216.34');
  });

  it('says how it went', () => {
    expect(describeEnd(entry({ open: true }))).toBe('open');
    expect(describeEnd(entry({}))).toBe('allowed');
    expect(describeEnd(entry({ reason: 'Nobody answered.' }))).toBe('allowed. Nobody answered.');
    expect(describeEnd(entry({ allowed: false, reason: 'The address is not in the list.' }))).toBe('refused. The address is not in the list.');
    expect(describeEnd(entry({ allowed: false, reason: 'The gateway is off.', times: 1200 }))).toBe('refused 1,200 times. The gateway is off.');
    expect(describeEnd(entry({ protocol: 'ping', times: 4 }))).toBe('allowed 4 times');
  });
});
