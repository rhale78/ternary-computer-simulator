import { decodeFrame, type Block } from './frames';
import {
  BLOCK_ACTIVITY,
  BLOCK_FETS,
  BLOCK_MEMORY,
  BLOCK_NETS,
  type BlockName,
  type ClientMessage,
  type ServerEvent,
  type WatchItem,
} from './protocol';

type BlockListener = (block: Block, cycle: number) => void;
type EventListener = (event: ServerEvent) => void;
type StateListener = (connected: boolean) => void;
type Stop = () => void;

interface Watch {
  item: WatchItem;
  listeners: Set<BlockListener>;
  last: { block: Block; cycle: number } | null;
}

interface MemoryWatch {
  id: number;
  address: number;
  count: number;
  listener: BlockListener;
}

/** What a browser on another computer may send. The server ignores everything else it says, see docs/spec/06-web.md. */
const LOOKS: ReadonlySet<ClientMessage['t']> = new Set<ClientMessage['t']>(['subscribe', 'watch', 'memory']);

const toServer = (): WebSocket => new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`);

/**
 * The single connection to the machine. Views ask for what they need while they are visible and call the returned
 * function when they are done; the requests of all views are combined and sent once per tick.
 */
export class MachineConnection {
  private socket: WebSocket | null = null;
  private open: () => WebSocket = toServer;
  private retry = 250;
  private nextId = 1;
  private flushing = false;
  private viewer = false;
  private readonly wants = new Map<symbol, { blocks: BlockName[]; fps: number }>();
  private readonly watches = new Map<string, Watch>();
  private readonly watchById = new Map<number, Watch>();
  private readonly memory = new Map<number, MemoryWatch>();
  private readonly blockListeners = new Map<number, Set<BlockListener>>();
  private readonly eventListeners = new Set<EventListener>();
  private readonly stateListeners = new Set<StateListener>();

  /** @param open Something else than the server to talk to, which behaves like a socket. */
  connect(open?: () => WebSocket): void {
    this.open = open ?? this.open;
    if (this.socket) {
      return;
    }
    const socket = this.open();
    socket.binaryType = 'arraybuffer';
    this.socket = socket;
    socket.onopen = () => {
      this.retry = 250;
      this.stateListeners.forEach((listener) => listener(true));
      this.flush();
    };
    socket.onmessage = (message: MessageEvent<string | ArrayBuffer>) => {
      if (typeof message.data === 'string') {
        const event = JSON.parse(message.data) as ServerEvent;
        if (event.t === 'hello') {
          this.viewer = event.viewer;
        }
        this.eventListeners.forEach((listener) => listener(event));
      } else {
        this.dispatch(message.data);
      }
    };
    socket.onclose = () => {
      this.socket = null;
      this.stateListeners.forEach((listener) => listener(false));
      setTimeout(() => this.connect(), this.retry);
      this.retry = Math.min(this.retry * 2, 4000);
    };
  }

  send(message: ClientMessage): void {
    if (this.socket?.readyState === WebSocket.OPEN && (!this.viewer || LOOKS.has(message.t))) {
      this.socket.send(JSON.stringify(message));
    }
  }

  /** Asks for machine-wide blocks. */
  subscribe(blocks: BlockName[], fps = 30): Stop {
    const key = Symbol();
    this.wants.set(key, { blocks, fps });
    this.requestFlush();
    return () => {
      this.wants.delete(key);
      this.requestFlush();
    };
  }

  /** Streams levels or activity of one part of the circuit. The listener gets the latest known block at once. */
  watch(path: string, kind: WatchItem['kind'], listener: BlockListener): Stop {
    const key = `${kind}:${path}`;
    let watch = this.watches.get(key);
    if (!watch) {
      watch = { item: { id: this.takeId(), path, kind }, listeners: new Set(), last: null };
      this.watches.set(key, watch);
      this.watchById.set(watch.item.id, watch);
      this.requestFlush();
    } else if (watch.last) {
      listener(watch.last.block, watch.last.cycle);
    }
    const entry = watch;
    entry.listeners.add(listener);
    return () => {
      entry.listeners.delete(listener);
      if (entry.listeners.size === 0 && this.watches.get(key) === entry) {
        this.watches.delete(key);
        this.watchById.delete(entry.item.id);
        this.requestFlush();
      }
    };
  }

  watchMemory(address: number, count: number, listener: BlockListener): Stop {
    const id = this.takeId();
    this.memory.set(id, { id, address, count, listener });
    this.requestFlush();
    return () => {
      this.memory.delete(id);
      this.requestFlush();
    };
  }

  onBlock(type: number, listener: BlockListener): Stop {
    let set = this.blockListeners.get(type);
    if (!set) {
      set = new Set();
      this.blockListeners.set(type, set);
    }
    const listeners = set;
    listeners.add(listener);
    return () => listeners.delete(listener);
  }

  onEvent(listener: EventListener): Stop {
    this.eventListeners.add(listener);
    return () => this.eventListeners.delete(listener);
  }

  onState(listener: StateListener): Stop {
    this.stateListeners.add(listener);
    return () => this.stateListeners.delete(listener);
  }

  private dispatch(data: ArrayBuffer): void {
    const frame = decodeFrame(data);
    for (const block of frame.blocks) {
      if (block.type === BLOCK_NETS || block.type === BLOCK_FETS || block.type === BLOCK_ACTIVITY) {
        const watch = this.watchById.get(block.id);
        if (watch) {
          watch.last = { block, cycle: frame.cycle };
          watch.listeners.forEach((listener) => listener(block, frame.cycle));
        }
      } else if (block.type === BLOCK_MEMORY) {
        this.memory.get(block.id)?.listener(block, frame.cycle);
      } else {
        this.blockListeners.get(block.type)?.forEach((listener) => listener(block, frame.cycle));
      }
    }
  }

  private takeId(): number {
    const id = this.nextId;
    this.nextId = (this.nextId % 65535) + 1;
    return id;
  }

  private requestFlush(): void {
    if (!this.flushing) {
      this.flushing = true;
      queueMicrotask(() => {
        this.flushing = false;
        this.flush();
      });
    }
  }

  private flush(): void {
    const blocks = new Set<BlockName>();
    let fps = 1;
    for (const want of this.wants.values()) {
      want.blocks.forEach((block) => blocks.add(block));
      fps = Math.max(fps, want.fps);
    }
    this.send({ t: 'subscribe', blocks: [...blocks], fps });
    this.send({ t: 'watch', items: [...this.watches.values()].map((watch) => watch.item) });
    this.send({ t: 'memory', windows: [...this.memory.values()].map(({ id, address, count }) => ({ id, address, count })) });
  }
}

export const connection = new MachineConnection();
