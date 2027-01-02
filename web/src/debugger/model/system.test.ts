import { describe, expect, it } from 'vitest';
import type { OsBlock } from '../../net/protocol';
import { cpuShares, deadlocksInWords, deadlockStory, mutexStory, inWords, LIBRARY, lockQueue, lockStory, osEvents, programMemory, programsOf } from './system';

type Process = OsBlock['processes'][number];
const process = (pid: number, name: string, more: Partial<Process> = {}): Process => ({ pid, parent: 1, name, state: 'ready', waitingFor: null, console: 0, base: 0, size: 0, ticks: 0, program: null, ...more });
const os = (processes: Process[], more: Partial<OsBlock> = {}): OsBlock => ({ ready: true, uptimeMs: 1000, processes, locks: [], memory: { total: 0, free: 0, blocks: [] }, consoles: [], deadlocks: [], standstills: [], mutexes: [], ...more });

describe('the share of CPU time', () => {
  it('compares two moments', () => {
    const before = os([process(0, 'IDLE', { ticks: 10 }), process(5, 'SORT', { ticks: 10 })]);
    const now = os([process(0, 'IDLE', { ticks: 35 }), process(5, 'SORT', { ticks: 85 }), process(6, 'NEW', { ticks: 0 })]);
    expect([...cpuShares(before, now)]).toEqual([
      [0, 0.25],
      [5, 0.75],
      [6, 0],
    ]);
  });
  it('is empty when no time has passed', () => {
    expect(cpuShares(os([process(1, 'A')]), os([process(1, 'A')])).get(1)).toBe(0);
  });
});

describe('the story of a lock', () => {
  it('tells two copies of a program apart', () => {
    const twins = [process(8, 'WRITER'), process(9, 'WRITER')];
    expect(lockStory({ name: 'disk', owner: 9, waiters: [8], acquired: 1, contended: 1 }, twins)).toMatch(/^WRITER 9 may use it. WRITER 8 is next/);
  });
  const processes = [process(2, 'COMMAND'), process(5, 'TYPE'), process(6, 'COPY')];
  it('says who holds it and who waits', () => {
    expect(lockStory({ name: 'disk', owner: 2, waiters: [5, 6], acquired: 4, contended: 2 }, processes)).toBe('COMMAND may use it. TYPE is next, then COPY. They sleep until it is given back.');
    expect(lockStory({ name: 'disk', owner: 2, waiters: [5], acquired: 4, contended: 2 }, processes)).toBe('COMMAND may use it. TYPE is next. It sleeps until the lock is given back.');
    expect(lockStory({ name: 'disk', owner: 2, waiters: [], acquired: 4, contended: 2 }, processes)).toBe('COMMAND may use it. Nobody waits.');
    expect(lockStory({ name: 'disk', owner: null, waiters: [], acquired: 4, contended: 2 }, processes)).toBe('Free. Whoever asks first gets it.');
  });
});

it('describes program memory from the first to the last tryte, with gaps left out', () => {
  const state = os([process(5, 'SORT', { base: 1008, size: 90 })], {
    memory: {
      total: 1100,
      free: 200,
      blocks: [
        { address: 729, size: 71, owner: 5 },
        { address: 800, size: 200, owner: null },
        { address: 1000, size: 100, owner: 5 },
        { address: 1100, size: 9, owner: 9 },
      ],
    },
  });
  expect(programMemory(state).map(({ address, owner, text }) => [address, owner, text])).toEqual([
    [729, 5, 'asked for by SORT'],
    [800, null, 'free'],
    [1000, 5, 'SORT: code, variables and stack'],
    [1100, 9, 'left by process 9'],
  ]);
});

it('knows the code of a shared library', () => {
  const state = os([process(5, 'SORT')], { memory: { total: 9, free: 0, blocks: [{ address: 729, size: 19683, owner: LIBRARY }] } });
  expect(programMemory(state)[0]?.text).toBe('a shared library: code that several programs use');
});

describe('events', () => {
  it('reports programs that start and end, and queues at locks', () => {
    const lock = { name: 'disk', owner: 2, waiters: [] as number[], acquired: 1, contended: 0 };
    const before = os([process(2, 'COMMAND'), process(5, 'SORT')], { locks: [lock] });
    const now = os([process(2, 'COMMAND'), process(6, 'TYPE', { parent: 2 })], { locks: [{ ...lock, contended: 1 }] });
    expect(osEvents(before, now)).toEqual(['SORT, process 5, ended', 'COMMAND started TYPE as process 6', 'A process had to queue for the lock disk']);
  });
  it('treats a pid used again by another program as a new process', () => {
    expect(osEvents(os([process(5, 'SORT')]), os([process(5, 'TYPE')]))).toEqual(['SORT, process 5, ended', 'TYPE started as process 5']);
  });
  it('tells when a program starts a thread, when one ends and when they lock each other out', () => {
    const program = process(8, 'PHILO', { parent: 2 });
    const thread = (pid: number): Process => process(pid, 'PHILO', { parent: 8, program: 8 });
    expect(osEvents(os([program, thread(9)]), os([program, thread(10), thread(11)], { deadlocks: [[10, 11]] }))).toEqual([
      'Thread 9 of PHILO ended',
      'PHILO started thread 10',
      'PHILO started thread 11',
      'Deadlock in PHILO: threads 10 and 11 wait for each other',
    ]);
    expect(osEvents(os([program, thread(9)]), os([program, thread(9)], { deadlocks: [[9]] }))).toEqual(['Deadlock in PHILO: thread 9 waits for itself']);
    // The end of the program is news enough.
    expect(osEvents(os([program, thread(10)], { deadlocks: [[10, 8]] }), os([]))).toEqual(['PHILO, process 8, ended']);
    expect(osEvents(os([program, thread(10)], { deadlocks: [[8, 10]] }), os([program, thread(10)], { deadlocks: [[8, 10]] }))).toEqual([]);
  });
  it('is silent at first sight and after a restart', () => {
    expect(osEvents(null, os([process(5, 'SORT')]))).toEqual([]);
    expect(osEvents(os([process(5, 'SORT')], { uptimeMs: 9000 }), os([], { uptimeMs: 10 }))).toEqual(['The operating system started again']);
  });
});

describe('threads', () => {
  const table = [
    process(0, 'IDLE', { ticks: 5 }),
    process(8, 'PHILO', { ticks: 1, size: 90 }),
    process(3, 'COMMAND', { ticks: 2 }),
    process(9, 'PHILO', { ticks: 10, program: 8 }),
    process(10, 'PHILO', { ticks: 20, program: 8 }),
  ];
  it('stand under their program, whose time is that of all together', () => {
    expect(programsOf(table).map(({ process: { pid }, threads, ticks }) => [pid, threads.map((thread) => thread.pid), ticks])).toEqual([
      [0, [], 5],
      [8, [9, 10], 31],
      [3, [], 2],
    ]);
  });
  it('that lock each other out are named in the order in which they wait', () => {
    expect(deadlockStory([9, 10], table)).toBe('Deadlock in PHILO: thread 9 waits for thread 10, and 10 waits for 9. None of them can ever go on.');
    expect(deadlockStory([9], table)).toBe('Deadlock in PHILO: thread 9 waits for a mutex that it has itself. It can never go on.');
    expect(deadlockStory([8, 10, 9], table)).toBe('Deadlock in PHILO: thread 8 waits for thread 10, 10 waits for 9, and 9 waits for 8. None of them can ever go on.');
  });
  it('that all wait are named even where nobody knows for whom', () => {
    expect(deadlocksInWords(os(table))).toBeNull();
    expect(deadlocksInWords(os(table, { deadlocks: [[9]], standstills: [8] }))).toBe(
      'Deadlock in PHILO: thread 9 waits for a mutex that it has itself. It can never go on. Deadlock in PHILO: all its threads wait, and nobody is left to wake them.',
    );
    expect(osEvents(os(table), os(table, { standstills: [8] }))).toEqual(['Deadlock in PHILO: all its threads wait']);
    expect(osEvents(os(table, { standstills: [8] }), os(table, { standstills: [8] }))).toEqual([]);
  });
  it('that block each other may belong to several programs', () => {
    const two = [process(5, 'LEFT'), process(6, 'RIGHT'), process(7, 'RIGHT')];
    expect(deadlockStory([5, 6], two)).toBe('Deadlock between LEFT and RIGHT 6: thread 5 waits for thread 6, and 6 waits for 5. None of them can ever go on.');
    expect(osEvents(os(two), os(two, { deadlocks: [[5, 6]] }))).toEqual(['Deadlock between LEFT and RIGHT 6: threads 5 and 6 wait for each other']);
  });
});

describe('a mutex with a name', () => {
  const programs = [process(5, 'SAVE'), process(6, 'COPY')];
  const mutex = { name: 'disk', owner: null, waiters: [], opened: 1, stays: false };
  it('tells who has it and what becomes of it', () => {
    expect(mutexStory(mutex, programs)).toBe('Free. One program has it open.');
    expect(mutexStory({ ...mutex, owner: 5, waiters: [6], opened: 2 }, programs)).toBe(
      'SAVE may use it. COPY is next. It sleeps until the lock is given back. When SAVE ends, it is unlocked.',
    );
    expect(mutexStory({ ...mutex, owner: 5, stays: true }, programs)).toBe('SAVE may use it. Nobody waits. When SAVE ends, it stays locked.');
    expect(mutexStory({ ...mutex, owner: -1, stays: true }, programs)).toBe(
      'Its program has ended, and it was meant to stay locked. Any program can unlock it, and so does the command MUTEX /U disk.',
    );
  });
});

it('says in words what a process does', () => {
  expect(inWords(process(5, 'A', { state: 'running' }))).toBe('runs');
  expect(inWords(process(5, 'A'))).toBe('ready, waits for the CPU');
  expect(inWords(process(1, 'A', { state: 'sleeping', waitingFor: 'time: 90 ms left' }))).toBe('sleeps, 90 ms left');
  expect(inWords(process(5, 'A', { state: 'sleeping', waitingFor: 'a key' }))).toBe('waits for a key');
  expect(inWords(process(0, 'IDLE'))).toBe('runs when nobody else can');
});

describe('the queue at a lock', () => {
  const table = [process(0, 'IDLE'), process(2, 'COMMAND'), process(5, 'TYPE'), process(6, 'COPY'), process(7, 'SORT')];
  const lock = { name: 'disk', owner: 6, waiters: [2, 5, 7], acquired: 1, contended: 3 };
  it('is in the order in which the kernel wakes: behind the owner in the process table, then round to its start', () => {
    expect(lockQueue(lock, table)).toEqual([7, 2, 5]);
    expect(lockQueue({ ...lock, owner: 0 }, table)).toEqual([2, 5, 7]);
    expect(lockStory(lock, table)).toMatch(/^COPY may use it. SORT is next, then COMMAND, TYPE./);
  });
  it('does not call a lock free for all while others still queue', () => {
    expect(lockStory({ ...lock, owner: null }, table)).toBe('Just given back. The process that was woken takes it as soon as it runs.');
  });
});
