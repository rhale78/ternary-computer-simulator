import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MachineConnection } from './client';

class FakeSocket {
  static readonly OPEN = 1;
  static last: FakeSocket;
  readyState = 1;
  sent: { t: string }[] = [];
  onopen: () => void = () => undefined;
  onmessage: (message: { data: string }) => void = () => undefined;
  constructor() {
    FakeSocket.last = this;
  }
  send(text: string): void {
    this.sent.push(JSON.parse(text) as { t: string });
  }
}

const hello = (viewer: boolean): { data: string } => ({ data: JSON.stringify({ t: 'hello', version: 1, designHash: '', share: '', build: '', viewer }) });

describe('a browser on another computer', () => {
  beforeEach(() => {
    vi.stubGlobal('WebSocket', FakeSocket);
    vi.stubGlobal('location', { protocol: 'http:', host: '192.168.1.20:5117' });
  });
  afterEach(() => vi.unstubAllGlobals());

  it('asks for pictures but sends no orders', () => {
    const connection = new MachineConnection();
    connection.connect();
    FakeSocket.last.onopen();
    FakeSocket.last.onmessage(hello(true));
    FakeSocket.last.sent = [];
    connection.send({ t: 'pause' });
    connection.send({ t: 'text', text: 'DEL *.*' });
    connection.send({ t: 'watch', items: [] });
    expect(FakeSocket.last.sent.map(({ t }) => t)).toEqual(['watch']);
  });

  it('gives orders on the computer itself', () => {
    const connection = new MachineConnection();
    connection.connect();
    FakeSocket.last.onmessage(hello(false));
    connection.send({ t: 'pause' });
    expect(FakeSocket.last.sent.map(({ t }) => t)).toEqual(['pause']);
  });
});
