import { Fragment, useEffect, useRef, useState } from 'react';
import { LockSimpleIcon } from '@phosphor-icons/react/dist/csr/LockSimple';
import { LockSimpleOpenIcon } from '@phosphor-icons/react/dist/csr/LockSimpleOpen';
import { useNavigation } from '../app/navigation';
import { Button, classes, Empty, toast } from '../design';
import type { ImageDto, OsBlock } from '../net/protocol';
import { useBlocks, useMachine } from '../net/stores';
import { addBreakpoint, changeBreakpoint, removeBreakpoint } from './breakpoints';
import { useCalm } from './calm';
import { UPPER_LOW } from './model/regions';
import { cpuShares, deadlocksInWords, inWords, LIBRARY, lockQueue, lockStory, type MemoryPart, mutexStory, programMemory, programsOf } from './model/system';
import { useEventLog } from './parts/useEventLog';
import { queuePoint, useImages } from './programs';
import './debugger.css';

type Process = OsBlock['processes'][number];

const COLOURS = 5;
const TICK_MS = 10;
const LOWEST = -797_161;

const kindOf = (pid: number | null): string => (pid === null ? 'part-free' : `kind-${Math.abs(pid) % COLOURS}`);
const seconds = (ticks: number): string => `${((ticks * TICK_MS) / 1000).toFixed(2)} s`;
const trytes = (count: number): string => count.toLocaleString('en');

function showMemory(address: number): void {
  const { show, select } = useNavigation.getState();
  show('machine');
  select({ kind: 'address', address });
}

/** The operating system from inside: who runs, who waits for what, and who has which memory. */
export default function SystemView() {
  useBlocks(['status', 'os'], 5);
  const os = useCalm((state) => state.os, 2);
  const images = useImages();
  const shares = useShares(os);
  const [chosen, setChosen] = useState<number | null>(null);
  const selection = useNavigation((state) => state.selection);
  useEffect(() => {
    if (selection?.kind === 'process') {
      setChosen(selection.pid);
    }
  }, [selection]);
  if (!os?.ready) {
    return (
      <div className="on-film view-page">
        <Empty title="The operating system does not run yet">Switch the machine on and start it. The BIOS loads TernDOS from drive C.</Empty>
      </div>
    );
  }
  const process = os.processes.find((candidate) => candidate.pid === chosen);
  return (
    <div className="on-film system-view">
      <Processes os={os} shares={shares} chosen={chosen} onChoose={setChosen} />
      {process && <ProcessActions process={process} />}
      <Locks os={os} images={images} chosen={chosen} />
      <MemoryMap os={os} images={images} chosen={chosen} onChoose={setChosen} />
      <Consoles os={os} />
      <EventLog />
    </div>
  );
}

/** CPU shares over about the last second. */
function useShares(os: OsBlock | null): Map<number, number> {
  const old = useRef<OsBlock[]>([]);
  if (os && old.current.at(-1) !== os) {
    const last = old.current.at(-1);
    old.current = last && last.uptimeMs > os.uptimeMs ? [os] : [...old.current.filter((moment) => os.uptimeMs - moment.uptimeMs < 1200), os];
  }
  return os ? cpuShares(old.current.find((moment) => moment !== os) ?? null, os) : new Map();
}

interface ProcessesProps {
  os: OsBlock;
  shares: Map<number, number>;
  chosen: number | null;
  onChoose: (pid: number | null) => void;
}

function Processes({ os, shares, chosen, onChoose }: ProcessesProps) {
  const stuck = deadlocksInWords(os);
  return (
    <section className="system-part">
      <h2>Processes</h2>
      <p className="view-hint">
        Only one runs at a time. A timer switches between those that are ready, so quickly that all seem to run. A program may start threads: they
        take turns as well, but share its memory.
      </p>
      <p className={classes('deadlock', stuck === null && 'view-hint')} role="status">
        {stuck ?? 'No threads block each other for ever.'}
      </p>
      <div className="system-scroll">
        <table className="process-table">
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col" className="process-state">
                State
              </th>
              <th scope="col">CPU now</th>
              <th scope="col" className="number">
                CPU time
              </th>
              <th scope="col" className="number">
                Memory
              </th>
              <th scope="col" className="number">
                Console
              </th>
            </tr>
          </thead>
          <tbody>
            {programsOf(os.processes).map(({ process, threads, ticks }) => (
              <Fragment key={process.pid}>
                <Row
                  process={process}
                  share={[process, ...threads].reduce((sum, { pid }) => sum + (shares.get(pid) ?? 0), 0)}
                  ticks={ticks}
                  chosen={chosen}
                  onChoose={onChoose}
                />
                {threads.map((thread) => (
                  <Row key={thread.pid} process={thread} share={shares.get(thread.pid) ?? 0} ticks={thread.ticks} chosen={chosen} onChoose={onChoose} />
                ))}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

interface RowProps extends Pick<ProcessesProps, 'chosen' | 'onChoose'> {
  process: Process;
  share: number;
  ticks: number;
}

/** A program with all its threads together, or one thread that it has started. */
function Row({ process, share, ticks, chosen, onChoose }: RowProps) {
  const isThread = process.program !== null;
  return (
    <tr className={classes(process.pid === chosen && 'chosen', isThread && 'thread-row')} onClick={() => onChoose(process.pid === chosen ? null : process.pid)}>
      <th scope="row">
        <button type="button" aria-pressed={process.pid === chosen}>
          {!isThread && <i className={classes('swatch', kindOf(process.pid))} />}
          {isThread ? 'thread' : process.name} <span className="pid">{process.pid}</span>
        </button>
      </th>
      <td className={classes('process-state', process.state === 'running' && 'state-running')}>{inWords(process)}</td>
      <td>
        <span className="share" role="img" aria-label={`${Math.round(share * 100)} percent`} data-tip={`${Math.round(share * 100)} % of the last second`}>
          <i style={{ width: `${share * 100}%` }} />
        </span>
      </td>
      <td className="number">{seconds(ticks)}</td>
      <td className="number">{isThread ? 'shared' : process.size > 0 ? trytes(process.size) : 'in the kernel'}</td>
      <td className="number">{isThread || process.pid < 2 ? '' : process.console + 1}</td>
    </tr>
  );
}

function ProcessActions({ process }: { process: Process }) {
  const own = process.size > 0;
  return (
    <div className="process-actions">
      <strong>
        {process.name}, {process.program === null ? 'process' : 'thread'} {process.pid}
      </strong>
      {own ? (
        <>
          <span>
            {process.program === null ? 'lies at ' : `shares all memory with process ${process.program}, at `}
            {process.base} to {process.base + process.size - 1}
          </span>
          <Button size="s" onClick={() => useNavigation.getState().showCode(process.base)}>
            Show its code
          </Button>
          <Button size="s" onClick={() => showMemory(process.base)}>
            Show its memory
          </Button>
        </>
      ) : (
        <span>is a part of the kernel and has no memory of its own.</span>
      )}
    </div>
  );
}

function Locks({ os, images, chosen }: { os: OsBlock; images: ImageDto[]; chosen: number | null }) {
  const used = os.locks.filter((lock) => lock.owner !== null || lock.waiters.length > 0);
  const free = os.locks.filter((lock) => !used.includes(lock));
  const person = (pid: number): string => os.processes.find((process) => process.pid === pid)?.name ?? `process ${pid}`;
  const chip = (pid: number) => (
    <span className={classes('person', pid === chosen && 'chosen')}>
      <i className={classes('swatch', kindOf(pid))} />
      {person(pid)} <span className="pid">{pid}</span>
    </span>
  );
  return (
    <section className="system-part">
      <h2>Locks</h2>
      <p className="view-hint">Things that only one process may use at a time, like a room with one key. Whoever has the key works inside; the others queue at the door.</p>
      {used.map((lock) => (
        <div key={lock.name} className="lock">
          <div className="lock-room">
            <span className="lock-name">
              <LockSimpleIcon size={16} weight="fill" /> {lock.name}
            </span>
            {lock.owner === null ? <span className="view-hint">empty</span> : chip(lock.owner)}
          </div>
          {lock.waiters.length > 0 && (
            <ol className="lock-queue" aria-label={`Queue for ${lock.name}`}>
              {lockQueue(lock, os.processes).map((pid) => (
                <li key={pid}>{chip(pid)}</li>
              ))}
            </ol>
          )}
          <p>{lockStory(lock, os.processes)}</p>
        </div>
      ))}
      <ul className="locks-free" aria-label="Free locks">
        {free.map((lock) => (
          <li key={lock.name} data-tip={`Taken ${trytes(lock.acquired)} times so far\n${lock.contended === 0 ? 'Nobody ever had to queue' : `${trytes(lock.contended)} times somebody had to queue`}`}>
            <LockSimpleOpenIcon size={14} /> {lock.name}
            {lock.contended > 0 && <span className="pid">{trytes(lock.contended)} queued</span>}
          </li>
        ))}
      </ul>
      {os.mutexes.length > 0 && <h3>Shared by programs, by name</h3>}
      {os.mutexes.map((mutex) => (
        <div key={mutex.name} className="lock">
          <div className="lock-room">
            <span className="lock-name">
              {mutex.owner === null ? <LockSimpleOpenIcon size={16} /> : <LockSimpleIcon size={16} weight="fill" />} {mutex.name}
            </span>
            {mutex.owner !== null && mutex.owner > 0 ? chip(mutex.owner) : <span className="view-hint">{mutex.owner === null ? 'empty' : 'left locked'}</span>}
          </div>
          {mutex.waiters.length > 0 && (
            <ol className="lock-queue" aria-label={`Queue for ${mutex.name}`}>
              {mutex.waiters.map((pid) => (
                <li key={pid}>{chip(pid)}</li>
              ))}
            </ol>
          )}
          <p>{mutexStory(mutex, os.processes)}</p>
        </div>
      ))}
      <QueueStop images={images} />
    </section>
  );
}

/** Queues last for some milliseconds only. To see one, the machine has to stop at the right moment. */
function QueueStop({ images }: { images: ImageDto[] }) {
  const [address, setAddress] = useState<number | null>(null);
  const breakpoint = useMachine((state) => state.breakpoints.find((item) => item.kind === 'code' && item.address === address));
  useEffect(() => {
    let current = true;
    queuePoint().then(
      (found) => current && setAddress(found),
      () => undefined,
    );
    return () => {
      current = false;
    };
  }, [images]);
  if (address === null) {
    return null;
  }
  const toggle = (): void => {
    if (breakpoint?.enabled) {
      void removeBreakpoint(breakpoint.id);
    } else {
      void (breakpoint ? changeBreakpoint(breakpoint.id, { enabled: true }) : addBreakpoint({ address }));
      toast('The machine will stop as soon as a process finds a lock taken. Two programs that write files on two consoles do it.');
    }
  };
  return (
    <p className="queue-stop">
      <Button size="s" onClick={toggle} aria-pressed={breakpoint?.enabled === true}>
        {breakpoint?.enabled ? 'Do not stop at queues' : 'Stop when somebody has to queue'}
      </Button>
    </p>
  );
}

interface MapProps {
  os: OsBlock;
  images: ImageDto[];
  chosen: number | null;
  onChoose: (pid: number) => void;
}

function MemoryMap({ os, images, chosen, onChoose }: MapProps) {
  const kernel = images.find((image) => image.id === 'kernel');
  const programs = programMemory(os);
  const upper = programs.filter((part) => part.address >= UPPER_LOW);
  const strip = kernel && [
    { address: LOWEST, size: kernel.base - LOWEST, text: 'BIOS variables and the first stack', tone: 'part-free' },
    { address: kernel.base, size: kernel.size, text: 'kernel: code and variables', tone: 'part-kernel' },
    { address: kernel.base + kernel.size, size: -(kernel.base + kernel.size), text: 'kernel heap: a stack for each process, disk cache', tone: 'part-heap' },
  ];
  return (
    <section className="system-part">
      <h2>Memory</h2>
      <p className="view-hint">
        {trytes(os.memory.free)} of {trytes(os.memory.total)} trytes for programs are free. Point at a part to see what it is.
      </p>
      <div className="strip-line">
        <span>{LOWEST}</span>
        <span>kernel, below zero</span>
        <span>-1</span>
      </div>
      <div className="strip">
        {strip?.map((part) => (
          <button
            key={part.address}
            type="button"
            className={part.tone}
            style={{ flexGrow: part.size }}
            aria-label={`${part.text}, ${trytes(part.size)} trytes from ${part.address}`}
            data-tip={`${part.text}\n${trytes(part.size)} trytes from ${part.address}`}
            onClick={() => showMemory(part.address)}
          />
        ))}
      </div>
      <Programs parts={programs.filter((part) => part.address < UPPER_LOW)} title="programs, above zero" chosen={chosen} onChoose={onChoose} />
      {upper.length > 0 && <Programs parts={upper} title="upper RAM, for what does not fit above" chosen={chosen} onChoose={onChoose} />}
    </section>
  );
}

interface ProgramsProps {
  parts: MemoryPart[];
  title: string;
  chosen: number | null;
  onChoose: (pid: number) => void;
}

/** One block of program memory from end to end. */
function Programs({ parts, title, chosen, onChoose }: ProgramsProps) {
  const last = parts.at(-1);
  return (
    <>
      <div className="strip-line">
        <span>{parts[0]?.address ?? 0}</span>
        <span>{title}</span>
        <span>{last ? last.address + last.size - 1 : -1}</span>
      </div>
      <div className="strip">
        {parts.map((part) => (
          <button
            key={part.address}
            type="button"
            className={classes(kindOf(part.owner), part.owner !== null && 'part-owned', part.owner !== null && part.owner === chosen && 'chosen')}
            style={{ flexGrow: part.size }}
            aria-label={`${part.text}, ${trytes(part.size)} trytes from ${part.address}`}
            data-tip={`${part.text}\n${trytes(part.size)} trytes from ${part.address}`}
            onClick={() => (part.owner === null || part.owner === LIBRARY ? showMemory(part.address) : onChoose(part.owner))}
          />
        ))}
      </div>
    </>
  );
}

function Consoles({ os }: { os: OsBlock }) {
  return (
    <section className="system-part">
      <h2>Consoles</h2>
      <p className="view-hint">Alt+F1 to Alt+F3 on the screen switch between them. Keys go to the process in front.</p>
      <ul className="consoles">
        {os.consoles.map((console) => (
          <li key={console.index} className={classes(console.visible && 'chosen')}>
            <strong>{console.index + 1}</strong>
            {os.processes.find((process) => process.pid === console.foreground)?.name ?? 'nobody'}
            {console.visible && <span className="pid">on the screen</span>}
          </li>
        ))}
      </ul>
    </section>
  );
}

function EventLog() {
  const entries = useEventLog((state) => state.entries);
  const box = useRef<HTMLOListElement>(null);
  useEffect(() => {
    box.current?.scrollTo({ top: box.current.scrollHeight });
  }, [entries]);
  return (
    <section className="system-part">
      <h2>What happened</h2>
      {entries.length === 0 ? (
        <p className="view-hint">Nothing since you opened this page. Start a program and it appears here.</p>
      ) : (
        <ol ref={box} className="event-log" tabIndex={0} aria-label="Events, newest last">
          {entries.map((entry) => (
            <li key={entry.id}>
              <span className="pid value">{entry.uptime === null ? '' : `${(entry.uptime / 1000).toFixed(1)} s`}</span>
              <span className={entry.kernel ? 'code' : undefined}>{entry.text}</span>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
