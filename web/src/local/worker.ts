/// <reference lib="webworker" />
import { DriveSaver, openDrive, type Base, type Opened } from './drive';
import { browserDrive } from './keep';
import type { FromWorker, ToWorker } from './talk';

/** Program.cs of TernarySim.Web. */
interface Machine {
  Create(): void;
  Start(rom: Uint8Array, disk: Uint8Array, written: Uint8Array, kernelSymbols: string, romSymbols: string): void;
  IsCurrent(disk: Uint8Array, written: Uint8Array): boolean;
  KeptFiles(): string[];
  Renew(disk: Uint8Array, before: Uint8Array, written: Uint8Array): Uint8Array;
  AddSources(archive: Uint8Array): void;
  AddSymbols(archive: Uint8Array): void;
  Receive(message: string): void;
  Tick(): number;
  TakeFrame(): Uint8Array | null;
  TakeEvents(): string[];
  TakeWritten(): Uint8Array;
  Ask(method: string, address: string, body: string): Promise<string>;
  TakeMoment(): Promise<void>;
  TakenMoment(): Uint8Array;
  LoadMoment(moment: Uint8Array, run: boolean): Promise<void>;
  Download(path: string, form: string): Uint8Array;
}

/** machine/system.json, written by tools/page.mjs. */
interface System {
  /** Changes with every change of the system. */
  version: string;
  files: Record<'rom' | 'disk' | 'kernel' | 'romSymbols' | 'sources' | 'symbols', { name: string; bytes: number }>;
}

/** What this needs of dotnet.js. */
interface Loader {
  /** The answer replaces the usual way to a file. */
  withResourceLoader(load: (type: string, name: string, address: string) => Promise<Response> | null): Loader;
  create(): Promise<{ getAssemblyExports(name: string): Promise<{ TernarySim: { Web: { Program: Machine } } }>; getConfig(): { mainAssemblyName: string } }>;
}

const scope = self as unknown as DedicatedWorkerGlobalScope;
const say = (message: FromWorker, move: Transferable[] = []): void => scope.postMessage(message, move);
/** Whoever has this lock saves drive C. Two tabs would mix their sectors into a drive that belongs to neither. */
const LOCK = 'ternarysim drive C';
const SAVE_EVERY = 250;

const place = new URL('machine/', scope.name);
const waiting: ToWorker[] = [];
let machine: Machine | null = null;

async function load(name: string): Promise<Uint8Array<ArrayBuffer>> {
  const response = await fetch(new URL(name, place));
  if (!response.ok) {
    throw new Error(`${name} could not be loaded (${response.status}).`);
  }
  return new Uint8Array(await response.arrayBuffer());
}

/** Files are packed. A server may have unpacked them on the way, so look. */
async function unpacked(bytes: Uint8Array<ArrayBuffer>): Promise<Uint8Array> {
  return bytes[0] === 0x1f && bytes[1] === 0x8b ? new Uint8Array(await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer()) : bytes;
}

/** The parts of the program are packed by tools/page.mjs under names of their own. */
function program(_type: string, name: string, address: string): Promise<Response> | null {
  return name.endsWith('.wasm')
    ? load(`${new URL(address, place).href}.bin`).then(async (bytes) => new Response((await unpacked(bytes)) as Uint8Array<ArrayBuffer>, { headers: { 'Content-Type': 'application/wasm' } }))
    : null;
}

async function start(): Promise<void> {
  say({ t: 'progress', text: 'Loading the machine', done: 0 });
  const system = (await (await fetch(new URL('system.json', place), { cache: 'no-cache' })).json()) as System;
  const file = async (which: keyof System['files']): Promise<Uint8Array<ArrayBuffer>> => load(`${system.files[which].name}?${system.version}`);
  const [runtime, rom, disk, kernel, romSymbols] = await Promise.all([
    import(/* @vite-ignore */ new URL('_framework/dotnet.js', place).href) as Promise<{ dotnet: Loader }>,
    file('rom'),
    file('disk'),
    file('kernel'),
    file('romSymbols'),
  ]);
  say({ t: 'progress', text: 'Starting the machine', done: 0.5 });
  const { getAssemblyExports, getConfig } = await runtime.dotnet.withResourceLoader(program).create();
  const made = (await getAssemblyExports(getConfig().mainAssemblyName)).TernarySim.Web.Program;
  const drive = await unpacked(disk);
  const now: Base = { version: system.version, disk };
  const { written, saves, fresh, problem } = await lastVisit(made, now, drive);
  say({ t: 'progress', text: 'Building the circuits', done: 0.7 });
  made.Create();
  const text = async (bytes: Uint8Array<ArrayBuffer>): Promise<string> => new TextDecoder().decode(await unpacked(bytes));
  made.Start(await unpacked(rom), drive, written, await text(kernel), await text(romSymbols));
  machine = made;
  say({ t: 'open' });
  waiting.splice(0).forEach(obey);
  turn();
  say({ t: 'unsaved', text: problem });
  if (stayed.length > 0) {
    notice(`The system on drive C is new. These files of it were changed by you, or were yours before, so they stay as they are: ${stayed.slice(0, MOST_NAMES).join(', ')}${stayed.length > MOST_NAMES ? ` and ${stayed.length - MOST_NAMES} more` : ''}.`);
  }
  if (saves) {
    saver = new DriveSaver(browserDrive, now, fresh, (text) => say({ t: 'unsaved', text }));
    setInterval(save, SAVE_EVERY);
  }
  // Not needed to start, only to look into programs.
  try {
    made.AddSymbols(await unpacked(await file('symbols')));
    made.AddSources(await unpacked(await file('sources')));
  } catch (error) {
    notice(`The sources of the programs could not be loaded: ${reason(error)} Everything else works.`);
  }
}

/** Holds the lock as long as this worker lives. False: another tab has it. */
const isAlone = (): Promise<boolean> =>
  new Promise((resolve) => {
    navigator.locks
      .request(LOCK, { ifAvailable: true }, (lock) => {
        resolve(lock !== null);
        return lock && new Promise(() => undefined);
      })
      .catch(() => resolve(false));
  });

async function lastVisit(made: Machine, now: Base, drive: Uint8Array): Promise<Opened> {
  // Browsers have locks only on pages that nobody can change on the way: https, or this computer.
  const canLock = 'locks' in navigator;
  const alone = canLock && (await isAlone());
  const opened = await openDrive(
    browserDrive,
    now,
    alone,
    (written) => made.IsCurrent(drive, written),
    async (before, written) => {
      const renewed = made.Renew(drive, await unpacked(before.disk as Uint8Array<ArrayBuffer>), written);
      stayed = made.KeptFiles();
      return renewed;
    },
  );
  return alone || opened.problem
    ? opened
    : {
        ...opened,
        problem: canLock
          ? 'TernarySim is open in another tab, and only that one saves files. To save them here, close the other tab and load this page again.'
          : 'This page saves no files, because it did not come over https. They are gone when you close it.',
      };
}

/** Files of the system that the visitor had changed, so the new version did not replace them. */
let stayed: string[] = [];
const MOST_NAMES = 5;
let saver: DriveSaver | null = null;

function save(): void {
  if (!saver || !machine) {
    return;
  }
  for (let written = machine.TakeWritten(); written.length > 0; written = machine.TakeWritten()) {
    saver.add(written);
  }
  void saver.save();
}

const notice = (text: string): void => say({ t: 'event', json: JSON.stringify({ t: 'notice', level: 'warning', text }) });
let quiet = 0;

const reason = (error: unknown): string => (error instanceof Error ? error.message : String(error));

// The machine works in short portions, and between them the messages of the page come in. A message channel comes round at once; a timer would wait 4 ms.
const again = new MessageChannel();
let timer: ReturnType<typeof setTimeout> | undefined;
let called = false;
again.port1.onmessage = () => {
  called = false;
  turn();
};

function soon(): void {
  clearTimeout(timer);
  if (!called) {
    called = true;
    again.port2.postMessage(null);
  }
}

function turn(): void {
  clearTimeout(timer);
  let wait = 0.05;
  try {
    wait = machine!.Tick();
  } catch (error) {
    // The machine goes on, as behind the server. It says so at most every two seconds.
    if (performance.now() > quiet) {
      quiet = performance.now() + 2000;
      notice(`Internal problem: ${reason(error)}`);
    }
  }
  machine!.TakeEvents().forEach((json) => say({ t: 'event', json }));
  const frame = machine!.TakeFrame();
  if (frame) {
    const bytes = frame.slice().buffer;
    say({ t: 'frame', bytes }, [bytes]);
  }
  if (wait > 0) {
    timer = setTimeout(turn, Math.min(wait, 0.25) * 1000);
  } else {
    soon();
  }
}

function obey(message: ToWorker): void {
  if (!machine) {
    waiting.push(message);
    return;
  }
  if (message.t === 'save') {
    save();
    return;
  }
  if (message.t === 'message') {
    machine.Receive(message.json);
  } else if (message.t === 'ask') {
    const { id } = message;
    machine.Ask(message.method, message.address, message.body).then(
      (text) => say({ t: 'answer', id, ...(JSON.parse(text) as { status: number; body: unknown }) }),
      (error: unknown) => say({ t: 'answer', id, status: 500, body: { error: reason(error) } }),
    );
  } else if (message.t === 'takeMoment' || message.t === 'loadMoment') {
    const { id } = message;
    const made = machine;
    (message.t === 'takeMoment' ? made.TakeMoment() : made.LoadMoment(message.moment, message.run)).then(
      () => {
        const bytes = message.t === 'takeMoment' ? made.TakenMoment().slice().buffer : new ArrayBuffer(0);
        say({ t: 'file', id, trits: false, bytes }, [bytes]);
      },
      (error: unknown) => say({ t: 'answer', id, status: 409, body: { error: reason(error) } }),
    );
  } else {
    try {
      const file = machine.Download(message.path, message.form);
      const bytes = file.slice(1).buffer;
      say({ t: 'file', id: message.id, trits: file[0] === 1, bytes }, [bytes]);
    } catch (error) {
      say({ t: 'answer', id: message.id, status: 422, body: { error: reason(error) } });
    }
  }
  soon();
}

scope.onmessage = (event: MessageEvent<ToWorker>) => obey(event.data);
start().catch((error: unknown) => say({ t: 'failed', text: reason(error) }));
