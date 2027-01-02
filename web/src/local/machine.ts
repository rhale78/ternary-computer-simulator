import { answer, type Machine } from './answers';
import { useArrival, useDriveState } from './arrival';
import { asides, browserKeep } from './keep';
import type { FromWorker, ToWorker } from './talk';

type Waiting = { resolve: (value: never) => void; reject: (error: Error) => void };

/** The worker with the machine in it, and what the page still waits for. There is one for the whole page. */
class PageMachine implements Machine {
  private worker: Worker | null = null;
  private readonly waiting = new Map<number, Waiting>();
  private next = 1;
  private broken: Error | null = null;
  private opened = false;
  onOpen = (): void => undefined;
  onData = (_data: string | ArrayBuffer): void => undefined;

  start(): void {
    if (this.worker) {
      return;
    }
    // The name tells the worker where the page is: its own address may lie in a folder below.
    this.worker = new Worker(new URL('./worker.ts', import.meta.url), { type: 'module', name: new URL('.', document.baseURI).href });
    this.worker.onmessage = (event: MessageEvent<FromWorker>) => this.hear(event.data);
    this.worker.onerror = (event) => {
      // Once it runs, a single fault does not end it.
      if (!this.opened) {
        this.fail(event.message || 'The machine could not be loaded.');
      }
    };
    // The last moment to save before a tab is closed. Later the browser may give no time.
    const save = (): void => this.post({ t: 'save' });
    window.addEventListener('pagehide', save);
    document.addEventListener('visibilitychange', save);
  }

  send(json: string): void {
    this.post({ t: 'message', json });
  }

  ask(method: string, address: string, body: string): Promise<{ status: number; body: unknown }> {
    return this.wait((id) => ({ t: 'ask', id, method, address, body }));
  }

  download(path: string, form: string): Promise<{ trits: boolean; bytes: ArrayBuffer }> {
    return this.bytes((id) => ({ t: 'download', id, path, form }), 'The file could not be read.');
  }

  async takeMoment(): Promise<Uint8Array> {
    return new Uint8Array((await this.bytes((id) => ({ t: 'takeMoment', id }), 'The moment could not be saved.')).bytes);
  }

  async loadMoment(moment: Uint8Array, run: boolean): Promise<void> {
    await this.bytes((id) => ({ t: 'loadMoment', id, moment, run }), 'The moment could not be loaded.');
  }

  /** Bytes, or the reason why there are none. */
  private async bytes(message: (id: number) => ToWorker, otherwise: string): Promise<{ trits: boolean; bytes: ArrayBuffer }> {
    const given = await this.wait<{ trits: boolean; bytes?: ArrayBuffer; body?: { error?: string } }>(message);
    if (!given.bytes) {
      throw new Error(given.body?.error ?? otherwise);
    }
    return { trits: given.trits, bytes: given.bytes };
  }

  /** The machine does not come. Whoever waits for it hears that, now and later. */
  private fail(text: string): void {
    this.broken = new Error(text);
    useArrival.setState({ text, done: 0, failed: true }, true);
    this.waiting.forEach(({ reject }) => reject(this.broken!));
    this.waiting.clear();
  }

  private wait<T>(message: (id: number) => ToWorker): Promise<T> {
    if (this.broken) {
      return Promise.reject(this.broken);
    }
    this.start();
    const id = this.next++;
    return new Promise<T>((resolve, reject) => {
      this.waiting.set(id, { resolve, reject });
      this.post(message(id));
    });
  }

  private post(message: ToWorker): void {
    this.worker?.postMessage(message);
  }

  private hear(message: FromWorker): void {
    switch (message.t) {
      case 'progress':
        useArrival.setState({ text: message.text, done: message.done, failed: false }, true);
        break;
      case 'failed':
        this.fail(message.text);
        break;
      case 'unsaved':
        useDriveState.setState({ unsaved: message.text });
        break;
      case 'open':
        this.opened = true;
        useArrival.setState(null, true);
        asides().then((all) => useDriveState.setState({ asides: all.length }), () => undefined);
        this.onOpen();
        break;
      case 'event':
        this.onData(message.json);
        break;
      case 'frame':
        this.onData(message.bytes);
        break;
      case 'answer':
      case 'file': {
        const { resolve } = this.waiting.get(message.id) ?? {};
        this.waiting.delete(message.id);
        resolve?.(message as never);
        break;
      }
    }
  }
}

const machine = new PageMachine();

/** A WebSocket as far as net/client.ts needs one. */
export function openMachine(): WebSocket {
  const socket = {
    readyState: WebSocket.CONNECTING as number,
    binaryType: 'arraybuffer',
    onopen: null as (() => void) | null,
    onmessage: null as ((event: { data: string | ArrayBuffer }) => void) | null,
    onclose: null,
    send: (json: string) => machine.send(json),
    close: () => undefined,
  };
  machine.onOpen = () => {
    socket.readyState = WebSocket.OPEN;
    socket.onopen?.();
  };
  machine.onData = (data) => socket.onmessage?.({ data });
  machine.start();
  return socket as unknown as WebSocket;
}

export const askMachine = (url: string, init?: RequestInit): Promise<Response> => answer(url, init, machine, browserKeep);
