/**
 * The contract between the browser and src/TernarySim.Server. The server's C# records mirror these names in camelCase.
 * docs/spec/06-web.md explains the behaviour behind each message.
 */

import type { Packing } from '../text/packed';

export const PROTOCOL_VERSION = 1;

export type Trit = -1 | 0 | 1;

/** Level codes on the wire and in circuit blocks. */
export const LEVEL_MINUS = 0;
export const LEVEL_ZERO = 1;
export const LEVEL_PLUS = 2;
/** Nothing drives the net. */
export const LEVEL_FLOATING = 3;
/** Two drivers disagree. */
export const LEVEL_CONFLICT = 4;

// ---------------------------------------------------------------------------------------------------------------------
// Browser to server: JSON text messages on /ws
// ---------------------------------------------------------------------------------------------------------------------

/** line stays in the same function or goes back to its caller; into also stops in a called function. */
/** fetch: back to where the present instruction has not even been fetched, with nothing else in the pipeline. */
export type StepUnit = 'phase' | 'cycle' | 'instruction' | 'line' | 'into' | 'over' | 'out' | 'back' | 'fetch';

/** auto: instructions run on the fast engine, circuits are computed for as many cycles as there is time for while watched. */
export type EngineMode = 'auto' | 'fast' | 'gates' | 'transistors';

/** How often the clock chip takes over the real time: every second, every five minutes, never. */
export type ClockSync = 'second' | 'five' | 'never';

export interface Features {
  pipeline: boolean;
  forwarding: boolean;
  prediction: boolean;
  icache: boolean;
  dcache: boolean;
  /** Extra cycles per bus transaction, 0 to 8. */
  waitStates: number;
  /** Carry-select instead of ripple-carry adders. Changing it rebuilds the CPU circuit. */
  fastAdder: boolean;
  /** Caches with 729 entries in each bank, which keep the upper RAM too; false: 243, for the RAM only. */
  largeCache: boolean;
  /** A page guard with 81 entries in memory cells. Left out: 27 in flip-flops. */
  largeGuard?: boolean;
  /** The math chip U25 is in its socket. Missing: it is. */
  mathChip?: boolean;
  /** Video controller and memory chips made of gates. Programs notice no difference. Left out: the quick parts. */
  everyGate?: boolean;
  /** The page guard. The kernel switches it on when it starts. Left out: stays as it is. */
  guard?: boolean | null;
}

export type BlockName = 'status' | 'screen' | 'cpu' | 'pipeline' | 'stats' | 'os' | 'trace' | 'caches' | 'devices';

export interface WatchItem {
  /** Chosen by the browser, 1 to 65535. Comes back as the block id. */
  id: number;
  /** Instance path in the design, '' for the whole board. */
  path: string;
  /** nets: every net of a module, or every port of another cell. fets: inside of a gate or flip-flop. activity: how busy each child is. */
  kind: 'nets' | 'fets' | 'activity';
}

export interface MemoryWindow {
  id: number;
  address: number;
  /** Trytes, at most 6561. */
  count: number;
}

export type ClientMessage =
  /** What this browser wants to receive. Replaces the earlier list. */
  | { t: 'subscribe'; blocks: BlockName[]; fps: number }
  | { t: 'watch'; items: WatchItem[] }
  | { t: 'memory'; windows: MemoryWindow[] }
  | { t: 'run' }
  | { t: 'pause' }
  | { t: 'step'; unit: StepUnit; count?: number }
  | { t: 'runTo'; address: number }
  | { t: 'reset' }
  | { t: 'power'; on: boolean }
  /** 0 means as fast as possible. */
  | { t: 'clock'; hz: number }
  /** How often the clock chip U23 takes over the time of the real computer. */
  | { t: 'clockSync'; mode: ClockSync }
  /** Once, now. Without a meaning while it does so every second. */
  | { t: 'syncNow' }
  | { t: 'engine'; mode: EngineMode }
  | { t: 'features'; features: Features }
  /** code: key code of docs/spec/02-machine.md; char: code point or 0. */
  | { t: 'key'; code: number; char: number; down: boolean; shift: boolean; ctrl: boolean; alt: boolean }
  /** Types text as fast as the running program reads it. */
  | { t: 'text'; text: string }
  /** What the outside world puts on the header J10: 18 pins (A0 to A8, B0 to B8), then IN of the counters -1, 0, +1. null: nothing connected. With `first` the levels begin at that contact, and the others stay as they are.
      held: these wires come off when this browser leaves. */
  | { t: 'pins'; levels: (Trit | null)[]; first?: number; held?: boolean }
  /** px and py count in the pixels of the picture on show: 648 by 486 in fine graphics, otherwise 243 by 162. */
  | { t: 'mouse'; col: number; row: number; px: number; py: number; buttons: number; wheel: number }
  | { t: 'setRegister'; name: string; value: number }
  | { t: 'setMemory'; address: number; values: number[] }
  /** Records registers and memory changes so that stepping back works. Slower. */
  | { t: 'record'; on: boolean };

// ---------------------------------------------------------------------------------------------------------------------
// Server to browser
// ---------------------------------------------------------------------------------------------------------------------

/**
 * Text messages are JSON events. Binary messages are frames: a consistent picture of the machine at one moment.
 *
 * Frame, little endian:
 *   0  4 bytes  'T' 'R' 'N' '1'
 *   4  uint32   number of blocks
 *   8  float64  clock cycle
 *  16  blocks
 * Block:
 *   0  uint8    type, see BLOCK_*
 *   1  uint8    0
 *   2  uint16   id (watch id, window id, cache number), otherwise 0
 *   4  uint32   payload length in bytes, without padding
 *   8  payload, then zero bytes up to a multiple of 8
 * A block is left out when nothing in it changed since it was last sent to this browser.
 */
export const BLOCK_STATUS = 1; // JSON Status
export const BLOCK_SCREEN = 2; // int16[], see SCREEN_HEADER
export const BLOCK_NETS = 3; // uint8 level per trit; module: nets in offset order; other cells: ports in order
export const BLOCK_FETS = 4; // uint8 level per node, then uint8 0 or 1 per device (1 = conducting)
export const BLOCK_ACTIVITY = 5; // float32 per child instance: share of its nets that changed, 0 to 1
export const BLOCK_MEMORY = 6; // int16 trytes
export const BLOCK_CPU = 7; // JSON CpuBlock
export const BLOCK_PIPELINE = 8; // JSON PipelineBlock
export const BLOCK_STATS = 9; // JSON StatsBlock
export const BLOCK_OS = 10; // JSON OsBlock
export const BLOCK_TRACE = 11; // JSON TraceBlock
export const BLOCK_DEVICES = 13; // JSON DevicesBlock
export const BLOCK_CACHE = 12; // id 0 instructions, 1 data; int16[3 banks][243 or, in the large caches, 729 entries][tag tryte, data tryte]

/**
 * Screen block, all int16: mode (0 text, 1 graphics, 2 fine graphics), cursor cell, cursor shape (-1, 0, 1), border colour, part, runs, 2 unused,
 * palette[27] for colours -13..13, 1 unused, then the picture:
 * text: 2000 cells of (character, attribute); graphics: 162 rows of 243 pixels; fine graphics: 486 rows of 216 trytes, three pixels each,
 * the lowest three trits are the leftmost pixel and name a colour -13..13 of the palette.
 * part 0: the whole picture. part 1 (fine graphics only): just the rows that differ from the last screen block this browser got, as `runs` pieces of
 * first row, number of rows, and 216 trytes for each of them. The first block after `subscribe` and after a change of the mode is whole.
 */
export const SCREEN_HEADER = 36;

export type StopKind = 'pause' | 'step' | 'breakpoint' | 'watchpoint' | 'halt' | 'poweroff' | 'trap';

export interface Status {
  powered: boolean;
  running: boolean;
  /** Why it stands still, or null while it runs. */
  stop: { kind: StopKind; text: string } | null;
  /** Requested clock, 0 = as fast as possible. */
  clockHz: number;
  /** Measured cycles per second. */
  actualHz: number;
  /** Measured instructions per second. */
  instructionsPerSecond: number;
  engine: EngineMode;
  /** What computed the most recent cycles. */
  engineNow: 'fast' | 'gates' | 'transistors' | 'mixed';
  /** Share of recent cycles that the circuits really computed, 0 to 1. */
  circuitShare: number;
  /** Clock phase on show: 0 is -, 1 is 0 rising, 2 is +, 3 is 0 falling. */
  phase: 0 | 1 | 2 | 3;
  /** Waiting in HLT for an interrupt. */
  halted: boolean;
  recording: boolean;
  features: Features;
  /** ahead: seconds by which a program has set the clock ahead of the real one. */
  clock: { sync: ClockSync; ahead: number };
  /** Changes when the circuit is rebuilt; cell definitions and layouts are cached per hash. */
  designHash: string;
  cycles: number;
  instructions: number;
  program: ProgramInfo | null;
  /** The program that has the machine to itself, without TernDOS, or null while TernDOS has it. */
  bare: BareProgramInfo | null;
  where: Where;
  /** Three voices, as a program has set them. */
  voices: VoiceInfo[];
}

export interface VoiceInfo {
  frequency: number;
  volume: number;
  /** -1 square, 0 triangle, 1 noise. */
  wave: Trit;
  /** -1 left, 0 both, 1 right. */
  side: Trit;
  /** 16 steps of the volume, the lowest trit first, + louder, - softer; the speed in the upper two trits. In the status as it was written, among the devices what is left. */
  envelope: number;
  /** Another number is another note, even if all the rest is the same. Only in the status. */
  note: number;
}

/** Where a bare program is when the computer is switched on: in RAM already, on a disk behind the boot sector, or in the ROM in place of the BIOS. */
export type BareStart = 'memory' | 'disk' | 'rom';

export interface BareProgramInfo {
  name: string;
  /** The path of its image in GET /api/images. */
  path: string;
  base: number;
  size: number;
  start: number;
  /** Where SP stands at the beginning. The stack grows downwards from here. */
  stack: number;
  /** Whether TernDOS was running or paused when it was put aside, and not switched off. */
  wasOn: boolean;
  from: BareStart;
}

export interface ProgramInfo {
  pid: number;
  name: string;
  path: string;
  console: number;
}

/** The present moment, described at every level. The depth rail shows it. */
export interface Where {
  address: number;
  /** Disassembly of the instruction. */
  text: string;
  /** Nearest symbol and the distance to it. */
  symbol: string | null;
  offset: number;
  file: string | null;
  line: number | null;
  /** Text of the source line. */
  source: string | null;
  /** Part of the CPU that does the main work of this instruction, as an instance path. */
  unit: string;
  /** For example "12 + 30 = 42". */
  unitText: string;
  /** What is on the bus, for example "reads word 5 at 81 from RAM". Empty when nothing is. */
  busText: string;
  /** Why nothing is on the bus, if there is a reason worth telling: "the data cache has the answer". */
  busNote: string;
  /** How far this instruction has come in the circuits. Empty when the circuits do not run; then the texts are about the instruction as a whole. */
  stage: '' | 'fetch' | 'decode' | 'execute' | 'memory' | 'writeback';
}

export const REGISTER_NAMES = ['A', 'B', 'C', 'D', 'E', 'X', 'Y', 'FP', 'SP'] as const;
export type RegisterName = (typeof REGISTER_NAMES)[number];

export interface CpuBlock {
  registers: Record<RegisterName, number>;
  pc: number;
  s: Trit;
  c: Trit;
  i: Trit;
  /** Who runs: - the kernel, 0 a trusted program, + an ordinary one. */
  mode: Trit;
  special: Record<'EPC' | 'EFL' | 'IVEC' | 'CFG' | 'CYC' | 'CAUSE' | 'SCR0' | 'SCR1', number>;
}

export type StageName = 'fetch' | 'decode' | 'execute' | 'memory' | 'writeback';

export interface PipelineBlock {
  /** False while only the fast engine runs: the stages are then unknown and history is empty. */
  live: boolean;
  stages: { name: StageName; valid: boolean; address: number; text: string; note: string }[];
  stall: string | null;
  forwards: { from: StageName; operand: 'A' | 'B'; register: string }[];
  prediction: { address: number; taken: boolean; correct: boolean | null } | null;
  /** The latest cycles, oldest first: the address in each stage, or null for an empty slot. */
  history: { cycle: number; slots: (number | null)[]; event: string | null }[];
  /** The latest answers of the caches, oldest first. cache: 0 instructions, 1 data. held: after a miss, the address that lay in the wanted place, null if it was empty. */
  cacheUses: { cycle: number; cache: 0 | 1; address: number; hit: boolean; held: number | null }[];
}

export interface Counters {
  cycles: number;
  instructions: number;
  branches: number;
  /** Of the conditional branches. Unconditional jumps are not in here. */
  branchesTaken: number;
  mispredicted: number;
  loadUseStalls: number;
  icacheHits: number;
  icacheMisses: number;
  dcacheHits: number;
  dcacheMisses: number;
  memoryReads: number;
  memoryWrites: number;
  interrupts: number;
  /** What the cycles were spent on, in the order of CAUSES in performance/model/causes.ts. Together they are `cycles`. */
  causes: number[];
}

export interface StatsBlock {
  /** Since reset. */
  total: Counters;
  /** Since the previous stats block. */
  recent: Counters;
  /** Share of each mnemonic among recent instructions, largest first. */
  mix: { name: string; share: number }[];
}

export interface OsBlock {
  /** False until the kernel has started or when its symbols are missing. */
  ready: boolean;
  uptimeMs: number;
  /** Processes, and the threads that they have started. A thread has a number of the same kind. */
  processes: {
    pid: number;
    parent: number;
    name: string;
    state: 'ready' | 'running' | 'sleeping' | 'waiting' | 'ended';
    /** What it waits for, in words. */
    waitingFor: string | null;
    console: number;
    base: number;
    size: number;
    /** Of this thread alone. */
    ticks: number;
    /** For a thread that a program has started: the pid of the program. null for the program itself, which is its main thread. */
    program: number | null;
  }[];
  locks: { name: string; owner: number | null; waiters: number[]; acquired: number; contended: number }[];
  memory: { total: number; free: number; blocks: { address: number; size: number; owner: number | null }[] };
  consoles: { index: number; foreground: number | null; visible: boolean }[];
  /** Threads that will never go on: each waits for the next one, and the last for the first. */
  deadlocks: number[][];
  /** Programs of which all threads wait for something that only another of them could do, without such a ring. */
  standstills: number[];
  /** Mutexes with a name, which programs share. owner: a thread, -1 when it has ended and the mutex stays locked, null when free. */
  mutexes: { name: string; owner: number | null; waiters: number[]; opened: number; stays: boolean }[];
}

/**
 * What the chips with registers hold at this moment, read without disturbing them: a look never takes a key out of the queue or clears a flag.
 * It belongs to the same cycle as the nets of the frame it comes with. Values are what a program would read at the port of that name.
 */
export interface DevicesBlock {
  /** pending and enable: trit i is + for line i, 0 to 8 of U9 and 9 to 17 of U24. current: the winning line, or -1. */
  interrupts: { pending: number; enable: number; current: number };
  timer: { count: number; reload: number; running: boolean };
  /** Counters -1, 0, +1, in this order. */
  counters: {
    channel: number;
    ended: number;
    list: { count: number; reload: number; compare: number; mode: number; out: Trit; in: Trit }[];
  };
  /** Banks A and B, nine trits each, pin 0 lowest. levels: what is on the pins now. outside: what the browser put there, in the order of the message 'pins': 18 pins, then IN of the counters; null for nothing. */
  pins: { banks: { levels: number; latch: number; direction: number; changed: number; enable: number }[]; outside: (Trit | null)[] };
  /** The block mover U19. status: + busy, 0 ready, - refused. left: trytes of the present row still to be moved. hasBus: the processor has lent it the bus.
      fill: the other side is value and not a second block. looks: 0 writes, + looks for the first equal tryte, - for the first other one.
      found: 1 to 3 when it was there, so many trytes before source and destination. */
  blockMover: {
    status: Trit;
    source: number;
    destination: number;
    count: number;
    rows: number;
    value: number;
    sourceStep: number;
    destinationStep: number;
    left: number;
    fill: boolean;
    down: boolean;
    hasBus: boolean;
    looks: Trit;
    found: number;
  };
  /** The math chip U25, null while its socket is empty. order: 1 add, -1 subtract, 2 compare, 3 multiply, -3 divide, 4 whole to float, -4 float to whole, -2 the same rounded.
      status: above 0 busy, below 0 finished. */
  math: { a: number; b: number; result: number; order: number; status: number } | null;
  /** next: the event word the next read of DATA takes out, 0 for none. */
  keyboard: { waiting: number; next: number; modifiers: number };
  /** wheel and events: since a program read them last. */
  mouse: { column: number; row: number; x: number; y: number; buttons: number; wheel: number; events: number };
  video: {
    mode: 0 | 1 | 2;
    start: number;
    cursor: number;
    shape: Trit;
    border: number;
    paletteIndex: number;
    /** 27 colours of nine trits for -13 to 13. */
    palette: number[];
    /** Where the beam is at the start of this cycle. line 0 to 524, the first 486 are seen; along: 0 to 1, the first 0.8 is seen. */
    beam: { line: number; along: number; red: number; green: number; blue: number; sync: Trit };
  };
  disk: { status: number; sector: number; address: number; count: number; command: number; trytesLeft: number; totalSectors: number };
  /** The request that ran last, in words, and its answer. */
  host: { requestAddress: number; lastOperation: string | null; lastResult: number };
  /** Read at the cycle on show. The real clock goes on while the machine stands still. */
  /** U23. time and alarm: "2026-12-25 08:09:10", as the registers have them; alarm is null while it is not armed. */
  clock: { milliseconds: number; time: string; alarm: string | null; held: boolean; rang: boolean };
  /** Voices -1, 0, +1, in this order. voice: the one that the ports talk to. */
  sound: { voice: Trit; voices: VoiceInfo[] };
  /** random: the number handed out last. power: 0 nothing, 1 off, 2 reset was asked for. */
  system: { postCode: number; random: number; power: number; clockKilohertz: number };
  serial: { waiting: number; rate: number; control: number };
  /** length: of the frame to send. lengths: trytes of the received frames in the places -1, 0, +1; 0 for a free place. */
  network: { station: number; waiting: number; sending: boolean; length: number; lengths: number[] };
  /** Behind the sockets J9 and J7: characters or frames from outside that wait for the wire, and how many went over it. */
  serialCable: { waiting: number; sent: number; received: number };
  networkCable: { waiting: number; sent: number; received: number };
}

export interface TraceBlock {
  /**
   * The most recent instructions, oldest first, at most 200. Sampled when the machine runs faster than the frames.
   * changes: for example "A 41 to 42, [810] 0 to 42, sign 0 to +".
   */
  entries: { id: number; address: number; text: string; line: number | null; changes: string }[];
  /** Addresses executed since the last frame with their counts, for heat marks beside the code. */
  heat: { address: number; count: number }[];
  /** The newest entry in detail. The others are asked for one by one: GET /api/trace/{id} -> Executed, 404 when it is too long ago. */
  last: Executed | null;
}

export type PlaceKind = 'register' | 'flag' | 'special' | 'memory' | 'port' | 'pc' | 'guard';

/** Something an instruction reads or may write. value: null where nobody can know it, for example what a port will answer. */
export interface PlaceValue {
  kind: PlaceKind;
  /** For example "A", "sign", "word at 810 (total)". */
  name: string;
  value: number | null;
  /** Of memory and ports. */
  address: number | null;
  trits: number;
}

/** Something an instruction wrote, also where the new value is the old one. before: null where the old value is not known. */
export interface Change {
  kind: PlaceKind;
  name: string;
  before: number | null;
  after: number | null;
  address: number | null;
  trits: number;
}

/** GET /api/explain?address=5000: the instruction there in plain words, with the values it would read now. */
export interface Explained {
  address: number;
  text: string;
  /** Nearest symbol, such as "main+14". */
  place: string | null;
  trytes: number[];
  sentence: string;
  /** What happens to the flags, and what they mean afterwards. */
  flags: string;
  /** How it is stored, for those who want to know. */
  form: string;
  note: string | null;
  reads: PlaceValue[];
  writes: PlaceValue[];
}

export interface Executed {
  id: number;
  /** How many instructions had run when it was done; `Status.instructions` has the same count for now. */
  instructions: number;
  /** The values it read are those from before it ran. */
  instruction: Explained;
  changes: Change[];
  /** Why the instruction was refused and trapped instead. */
  fault: string | null;
}

export type ServerEvent =
  /** viewer: this browser is on another computer of the local network. It may watch; the server ignores its orders. */
  | { t: 'hello'; version: number; designHash: string; share: string; build: string; viewer: boolean }
  | { t: 'debugText'; text: string }
  /** A program was loaded, ended or became current. */
  | { t: 'program'; kind: 'loaded' | 'ended' | 'current'; program: ProgramInfo }
  | { t: 'breakpoints'; items: Breakpoint[] }
  | { t: 'filesChanged'; path: string }
  | { t: 'notice'; level: 'info' | 'warning' | 'error'; text: string };

// ---------------------------------------------------------------------------------------------------------------------
// REST, all under /api, JSON. Errors: { error: string } with a 4xx or 5xx status.
// ---------------------------------------------------------------------------------------------------------------------

export type NetRole = 'data' | 'address' | 'control' | 'clock' | 'flag' | 'power';

export type CellKind = 'gate' | 'flop' | 'tristate' | 'const' | 'macro' | 'passive' | 'module';

/** What has transistors to look at: gates, flip-flops, drivers, and the memory cell. */
export const isSwitching = ({ kind, totals }: Pick<CellDto, 'kind' | 'totals'>): boolean =>
  kind === 'gate' || kind === 'flop' || kind === 'tristate' || (kind === 'macro' && totals.transistors > 0);

/** Some neighbouring trits of a net: [net id, offset, width]. */
export type NetSlice = [number, number, number];

export interface PortDto {
  name: string;
  direction: 'in' | 'out' | 'inout';
  width: number;
  role: NetRole;
  binary: boolean;
  /** What the pin is for, in one or two sentences. Missing where nobody has written it down. */
  doc?: string;
}

/** GET /api/cells?names=a,b,c -> CellDto[]. Immutable for a given design hash. */
export interface CellDto {
  name: string;
  title: string;
  summary: string;
  /** Markdown. */
  doc: string;
  kind: CellKind;
  ports: PortDto[];
  totals: { gates: number; flops: number; transistors: number };
  /** Modules only. */
  nets?: { id: number; name: string; width: number; role: NetRole; binary: boolean; offset: number }[];
  portNets?: Record<string, number>;
  instances?: InstanceDto[];
  aliases?: { target: NetSlice[]; source: NetSlice[] }[];
  vectorOf?: string;
  /** Gates only: drawing symbol, input names, output level for each input combination (first input counts fastest). */
  symbol?: string;
  inputs?: string[];
  table?: number[];
  /** Constants. */
  value?: number;
  /** Passive parts: resistor, capacitor, electrolytic, crystal, led, switch, connector, regulator. */
  part?: string;
  partValue?: string;
}

export interface InstanceDto {
  name: string;
  cell: string;
  title: string;
  kind: CellKind;
  connections: Record<string, NetSlice[]>;
}

/** GET /api/design */
export interface DesignDto {
  hash: string;
  /** Cell name of the board. */
  top: string;
  /** Instance path of the CPU, for example "u1". */
  cpu: string;
  gates: number;
  flops: number;
  nets: number;
  transistors: number;
  depth: number;
  /** From the static timing analysis. */
  maxHz: number;
  criticalPath: string[];
  /** Highest clock each circuit engine keeps up with on this computer. */
  gateHz: number;
  transistorHz: number;
}

/** GET /api/cells/{name}/transistors: the inside of a gate or flip-flop with a ready-made drawing. */
export interface TransistorDto {
  cell: string;
  width: number;
  height: number;
  nodes: { id: number; name: string; kind: 'rail' | 'input' | 'output' | 'internal'; level: number | null; meaning: string }[];
  devices: {
    id: number;
    name: string;
    type: 'n' | 'p';
    threshold: 'low' | 'high';
    group: string;
    gate: number;
    drain: number;
    source: number;
    /** Middle of the channel in grid units. The channel ends are 2 units away along it, the gate 3 units across. */
    x: number;
    y: number;
    /** Gate on the right instead of the left, or below instead of above when rotated. */
    mirrored: boolean;
    /** Drawn lying down, channel horizontal and gate above, as in a transmission gate. */
    rotated: boolean;
  }[];
  /** Polylines [x, y, x, y, ...] per node, and the places where wires join. */
  wires: { node: number; points: number[] }[];
  dots: { node: number; x: number; y: number }[];
  pins: { node: number; name: string; x: number; y: number; side: 'left' | 'right' | 'top' | 'bottom' }[];
  /** side: where the text lies seen from the anchor; above and below are centred. */
  labels: { text: string; x: number; y: number; node: number; side: 'left' | 'right' | 'above' | 'below' }[];
  /** Areas of devices that belong together. */
  blocks: { text: string; x1: number; y1: number; x2: number; y2: number }[];
  /** Every settled input combination of a gate, first input fastest: node levels and conducting devices. Empty for flip-flops. */
  states: { levels: number[]; on: number[] }[];
}

/** GET /api/find?q=adder -> at most 50 */
export interface FindResult {
  path: string;
  cell: string;
  title: string;
  kind: CellKind;
}

/** GET /api/disassembly?address=0&before=20&count=80 */
export interface CodeLine {
  address: number;
  trytes: number[];
  text: string;
  /** Symbol that starts here. */
  label: string | null;
  file: string | null;
  line: number | null;
  /** Target address of a jump or call. */
  target: number | null;
}

/** GET /api/images: programs whose symbols are known (ROM, kernel, running and recent programs). */
/** What a tryte or a word of a program's data means. The packings of text follow by name. */
export type DataKind = 'tryte' | 'char' | 'trit' | 'word' | 'pointer' | 'float' | 'tcd' | 'self' | Packing;

/** What stands in memory from this address on: the groups in order, and all of them so many times. */
export interface DataDto {
  /** Null for data without a name, such as the text of a message. */
  name: string | null;
  address: number;
  repeat: number;
  groups: { kind: DataKind; count: number }[];
}

export interface ImageDto {
  id: string;
  name: string;
  path: string;
  pid: number | null;
  base: number;
  size: number;
  files: string[];
  functions: { name: string; address: number }[];
  /** The types of the program's data. What is not here is nothing but trytes. */
  data: DataDto[];
}

/** GET /api/source?image=id&file=name */
export interface SourceDto {
  file: string;
  text: string;
  /** Addresses that belong to each line that has code. */
  lines: { line: number; addresses: number[] }[];
}

/** GET /api/stack */
export interface StackFrame {
  function: string;
  address: number;
  file: string | null;
  line: number | null;
  framePointer: number;
  arguments: number[];
  /** Null when the program says nothing about this function, and for calls far down. */
  variables: Variable[] | null;
}

/** A variable, or a part of one, and what is known about it at this moment. */
export interface Variable {
  /** The program that knows the type. */
  image: string;
  name: string;
  /** As in C: int, char *, struct node[3]. */
  type: string;
  /** The type for the page: i, c, t, f, *T, [N]T, #1. See docs/toolchain/file-formats.md. */
  code: string;
  role: 'parameter' | 'local' | 'static' | 'global' | 'part';
  /** unset: no value yet; nowhere: not in memory or a register at this point; lost: a called function has used its register. */
  state: 'known' | 'unset' | 'nowhere' | 'lost';
  /** For everything but structs and arrays. A float is the word it is stored in. */
  value: number | null;
  address: number | null;
  /** The register that holds it, in the function that runs now. */
  register: string | null;
  /** How many parts GET /api/variable has: elements, members, or what a pointer points to. */
  parts: number;
  /** The characters of a text up to the 0 at its end. */
  text: number[] | null;
  isCut: boolean;
  /** What a pointer points to, if that has a name. */
  target: string | null;
  /** For structs and arrays: becomes another number when anything inside changes. Null for very large ones. */
  contents: number | null;
}

/** GET /api/variable?image=id&type=code&address=n&from=n&count=n; the address of a pointer is its value */
export interface Parts {
  items: Variable[];
  total: number;
}

/** GET /api/breakpoints, PUT /api/breakpoints with the full list -> the list with ids */
export interface Breakpoint {
  id: number;
  enabled: boolean;
  kind: 'code' | 'read' | 'write' | 'change' | 'port';
  address: number;
  length: number;
  /** For example "A > 5 && [counter] == 3". */
  condition: string;
  /** Set when it was placed on a source line. */
  file: string | null;
  line: number | null;
  hits: number;
  error: string | null;
}

/**
 * GET /api/evaluate?expression=... -> value of an expression: registers, symbols, [memory], arithmetic. A name is an address, as in the
 * condition of a breakpoint. With &watch=true a name is the variable, and p->x, v[i] and *p work; with &image=id&file=name&line=n too,
 * it is the variable that this line of C means.
 */
export interface EvaluateResult {
  value: number | null;
  error: string | null;
  /** Set when a watch names one place in the program and not a sum. */
  variable: Variable | null;
}

/** GET /api/files?path=H:\ ; GET, PUT, DELETE /api/file?path=... ; POST /api/folder?path=... ; C: is read-only while the machine is on */
export interface FileEntry {
  name: string;
  path: string;
  directory: boolean;
  size: number;
  modified: string;
  readOnly: boolean;
}

/**
 * GET /api/file?path=... With &download=1 the answer is the bare file instead of this JSON. PUT takes { text } or { base64 },
 * or the bare bytes with another content type, at most 4 MB. PUT, DELETE and POST /api/folder answer 204 without a body.
 */
export interface FileContent {
  path: string;
  size: number;
  /** Null when the file is not text. */
  text: string | null;
  base64: string | null;
  /** `trytes` are two bytes each; `trits` is a .TRB file. */
  form: FileForm | 'trytes';
}

/** How the bytes of a file cross the border. Without a form its name decides. */
export type FileForm = 'text' | 'bytes' | 'trits';

/**
 * POST /api/bare: puts a program into an otherwise empty machine and stands before its first instruction. TernDOS is kept as it is.
 * Name says what the content is: .EXE a translated program, anything else assembly, or numbers when the text begins with one.
 * Address and start default to 1000 and _start. The message 'reset' starts the same program again. POST /api/bare/leave goes back
 * to TernDOS and answers 204. GET /api/bare/samples answers BareSample[].
 */
export interface BareRequest {
  name?: string;
  /** One of the three: a file on drive C or H, a text, or bytes. */
  path?: string;
  text?: string;
  base64?: string;
  address?: string;
  /** A label or a number. */
  start?: string;
  /** 'memory' when it is missing. */
  from?: BareStart;
}

/** Without success nothing has changed. */
export interface BareResult {
  success: boolean;
  diagnostics: { file: string; line: number; message: string; isError: boolean }[];
  program: BareProgramInfo | null;
}

/**
 * GET /api/strings?from=&count=&packing=&min=: texts with an end, lowest address first, at most 500. Without packing all are tried.
 * packing is a name of docs/spec/09-packed-text.md, or "self" for a text that names its own.
 */
export interface FoundStrings {
  strings: { address: number; length: number; packing: Packing | 'self'; text: string; symbol: string | null }[];
  total: number;
  /** Trytes that were looked at. */
  searched: number;
}

export interface BareSample {
  name: string;
  title: string;
  text: string;
}

/** POST /api/compile { language: 'c' | 'asm', name, source, optimize } */
export interface CompileResult {
  success: boolean;
  diagnostics: { file: string; line: number; message: string; isError: boolean }[];
  /** Generated assembly for C. */
  assembly: string;
  /** Final code with addresses, for showing C, assembly and trytes side by side. */
  listing: CodeLine[];
  size: number;
  /** Where the program was saved when { save: true }, for example "H:\HELLO.EXE". */
  savedAs: string | null;
}

/**
 * GET /api/snapshots, POST /api/snapshots { name }, PUT /api/snapshots/{id} { name }, DELETE /api/snapshots/{id}.
 * POST /api/snapshots/{id}/load { keep?, run? }: keep saves the present moment under that name first and answers with it; run says whether
 * the machine runs afterwards.
 */
export interface SnapshotDto {
  id: number;
  name: string;
  created: string;
  size: number;
  /** The text screen at that moment. */
  preview: string;
  /** Saved by loading another one. The next automatic one replaces it, unless it gets a name. */
  automatic: boolean;
}

/** POST /api/bench { program, features: Features[] }: the same program under different settings, for the comparison view. */
export interface BenchResult {
  program: string;
  features: Features;
  counters: Counters;
}

/**
 * GET and PUT /api/settings/{key}: any JSON value. GET and PUT /api/progress: { [lessonId]: LessonProgress }.
 * GET and PUT /api/lab: saved circuits. POST /api/diagnostics: only after consent, see 06-web.md.
 */
export interface LessonProgress {
  step: number;
  done: boolean;
  updated: string;
}

/** POST /api/capture: how chosen wires change over some clock cycles. Computed on a copy of the machine, which itself goes on undisturbed. */
export interface CaptureRequest {
  /** At most 32. */
  signals: CaptureSignal[];
  /** 9 to 729, including those before the event. */
  cycles: number;
  /** Cycles before the event to keep, 0 to 81. There may be fewer when the event comes at once. */
  before?: number;
  trigger?: CaptureTrigger;
}

export interface CaptureSignal {
  /** Instance path, '' for the board. */
  path: string;
  /** A port of that part or a net inside it. */
  port: string;
}

/** What to wait for, at most 2 seconds. */
export type CaptureTrigger =
  | { kind: 'now' }
  /** The signal gets this value, having had another one. */
  | { kind: 'value'; path: string; port: string; value: number }
  | { kind: 'change'; path: string; port: string }
  /** The instruction at this address gets to Execute. A number, a symbol, or both: "main + 4". */
  | { kind: 'address'; address: string }
  | { kind: 'interrupt' }
  | { kind: 'wrongGuess' }
  | { kind: 'cacheMiss' };

/** The answer when the event did not come. */
export interface CaptureMissed {
  missed: string;
}

export interface Capture {
  /** Clock cycles from the reset to the start of the capture. */
  firstCycle: number;
  /** Fewer than asked when the program resets the machine or needs a file of the real computer, which a copy must not touch. */
  cycles: number;
  /** Cycle of the event, counted from the start of the capture. */
  event: number;
  eventText: string;
  /** The machine stood still, and this is what it will do next. */
  ahead: boolean;
  note: string;
  /** 0: no limit. */
  clockHz: number;
  designHash: string;
  signals: CapturedSignal[];
  instructions: { address: number; text: string }[];
  /** For fetch, decode, execute, memory and writeback, for each cycle: index in instructions, or -1 for an empty stage. */
  stages: number[][];
  /** For each cycle: index of the instruction that leaves the pipeline at its end, or -1. */
  retired: number[];
  events: { cycle: number; kind: 'interrupt' | 'trap' | 'wrongGuess' | 'cacheMiss'; text: string }[];
}

export interface CapturedSignal {
  path: string;
  port: string;
  /** Title of the part. */
  title: string;
  width: number;
  role: string;
  /** Only uses - and +. */
  binary: boolean;
  /** Every combination that occurred, highest trit first: - 0 + ~ (floating) ! (conflict). */
  values: string[];
  /**
   * Pairs: time in quarters of a cycle since the start, index in values. The first pair is at 0. A cycle begins where the clock rises, so
   * its quarters have the clock levels + 0 - 0. Only clock wires change within a cycle.
   */
  changes: number[];
}
