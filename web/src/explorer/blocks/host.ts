import type { DevicesBlock } from '../../net/protocol';
import { rowsHigh } from './ports';
import { wordText } from './text';
import type { Diagram, Pins, Row } from './types';

const PORT = 63;
const NAMES = ['command', 'request'];

/** What the server tells of the last request. The chip itself keeps only the address. */
function lastRequest(devices: DevicesBlock | null): Row[] {
  const host = devices?.host;
  return [
    ['last request', host ? (host.lastOperation ?? 'none yet') : '?'],
    ['its result', host ? wordText(host.lastResult) : '?'],
  ];
}

export interface HostFacts {
  /** 0 for COMMAND, 1 for REQUEST, null while neither is meant. */
  register: number | null;
  reads: boolean;
  /** The address register takes the word on the bus at the next clock edge. */
  takes: boolean;
  /** A word is written to COMMAND, whichever. */
  ordered: boolean;
  /** That word is 1. */
  runs: boolean;
  request: number | null;
  rings: boolean;
  last: Row[];
}

/** Which net of the circuit each wire of the drawing is. */
const NETS = { reads: 'access.READ_REQUEST', takes: 'access.WRITE_REQUEST', ordered: 'access.WRITE_COMMAND', written: 'data_amplifier', request: 'request', done: 'folder' };

const registerOf = (pins: Pins): number | null => {
  const register = pins.value('REG');
  return pins.on('SELECT') && (register === 0 || register === 1) ? register : null;
};

/** A second view of U13. Its values are nets of the circuit, only the last request comes from the server. */
export const HOST: Diagram<HostFacts> = {
  cell: 'HostBridge',
  w: 900,
  h: 520,
  source: 'The same circuit as blocks. The values are levels of its real wires.',
  note: 'The request block lies in the main memory. The way to it is not drawn on the board.',
  ports: {
    D: ['N', 115], FLUSH: ['N', 240], REG: ['N', 390], RW: ['N', 424], READY: ['N', 458], SELECT: ['N', 492], CLK: ['N', 850], RST: ['N', 875],
    IRQ: ['S', 730],
  },
  nets: {
    reads: { width: 1, role: 'control', about: 'Plus while the processor reads REQUEST: the chip drives the data bus.' },
    takes: { width: 1, role: 'control', about: 'Plus in the last cycle of a write to REQUEST: the register takes the address at the next clock edge.' },
    ordered: { width: 1, role: 'control', about: 'Plus in the last cycle of a write to COMMAND, whatever the word is.' },
    written: { width: 18, about: 'The word from the bus. The register and the detector both see it all the time.' },
    request: { width: 18, role: 'address', about: 'Where in the main memory the request block lies.' },
    done: { width: 1, role: 'control', about: 'Plus in the same cycle as RUN. The flip-flop makes a pulse of it that comes one cycle later.' },
  },
  blocks: {
    bus_driver: {
      title: 'to and from the bus',
      about: 'Drives the data bus while REQUEST is read, and takes the word from the bus when a register is written.',
      at: [30, 60, 170, 48],
      pins: { BUS: ['N', 85], ENABLE: ['E', 24], WRITTEN: ['S', 30], ANSWER: ['S', 110] },
      both: ['BUS'],
    },
    port_decoder: {
      title: 'which register',
      about: 'Finds the register from the select line and the two trits of REG. A write counts only in the cycle in which READY is plus.',
      at: [360, 60, 230, rowsHigh(2) + 4],
      pins: { REG: ['N', 30], RW: ['N', 64], READY: ['N', 98], SELECT: ['N', 132], READS: ['W', 24], TAKES: ['S', 20], ORDERED: ['S', 140] },
    },
    address_register: {
      title: 'address of the request',
      about: 'Eighteen flip-flops hold the address that a program has written to REQUEST.',
      at: [270, 200, 200, rowsHigh(2)],
      pins: { TAKE: ['N', 110], CLK: ['N', 140], RST: ['N', 170], IN: ['W', 44], REQUEST: ['E', 20] },
    },
    order_detector: {
      title: 'is it the word 1?',
      about: 'Looks at all eighteen trits. Only a plus in the lowest and 0 in all others starts a request.',
      at: [270, 340, 200, rowsHigh(2)],
      pins: { WORD: ['W', 30], ORDERED: ['E', 20], RUN: ['E', 44] },
    },
    folder: {
      title: 'one folder on your computer',
      about: 'Reads the request from the main memory, does it in one folder of your computer and writes the answer back. This part is not made of gates.',
      at: [590, 200, 230, rowsHigh(2)],
      pins: { REQUEST: ['W', 20], RUN: ['W', 46], DONE: ['S', 140] },
    },
    interrupt_pulse: {
      title: 'one cycle later',
      about: 'A flip-flop. It lifts the interrupt line for exactly one cycle after a request has run.',
      at: [590, 350, 230, rowsHigh(1)],
      pins: { DONE: ['N', 140], CLK: ['E', 14], RST: ['E', 34], IRQ: ['S', 140] },
    },
  },
  wires: [
    ['D', 'D', 'bus_driver.BUS'],
    ['REG', 'REG', 'port_decoder.REG'],
    ['RW', 'RW', 'port_decoder.RW'],
    ['READY', 'READY', 'port_decoder.READY'],
    ['SELECT', 'SELECT', 'port_decoder.SELECT'],
    ['reads', 'port_decoder.READS', 'bus_driver.ENABLE'],
    ['takes', 'port_decoder.TAKES', 'address_register.TAKE'],
    ['ordered', 'port_decoder.ORDERED', 'order_detector.ORDERED'],
    ['written', 'bus_driver.WRITTEN', 'order_detector.WORD'],
    ['written', [60, 244], 'address_register.IN'],
    ['request', 'address_register.REQUEST', 'folder.REQUEST'],
    ['request', [485, 220], 300, 'bus_driver.ANSWER'],
    ['FLUSH', 'order_detector.RUN', 550, 'folder.RUN'],
    ['FLUSH', [550, 384], 440, 240, 'FLUSH'],
    ['done', 'folder.DONE', 'interrupt_pulse.DONE'],
    ['IRQ', 'interrupt_pulse.IRQ', 'IRQ'],
    ['CLK', 'CLK', 'interrupt_pulse.CLK'],
    ['CLK', [850, 150], 410, 'address_register.CLK'],
    ['RST', 'RST', 'interrupt_pulse.RST'],
    ['RST', [875, 170], 440, 'address_register.RST'],
  ],
  derive: (pins, devices) => ({
    register: registerOf(pins),
    reads: pins.on('access.READ_REQUEST'),
    takes: pins.on('access.WRITE_REQUEST'),
    ordered: pins.on('access.WRITE_COMMAND'),
    runs: pins.on('FLUSH'),
    request: pins.value('request'),
    rings: pins.on('IRQ'),
    last: lastRequest(devices),
  }),
  drive(_facts, wires, pins) {
    for (const [wire, net] of Object.entries(NETS)) {
      wires.value(wire, pins.value(net));
    }
  },
  faces: ({ register, reads, takes, ordered, runs, request, rings, last }) => ({
    port_decoder: {
      kind: 'rows',
      rows: [
        ['register', register === null ? 'none' : `${PORT + register} ${NAMES[register]!}`],
        ['now', reads ? 'answers' : takes || ordered ? 'takes a word' : register === null ? 'nothing' : 'waits'],
      ],
    },
    address_register: { kind: 'rows', rows: [['request', wordText(request)], ['next clock', takes ? 'takes a word' : 'keeps it']] },
    order_detector: { kind: 'rows', rows: [['written now', ordered ? 'yes' : 'no'], ['starts', runs ? 'yes' : 'no']] },
    folder: { kind: 'rows', rows: last },
    interrupt_pulse: { kind: 'rows', rows: [['interrupt', rings ? 'yes' : 'no']] },
    bus_driver: { kind: 'driver', on: reads },
  }),
};

export interface FolderFacts {
  request: number | null;
  runs: boolean;
  last: Row[];
}

/** The part of U13 that is not made of gates. */
export const HOST_FOLDER: Diagram<FolderFacts> = {
  cell: 'HostFolder',
  w: 612,
  h: 384,
  note: 'Behind this part the simulated machine ends. The server does the work.',
  nets: {
    order: { width: 1, role: 'control', about: 'Plus while the bridge works on a file.' },
    trytes: { width: 9, about: 'What is read from a file or written to it. All of it moves at one clock edge, so the page never sees a single tryte.' },
  },
  blocks: {
    request_block: {
      title: 'six words in the main memory',
      about: 'The request: operation, handle, two addresses, a number, and room for the result.',
      at: [60, 120, 440, rowsHigh(3)],
      pins: { ADDRESS: ['W', 72], RUN: ['N', 246], DONE: ['E', 72], ORDER: ['S', 140], TRYTES: ['S', 300] },
      both: ['TRYTES'],
    },
    local_files: {
      title: 'one folder on your computer',
      about: 'The bridge reaches one folder of your computer and nothing outside it. A path that would leave it is refused.',
      at: [60, 260, 440, 48],
      pins: { ORDER: ['N', 140], TRYTES: ['N', 300] },
      both: ['TRYTES'],
    },
  },
  wires: [
    ['REQUEST', 'REQUEST', 'request_block.ADDRESS'],
    ['RUN', 'RUN', 'request_block.RUN'],
    ['DONE', 'request_block.DONE', 'DONE'],
    ['order', 'request_block.ORDER', 'local_files.ORDER'],
    ['trytes', 'request_block.TRYTES', 'local_files.TRYTES'],
  ],
  derive: (pins, devices) => ({ request: pins.value('REQUEST'), runs: pins.on('RUN'), last: lastRequest(devices) }),
  drive({ runs }, wires) {
    wires.flag('order', runs);
    wires.unknown('trytes');
  },
  faces: ({ request, runs, last }) => ({
    request_block: { kind: 'rows', rows: [['address', wordText(request)], ...last] },
    local_files: { kind: 'driver', on: runs },
  }),
};

