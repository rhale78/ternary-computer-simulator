import type { OsBlock } from '../../net/protocol';

/** The owner of the code of shared libraries, which everybody may read: see os/kernel/library.c. */
export const LIBRARY = -2;

type Process = OsBlock['processes'][number];
type Lock = OsBlock['locks'][number];
type Mutex = OsBlock['mutexes'][number];

export interface Program {
  process: Process;
  /** Those that it has started. The process itself is the main thread. */
  threads: Process[];
  /** The time of all of them together. */
  ticks: number;
}

export function programsOf(processes: readonly Process[]): Program[] {
  return processes
    .filter((process) => process.program === null)
    .map((process) => {
      const threads = processes.filter((candidate) => candidate.program === process.pid);
      return { process, threads, ticks: threads.reduce((sum, thread) => sum + thread.ticks, process.ticks) };
    });
}

/** A mutex with a name can let threads of several programs wait for each other. */
function deadlocked(ring: readonly number[], processes: readonly Process[]): string {
  const programs = new Set(ring.map((pid) => processes.find((process) => process.pid === pid)?.program ?? pid));
  if (programs.size > 1) {
    const names = [...programs].map((pid) => nameOf(pid, processes));
    return `Deadlock between ${names.slice(0, -1).join(', ')} and ${names.at(-1)}`;
  }
  return `Deadlock in ${processes.find((process) => process.pid === ring[0])?.name ?? 'a program'}`;
}

/** @param ring Threads of which each waits for the next one, and the last for the first. */
export function deadlockStory(ring: readonly number[], processes: readonly Process[]): string {
  if (ring.length === 1) {
    return `${deadlocked(ring, processes)}: thread ${ring[0]} waits for a mutex that it has itself. It can never go on.`;
  }
  const waits = ring.map((pid, i) => {
    const next = ring[(i + 1) % ring.length];
    return i === 0 ? `thread ${pid} waits for thread ${next}` : `${pid} waits for ${next}`;
  });
  const last = waits.pop();
  return `${deadlocked(ring, processes)}: ${waits.join(', ')}, and ${last}. None of them can ever go on.`;
}

/** Everything that is stuck for ever, or null. */
export function deadlocksInWords({ deadlocks, standstills, processes }: OsBlock): string | null {
  const stories = [
    ...deadlocks.map((ring) => deadlockStory(ring, processes)),
    ...standstills.map((pid) => `${deadlocked([pid], processes)}: all its threads wait, and nobody is left to wake them.`),
  ];
  return stories.length === 0 ? null : stories.join(' ');
}

/** The name, with the number where several processes have the same one. */
function nameOf(pid: number, processes: readonly Process[]): string {
  const name = processes.find((process) => process.pid === pid)?.name;
  return name === undefined ? `process ${pid}` : processes.filter((process) => process.name === name).length > 1 ? `${name} ${pid}` : name;
}

/** Which part of the time between two moments each process had the CPU. */
export function cpuShares(before: OsBlock | null, now: OsBlock): Map<number, number> {
  const used = now.processes.map((process) => {
    const old = before?.processes.find((candidate) => candidate.pid === process.pid && candidate.name === process.name);
    return Math.max(0, process.ticks - (old?.ticks ?? 0));
  });
  const all = used.reduce((sum, ticks) => sum + ticks, 0);
  return new Map(now.processes.map((process, i) => [process.pid, all === 0 ? 0 : used[i] / all]));
}

/**
 * The waiters in the order in which they will get the lock. The kernel does not keep a queue: whoever gives the lock back
 * wakes the first waiter behind itself in the process table, and the table begins again after its end.
 */
export function lockQueue(lock: Lock, processes: readonly Process[]): number[] {
  const place = (pid: number): number => processes.findIndex((process) => process.pid === pid);
  const from = lock.owner === null ? -1 : place(lock.owner);
  const distance = (pid: number): number => (place(pid) - from + processes.length) % processes.length;
  return [...lock.waiters].sort((a, b) => distance(a) - distance(b));
}

export function lockStory(lock: Lock, processes: readonly Process[]): string {
  if (lock.owner === null) {
    return lock.waiters.length > 0 ? 'Just given back. The process that was woken takes it as soon as it runs.' : 'Free. Whoever asks first gets it.';
  }
  const [next, ...others] = lockQueue(lock, processes).map((pid) => nameOf(pid, processes));
  return `${nameOf(lock.owner, processes)} may use it. ${queueStory(next, others)}`;
}

function queueStory(next: string | undefined, others: readonly string[]): string {
  if (next === undefined) {
    return 'Nobody waits.';
  }
  return others.length === 0
    ? `${next} is next. It sleeps until the lock is given back.`
    : `${next} is next, then ${others.join(', ')}. They sleep until it is given back.`;
}

export function mutexStory(mutex: Mutex, processes: readonly Process[]): string {
  if (mutex.owner === null) {
    return `Free. ${mutex.opened === 1 ? 'One program has' : `${mutex.opened} programs have`} it open.`;
  }
  if (mutex.owner < 0) {
    return `Its program has ended, and it was meant to stay locked. Any program can unlock it, and so does the command MUTEX /U ${mutex.name}.`;
  }
  const [next, ...others] = mutex.waiters.map((pid) => nameOf(pid, processes));
  const owner = nameOf(mutex.owner, processes);
  return `${owner} may use it. ${queueStory(next, others)} When ${owner} ends, it ${mutex.stays ? 'stays locked' : 'is unlocked'}.`;
}

export interface MemoryPart {
  address: number;
  size: number;
  /** null for free memory. */
  owner: number | null;
  text: string;
}

/** The blocks of the memory that programs get theirs from. */
export function programMemory(os: OsBlock): MemoryPart[] {
  return os.memory.blocks.map((block) => {
    const owner = os.processes.find((process) => process.pid === block.owner);
    const text =
      block.owner === null
        ? 'free'
        : block.owner === LIBRARY
          ? 'a shared library: code that several programs use'
        : !owner
          ? `left by process ${block.owner}`
          : owner.size > 0 && owner.base >= block.address && owner.base < block.address + block.size
            ? `${owner.name}: code, variables and stack`
            : `asked for by ${owner.name}`;
    return { ...block, text };
  });
}

/** What happened between two looks at the operating system. */
export function osEvents(before: OsBlock | null, now: OsBlock): string[] {
  if (!before) {
    return [];
  }
  if (now.uptimeMs < before.uptimeMs) {
    return ['The operating system started again'];
  }
  const same = (a: Process, b: Process): boolean => a.pid === b.pid && a.name === b.name;
  const events: string[] = [];
  for (const old of before.processes) {
    if (now.processes.some((process) => same(process, old))) {
      continue;
    }
    if (old.program === null) {
      events.push(`${old.name}, process ${old.pid}, ended`);
    } else if (now.processes.some((process) => process.pid === old.program)) {
      events.push(`Thread ${old.pid} of ${old.name} ended`);
    }
  }
  for (const process of now.processes) {
    if (before.processes.some((old) => same(process, old))) {
      continue;
    }
    if (process.program !== null) {
      events.push(`${process.name} started thread ${process.pid}`);
    } else {
      const parent = now.processes.find((candidate) => candidate.pid === process.parent && candidate.pid !== process.pid);
      events.push(parent ? `${parent.name} started ${process.name} as process ${process.pid}` : `${process.name} started as process ${process.pid}`);
    }
  }
  for (const lock of now.locks) {
    const old = before.locks.find((candidate) => candidate.name === lock.name);
    if (old && lock.contended > old.contended) {
      events.push(`A process had to queue for the lock ${lock.name}`);
    }
  }
  for (const ring of now.deadlocks) {
    if (!before.deadlocks.some((old) => old.join() === ring.join())) {
      const who = ring.length === 1 ? `thread ${ring[0]} waits for itself` : `threads ${ring.slice(0, -1).join(', ')} and ${ring.at(-1)} wait for each other`;
      events.push(`${deadlocked(ring, now.processes)}: ${who}`);
    }
  }
  for (const pid of now.standstills) {
    if (!before.standstills.includes(pid)) {
      events.push(`${deadlocked([pid], now.processes)}: all its threads wait`);
    }
  }
  return events;
}

const STATES: Record<Process['state'], string> = {
  running: 'runs',
  ready: 'ready, waits for the CPU',
  sleeping: 'sleeps',
  waiting: 'waits',
  ended: 'has ended',
};

export function inWords(process: Process): string {
  if (process.pid === 0 && process.state !== 'running') {
    return 'runs when nobody else can';
  }
  const time = process.waitingFor && /^time: (.*)$/.exec(process.waitingFor);
  return time ? `sleeps, ${time[1]}` : process.waitingFor ? `waits for ${process.waitingFor}` : STATES[process.state];
}
