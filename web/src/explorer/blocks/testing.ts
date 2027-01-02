import type { CellDto, DevicesBlock, PortDto } from '../../net/protocol';
import { build, levelsOf, placesOf, Reader } from './build';
import type { Outline } from '../layout/types';
import { digits } from './digits';
import type { Diagram } from './types';

/** Helpers for the tests of the diagrams: a part with pins and any levels on them. */

/** "ROW 12, SELECT 1, Q 9 out" */
export function partOf(name: string, pins: string): CellDto {
  const ports = pins.split(', ').map((text): PortDto => {
    const [port, width, direction = 'in'] = text.split(' ') as [string, string, PortDto['direction']?];
    return { name: port, width: Number(width), direction, role: 'data', binary: false };
  });
  return { name, title: name, summary: '', doc: '', kind: 'macro', ports, totals: { gates: 0, flops: 0, transistors: 0 } };
}

export type Levels = Record<string, number | null>;

/** @param values The number on each pin; null when nobody drives it. */
export function pinsOf(cell: CellDto, values: Levels): Reader {
  const sent = cell.nets ?? cell.ports;
  const places = placesOf(sent);
  const total = sent.reduce((sum, net) => sum + net.width, 0);
  const levels = new Uint8Array(total).fill(3);
  for (const [name, value] of Object.entries(values)) {
    const place = places.get(name)!;
    if (value !== null) {
      levels.set(digits(value, place.width), place.offset);
    }
  }
  return new Reader(places, levels);
}

/** The levels of all wires of the diagram, readable by name. */
export function wiresOf<F>(diagram: Diagram<F>, cell: CellDto, pins: Reader, facts: F): Reader {
  const drawn = build(diagram as Diagram, cell);
  return new Reader(placesOf(drawn.cell.nets!), levelsOf(diagram, drawn.cell, pins, facts));
}

/** The same numbers in every run. */
export function dice(seed = 1): (low: number, high: number) => number {
  let state = seed;
  return (low, high) => {
    state = (state * 48271) % 2147483647;
    return low + (state % (high - low + 1));
  };
}

/** A part inside a chip. Title and roles decide the shape of its box, which the drawing has to fit. */
function memory(name: string, title: string, inputs: string, outputs: string): CellDto {
  const list = (text: string, direction: PortDto['direction']): PortDto[] =>
    text.split(', ').map((port): PortDto => {
      const [pin, width, role] = port.split(' ') as [string, string, PortDto['role']];
      return { name: pin, width: Number(width), role, direction, binary: false };
    });
  return { ...partOf(name, 'X 1'), title, ports: [...list(inputs, 'in'), ...list(outputs, 'out')] };
}

/** The parts that have a diagram, with the pins that they have in src/TernarySim.Hardware. */
export const PARTS: Readonly<Record<string, CellDto>> = Object.fromEntries(
  [
    partOf('RamBank', 'ROW 12, SELECT 1, READ 1, WRITE 1, D 9, Q 9 out'),
    partOf('UpperRamBank', 'ROW 13, SELECT 1, READ 1, WRITE 1, D 9, Q 9 out'),
    partOf('Rom', 'ROW0 8, ROW1 8, ROW2 8, SELECT 3, READ 1, Q0 9 out, Q1 9 out, Q2 9 out'),
    memory('CacheSram', 'Cache memory bank', 'INDEX 6 address, DATA_IN 9 data, TAG_IN 9 address, WRITE 1 control, CLEAR 1 control, LOOK 6 address, DROP 1 control', 'DATA 9 data, TAG 9 address'),
    memory('CacheSramSmall', 'Cache memory bank', 'INDEX 5 address, DATA_IN 9 data, TAG_IN 9 address, WRITE 1 control, CLEAR 1 control, LOOK 5 address, DROP 1 control', 'DATA 9 data, TAG 9 address'),
    memory('CacheTagCopySmall', 'Second copy of the tags', 'INDEX 5 address, TAG_IN 9 address, WRITE 1 control, CLEAR 1 control, LOOK 5 address, DROP 1 control', 'TAG 9 address'),
    memory('CacheTagCopy', 'Second copy of the tags', 'INDEX 6 address, TAG_IN 9 address, WRITE 1 control, CLEAR 1 control, LOOK 6 address, DROP 1 control', 'TAG 9 address'),
    memory(
      'NetworkMemory',
      'Frame memory',
      'ROW 5 address, WRITE 1 control, D 27 data, SENT 6 address, PUT 1 control, KEEP 1 control, FILL 1 address, GOT 6 address, TRYTE 9 data, TAKE 1 address',
      'Q 27 data, OUTGOING 9 data, WAITING 6 data',
    ),
    partOf('SerialSocket', 'TX 1, RATE 9, RX 1 out, SENSE 1 out'),
    partOf('NetworkSocket', 'TX 1, TX_ON 1, RX 1 out, RX_ON 1 out, STATION 3 out'),
    partOf(
      'VideoController',
      'ROW0 10, ROW1 10, ROW2 10, BANK_SELECT 3, READ 1, WRITE 1, BANK_D 27, Q0 9 out, Q1 9 out, Q2 9 out, SELECT 1, REG 2, RW 1, READY 1, D 18 inout, RED 3 out, GREEN 3 out, BLUE 3 out, SYNC 1 out',
    ),
    circuit(
      partOf(
        'DiskController',
        'RST 1, REG 2, SELECT 1, READY 1, HOLD_IN 1, HLDA_IN 1, LENT 1, RW 1 inout, D 27 inout, HALTED 1, A 18 out, SIZE 1 out, HOLD_OUT 1 out, HLDA_OUT 1 out, IRQ 1 out, DROP 1 out, ACTIVE 1 out, CLK 1',
      ),
      [],
    ),
    memory('DiskPlatter', 'Disk and sector buffer', 'SECTOR 18 address, LOAD 1 control, STORE 1 control, ROW 5 address, WRITE 1 control, D 27 data', 'Q 27 data, PRESENT 1 control, SIZE 18 data, FAILED 1 control'),
    circuit(partOf('InputController', 'RST 1, REG 2, SEL_KEYBOARD 1, SEL_MOUSE 1, RW 1, READY 1, D 18 inout, CLK 1, IRQ_KEYBOARD 1 out, IRQ_MOUSE 1 out'), []),
    memory(
      'KeysAndMouse',
      'Keyboard and mouse',
      'CLK 1 clock',
      'KEY 1 control, WORD 18 data, MODS 3 data, MOVED 1 control, PLACED 1 control, COLUMN 5 data, LINE 4 data, PX 7 data, PY 7 data, BUTTONS 3 data, WHEEL 9 data',
    ),
    memory('KeyMemory', 'Memory for 243 key events', 'FILL 5 address, WRITE 1 control, D 18 data, TAKE 5 address, READ 1 control', 'Q 18 data'),
    hostBridge(),
    memory('HostFolder', 'Shared folder', 'REQUEST 18 address, RUN 1 control', 'DONE 1 control'),
    memory('TimeReceiver', 'Time receiver', 'HOLD 1 control, TOUCHED 1 control, FOLLOW 1 control, TIME 14 data, DATE 18 data', 'LEADS 1 control, LOAD 1 control, HOST_TIME 14 data, HOST_DATE 18 data, MILLIS 18 data'),
    circuit(partOf('SystemPort', 'RST 1, REG 2, SEL_SOUND 1, SEL_SYSTEM 1, RW 1, READY 1, D 18 inout, LEFT 1 out, RIGHT 1 out, CLK 1'), []),
    memory(
      'SystemOutside',
      'Way to the real computer',
      'REG 2 address, D 18 data, WRITES_SOUND 1 control, WRITES_SYSTEM 1 control, RANDOM 1 control, SECRET 1 control, READY 1 control',
      'NUMBER 18 data, SPEED 18 data',
    ),
    memory('PinSwitches', 'Switches and lamps outside', 'SEEN 3 data', 'LEVEL_A 9 data, PLUGGED_A 9 control, LEVEL_B 9 data, PLUGGED_B 9 control, LEVEL_IN 3 data, PLUGGED_IN 3 control'),
    circuit(partOf('RamChip', 'ROW 12, SELECT 1, READ 1, WRITE 1, D 9, Q 9 out'), []),
    circuit(partOf('UpperRamChip', 'ROW 13, SELECT 1, READ 1, WRITE 1, D 9, Q 9 out'), []),
    circuit(partOf('RomChip', 'ROW0 8, ROW1 8, ROW2 8, SELECT 3, READ 1, Q0 9 out, Q1 9 out, Q2 9 out'), []),
    videoChip(),
    cellArray('RamArray', 'RAM cells', 'COLUMN0 9, COLUMN1 9, COLUMN2 9, LINE0 9, LINE1 9, LINE2 9', 'BITS 9 data, KEPT 1 data'),
    cellArray('UpperRamArray', 'Upper RAM cells', 'COLUMN0 9, COLUMN1 9, COLUMN2 9, LINE0 9, LINE1 9, LINE2 9, LINE3 3', 'BITS 9 data, KEPT 1 data'),
    cellArray('RomArray', 'ROM cells', 'COLUMN0 9, COLUMN1 9, LINE0 9, LINE1 9', 'BITS 9 data'),
    cellArray('VideoArray', 'Video memory cells', 'COLUMN0 9, COLUMN1 9, COLUMN2 3, LINE0 9, LINE1 9, LINE2 3', 'BITS 9 data, KEPT 1 data, BEAM_BITS 9 data', 'BEAM_COLUMN0 9, BEAM_COLUMN1 9, BEAM_COLUMN2 3, BEAM_LINE0 9, BEAM_LINE1 9, BEAM_LINE2 3'),
    memory('CharacterRom', 'Character memory', 'CHARACTER 9 address, ROW 3 address', 'DOTS 9 data'),
    memory('PaletteMemory', 'Palette memory', 'INDEX 3 address, WRITE 1 control, D 9 data, FRONT 3 address, BACK 3 address', 'Q 9 data, FRONT_COLOUR 9 data, BACK_COLOUR 9 data'),
    { ...partOf('PictureCount', 'COUNT 18 out'), title: 'Picture count' },
    registerFile(),
    interruptController(),
    mathChip(),
    pageGuard(),
  ].map((cell) => [cell.name, cell]),
);

/** A real circuit with the nets inside that its other view reads. */
function circuit(cell: CellDto, inner: string[]): CellDto {
  let offset = 0;
  const nets = [...cell.ports.map((port): [string, string] => [port.name, String(port.width)]), ...inner.map((net) => net.split(' ') as [string, string])].map(([name, width], id) => {
    const net = { id, name, width: Number(width), role: 'data' as const, binary: false, offset };
    offset += net.width;
    return net;
  });
  return { ...cell, kind: 'module', nets };
}

/** Cells behind groups of selecting wires, as MemoryGates.cs makes them. */
function cellArray(name: string, title: string, select: string, outputs: string, beam = ''): CellDto {
  const wires = (text: string): string => text.split(', ').map((port) => `${port} address`).join(', ');
  const cell = memory(name, title, `${wires(select)}, OPEN 1 control${outputs.includes('KEPT') ? ', STORE 1 control, D 9 data' : ''}${beam === '' ? '' : `, ${wires(beam)}`}`, outputs);
  return cell;
}

function videoChip(): CellDto {
  const cell = partOf(
    'VideoChip',
    'RST 1, ROW0 10, ROW1 10, ROW2 10, BANK_SELECT 3, READ 1, WRITE 1, BANK_D 27, SELECT 1, REG 2, RW 1, READY 1, D 18 inout, SLOT 3, Q0 9 out, Q1 9 out, Q2 9 out, RED 3 out, GREEN 3 out, BLUE 3 out, SYNC 1 out, CLK 1',
  );
  return circuit(cell, [
    'access.READS 1', 'access.WRITE_COLOUR 1', 'data_amplifier 18', 'registers.Q 18', 'registers.MODE 2', 'registers.START 18', 'registers.CURSOR 18', 'registers.SHAPE 1', 'registers.INDEX 3',
    'kind 1', 'beam.TEXT 7', 'beam.FINE 7', 'beam.BLOCK 6', 'beam.LINE 6', 'beam.GLYPH_ROW 3', 'address.ADDRESS 11', 'address.CELL 11', 'memory.PICTURE 27', 'fetched 27', 'characters 9', 'fetched_cursor 1',
    'style 9', 'window 27', 'window_place 3', 'dot.LEVEL 1', 'dot.FRONT 3', 'dot.BACK 3', 'dot.SEEN 1', 'dot.TRYTE 9', 'palette.FRONT_COLOUR 9', 'palette.BACK_COLOUR 9', 'mixer 9', 'black_outside 9',
  ]);
}

function registerFile(): CellDto {
  const cell = memory(
    'RegisterFile',
    'Register file',
    'RA1 2 address, RA2 2 address, WE1 1 control, WA1 2 address, WD1 18 data, WE2 1 control, WA2 2 address, WD2 18 data, RST 1 control, CLK 1 clock',
    'RD1 18 data, RD2 18 data',
  );
  return circuit(cell, ['decode1 9', 'decode2 9', ...['sp', 'fp', 'y', 'x', 'a', 'b', 'c', 'd', 'e'].map((name) => `${name} 18`)]);
}

function interruptController(): CellDto {
  const cell = partOf('InterruptController', 'RST 1, LINE 9, REG 2, SELECT 1, RW 1, READY 1, IRQ_IN 1, VEC_IN 4, SECOND 1, D 9 inout, IRQ 1 out, VEC 4 out, CLK 1');
  const lines = Array.from({ length: 9 }, (_, i) => [`line${i}.PENDING 1`, `line${i}.ENABLED 1`, `line${i}.ACTIVE 1`]).flat();
  return circuit(cell, ['access.READ0 1', 'access.WRITE0 1', 'access.READ1 1', 'access.WRITE1 1', 'access.READ2 1', ...lines, 'priority.LINE 2', 'vector.CURRENT 4']);
}

/** U25 with the nets that its other view reads. */
function mathChip(): CellDto {
  const cell = partOf('MathChip', 'POWER 1, RST 1, REG 2, SELECT 1, READY 1, RW 1, D 18 inout, DONE 1 out, CLK 1');
  const steps = ['SUMS', 'TURN_B', 'COMPARES', 'TIMES', 'OVER', 'WHOLE', 'CUTS', 'FROM', 'LOAD', 'BACK', 'PACK', 'DIVIDES', 'X_FROM', 'KEEP_Y', 'KEEP_ASIDE', 'NEXT_STEP'];
  return circuit(cell, [
    'busy 1', 'access.READS 1', 'access.WRITE_A 1', 'access.WRITE_B 1', 'access.START 1', 'a 18', 'b 18', ...steps.map((name) => `sequencer.${name} 1`), 'x_now 18', 'y_now 18', 'result_now 18',
    'number 18', 'leader.CHANGE 4', 'exponent.SUM 5', 'exponent.DISTANCE 3', 'counter.STEP 3', 'sum 18', 'distance 3', 'shifter 18', 'packer.SIGN 1', 'packer.RANGE 1', 'packer.BY_NOTHING 1', 'answer.STATE 1',
  ]);
}

function hostBridge(): CellDto {
  const cell = partOf('HostBridge', 'RST 1, REG 2, SELECT 1, RW 1, READY 1, D 18 inout, IRQ 1 out, FLUSH 1 out, CLK 1');
  return circuit(cell, ['data_amplifier 18', 'access.READ_REQUEST 1', 'access.WRITE_REQUEST 1', 'access.WRITE_COMMAND 1', 'request 18', 'folder 1']);
}

function pageGuard(): CellDto {
  const cell = memory(
    'PageGuard',
    'Page guard',
    'CHECK 1 control, CHECK_FETCH 1 control, ACCESS 1 control, PAGE 12 address, WRITE 1 control, NEW_RIGHT 1 control, NEW_PAGE 12 address, WRITE_FRAME 1 control, NEW_FRAME 12 address, RST 1 control, CLK 1 clock',
    'KNOWN 1 control, FRAME 12 address, REFUSED 1 control, REFUSED_ANY 1 control',
  );
  return circuit(cell, ['group_minus.Q 11', 'group_zero.Q 11', 'group_plus.Q 11', 'frames_minus 12', 'frames_zero 12', 'frames_plus 12', 'frame 12', 'NEXT 1']);
}

/** Where the planner puts the pins of the register file. */
export const REGISTER_OUTLINE: Outline = {
  w: 118.08,
  h: 121.6,
  pins: (
    [
      ['RA2', 'W', 0, 38.5, 2], ['WA1', 'W', 0, 51.5, 2], ['WA2', 'W', 0, 64.5, 2], ['WD2', 'W', 0, 77.5, 18], ['WD1', 'W', 0, 90.5, 18], ['RA1', 'W', 0, 103.5, 2],
      ['RD2', 'E', 118.08, 29.4, 18], ['RD1', 'E', 118.08, 112.5, 18], ['WE1', 'N', 49.6, 0, 1], ['WE2', 'N', 62.6, 0, 1], ['CLK', 'S', 14.2, 121.6, 1], ['RST', 'S', 41.7, 121.6, 1],
    ] as const
  ).map(([port, side, x, y, width]) => ({ port, side, x, y, width })),
};

/** Where the planner puts the pins of the page guard. */
export const GUARD_OUTLINE: Outline = {
  w: 176.61,
  h: 103.16,
  pins: (
    [
      ['NEW_PAGE', 'W', 0, 36.4, 12], ['PAGE', 'W', 0, 54.11, 12], ['NEW_FRAME', 'W', 0, 72.83, 12], ['REFUSED', 'E', 176.61, 9.14, 1], ['REFUSED_ANY', 'E', 176.61, 22.14, 1],
      ['KNOWN', 'E', 176.61, 35.14, 1], ['FRAME', 'E', 176.61, 94.06, 12], ['NEW_RIGHT', 'N', 74.18, 0, 1], ['WRITE', 'N', 87.18, 0, 1], ['ACCESS', 'N', 100.18, 0, 1],
      ['WRITE_FRAME', 'N', 113.18, 0, 1], ['CHECK_FETCH', 'N', 134.95, 0, 1], ['CHECK', 'N', 147.95, 0, 1], ['CLK', 'S', 21.19, 103.16, 1], ['RST', 'S', 34.19, 103.16, 1],
    ] as const
  ).map(([port, side, x, y, width]) => ({ port, side, x, y, width })),
};

/** A quiet machine. */
export const DEVICES: DevicesBlock = {
  interrupts: { pending: 0, enable: 0, current: -1 },
  timer: { count: 0, reload: 0, running: false },
  counters: { channel: 0, ended: 0, list: [] },
  pins: { banks: [], outside: [] },
  blockMover: { status: 0, source: 0, destination: 0, count: 0, rows: 1, value: 0, sourceStep: 0, destinationStep: 0, left: 0, fill: false, down: false, hasBus: false, looks: 0, found: 0 },
  math: { a: 0, b: 0, result: 0, order: 0, status: 0 },
  keyboard: { waiting: 0, next: 0, modifiers: 0 },
  mouse: { column: 10, row: 5, x: 30, y: 33, buttons: 0, wheel: 0, events: 0 },
  video: { mode: 0, start: 0, cursor: 0, shape: 0, border: -13, paletteIndex: 0, palette: Array.from({ length: 27 }, (_, i) => (i - 13) * 757), beam: { line: 0, along: 0, red: 0, green: 0, blue: 0, sync: 0 } },
  disk: { status: 0, sector: 0, address: 0, count: 0, command: 0, trytesLeft: 0, totalSectors: 19683 },
  host: { requestAddress: 0, lastOperation: null, lastResult: 0 },
  clock: { milliseconds: 1000, time: '2026-12-25 08:09:10', alarm: null, held: false, rang: false },
  sound: { voice: 0, voices: [-1, 0, 1].map((wave) => ({ frequency: 0, volume: 0, wave: wave as -1 | 0 | 1, side: 0 as const, envelope: 0, note: 0 })) },
  system: { postCode: 0, random: 0, power: 0, clockKilohertz: 5000 },
  serial: { waiting: 0, rate: 81, control: 0 },
  network: { station: 0, waiting: 0, sending: false, length: 0, lengths: [0, 0, 0] },
  serialCable: { waiting: 0, sent: 0, received: 0 },
  networkCable: { waiting: 0, sent: 0, received: 0 },
};
