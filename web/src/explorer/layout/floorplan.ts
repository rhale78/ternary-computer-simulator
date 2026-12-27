import type { Side } from './types';

/** Where everything lies on the TERN-1 board. All positions are multiples of the routing grid. */
export const BOARD = { w: 1824, h: 940 };

export interface ChipPlan {
  x: number;
  y: number;
  w: number;
  h: number;
  /** Pins of each side, from top to bottom or from left to right. */
  pins: Partial<Record<Side, string[]>>;
  /** Place of the two bypass capacitors: position of the first, and turn. */
  caps: [number, number, number];
}

const device = (x: number, select: string[], below: string[] = []): ChipPlan => ({
  x,
  y: 740,
  w: 96,
  h: 72,
  pins: { N: ['D', 'REG', 'RW', 'READY', ...select, 'CLK', 'RST'], S: below },
  caps: [x + 100, 748, 1],
});

export const CHIPS: Record<string, ChipPlan> = {
  u1: {
    x: 332,
    y: 188,
    w: 188,
    h: 188,
    pins: { W: ['HOLD', 'CFLUSH', 'IRQ', 'VEC'], N: ['CFG'], E: ['HLDA', 'HALTED', 'RETIRE', 'SPACE', 'SIZE', 'RW', 'A', 'D', 'READY'], S: ['CLK', 'RST'] },
    caps: [336, 164, 0],
  },
  u2: {
    x: 144,
    y: 388,
    w: 124,
    h: 116,
    pins: {
      W: ['XI', 'XO', 'BUTTON'],
      N: ['FLUSH_DISK', 'FLUSH_NETWORK', 'SEL_NETWORK', 'SEL_COUNTERS', 'FLUSH_HOST', 'FLUSH_BLOCKS', 'SEL_PINS'],
      E: ['SPACE', 'RESET', 'CLK', 'A', 'REG', 'RW', 'CFLUSH', 'SEL_BLOCKS'],
      S: ['SEL_TIMER', 'SEL_HOST', 'SEL_INTERRUPTS', 'SEL_DISK', 'PORT_RW', 'SEL_INTERRUPTS2', 'SEL_SOUND', 'SEL_MATH', 'SEL_SYSTEM', 'SEL_KEYBOARD', 'SEL_CLOCK', 'SEL_VIDEO', 'SEL_SERIAL', 'SEL_MOUSE'],
    },
    caps: [152, 364, 0],
  },
  u3: {
    x: 848,
    y: 184,
    w: 144,
    h: 212,
    pins: { W: ['SPACE', 'SIZE', 'RW', 'A', 'D', 'READY'], N: ['WAITS'], S: ['CLK', 'RST'], E: ['ROW0', 'ROW1', 'ROW2', 'TO_BANKS', 'FROM_BANKS', 'RAM', 'ROM', 'VIDEO', 'UPPER', 'READ', 'WRITE'] },
    caps: [852, 160, 0],
  },
  u4: { x: 1416, y: 40, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1544, 48, 1] },
  u5: { x: 1416, y: 148, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1544, 156, 1] },
  u6: { x: 1416, y: 256, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1544, 264, 1] },
  u7: { x: 1416, y: 388, w: 120, h: 120, pins: { W: ['ROW0', 'ROW1', 'ROW2', 'Q0', 'Q1', 'Q2', 'SELECT', 'READ'] }, caps: [1544, 412, 1] },
  u8: {
    x: 1416,
    y: 528,
    w: 148,
    h: 172,
    pins: { W: ['ROW0', 'ROW1', 'ROW2', 'BANK_D', 'Q0', 'Q1', 'Q2', 'BANK_SELECT', 'READ', 'WRITE'], S: ['SELECT', 'REG', 'READY', 'D', 'RW'], E: ['RED', 'GREEN', 'BLUE', 'SYNC'] },
    caps: [1572, 536, 1],
  },
  u9: { ...device(140, ['SELECT'], ['LINE']), pins: { N: ['IRQ', 'VEC', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK', 'RST'], S: ['IRQ_IN', 'VEC_IN', 'LINE', 'SECOND'] } },
  u10: device(260, ['SELECT'], ['TICK']),
  // The order of the legs of U2, U11 to U14, U16, U19, U24 and U25 was found by trying (2026-12-27): with it every trace has a free way.
  u11: {
    x: 380,
    y: 740,
    w: 96,
    h: 72,
    pins: {
      N: ['CLK', 'D', 'SEL_MOUSE', 'REG', 'SEL_KEYBOARD', 'READY', 'RST'],
      W: ['RW', 'IRQ_MOUSE'],
      S: ['IRQ_KEYBOARD'],
    },
    caps: [480, 748, 1],
  },
  // The disk controller drives the bus as well, so it stands between the two buses, like the block mover.
  u12: {
    x: 300,
    y: 488,
    w: 144,
    h: 76,
    pins: {
      N: ['SELECT', 'D', 'A', 'HLDA_IN', 'SIZE', 'ACTIVE', 'FLUSH', 'REG', 'RW', 'CLK', 'RST', 'READY'],
      W: ['HLDA_OUT', 'LENT', 'HOLD_OUT', 'IRQ', 'HOLD_IN'],
    },
    caps: [448, 496, 1],
  },
  u13: {
    x: 620,
    y: 740,
    w: 96,
    h: 72,
    pins: {
      N: ['READY', 'D', 'FLUSH', 'REG', 'RW', 'CLK', 'SELECT', 'RST'],
      W: ['IRQ'],
    },
    caps: [720, 748, 1],
  },
  u14: {
    x: 884,
    y: 740,
    w: 96,
    h: 72,
    pins: {
      N: ['SEL_SOUND', 'READY', 'SEL_SYSTEM', 'RST', 'REG', 'RW', 'CLK', 'SPEAKER'],
      S: ['D'],
    },
    caps: [984, 748, 1],
  },
  u23: device(740, ['SELECT'], ['RANG']),
  u15: device(16, ['SELECT'], ['RX', 'SENSE', 'TX', 'RATE', 'IRQ']),
  // No room is left in the row, but between the two buses there is some.
  u16: {
    x: 876,
    y: 464,
    w: 112,
    h: 120,
    pins: {
      N: ['RW', 'READY', 'HLDA_IN', 'CLK'],
      W: ['TX', 'A', 'HLDA_OUT', 'LENT', 'TX_ON', 'HOLD_OUT', 'HOLD_IN', 'SIZE'],
      S: ['RX_ON', 'RX', 'RST', 'STATION', 'D', 'FLUSH', 'IRQ'],
      E: ['REG', 'SELECT'],
    },
    caps: [996, 472, 1],
  },
  // The two chips for everybody's own circuits stand together at the right edge, beside their header.
  u17: { x: 1608, y: 356, w: 96, h: 104, pins: { W: ['RST', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK'], E: ['OUT', 'IN'], S: ['IRQ'] }, caps: [1612, 332, 0] },
  u18: { x: 1608, y: 172, w: 96, h: 104, pins: { W: ['D', 'SELECT', 'RW', 'REG', 'READY', 'CLK', 'RST'], E: ['A', 'DRIVES_A', 'DRIVES_B', 'B'], S: ['IRQ'] }, caps: [1612, 148, 0] },
  // The place that the disk controller has left.
  u24: { ...device(500, ['SELECT'], ['LINE']), pins: { N: ['IRQ', 'VEC', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK', 'RST'], S: ['IRQ_IN', 'VEC_IN', 'LINE', 'SECOND'] } },
  // The math chip has the free place below the data bus, with its switch beside it.
  u25: {
    x: 1000,
    y: 792,
    w: 120,
    h: 80,
    pins: {
      N: ['POWER', 'RST', 'CLK', 'SELECT', 'READY', 'RW'],
      W: ['DONE'],
      S: ['D', 'REG'],
    },
    caps: [1132, 824, 1],
  },
  // The banks of the upper RAM stand on the other side of the lanes, below the pins with which U3 reaches them.
  u20: { x: 1040, y: 408, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1020, 416, 1] },
  u21: { x: 1040, y: 516, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1020, 524, 1] },
  u22: { x: 1040, y: 624, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1020, 632, 1] },
  // The block mover sits between the two buses it drives, close to the processor that lends them.
  u19: {
    x: 680,
    y: 428,
    w: 116,
    h: 88,
    pins: {
      W: ['SELECT', 'REG', 'SIZE', 'HOLD_IN', 'HLDA_IN', 'RW', 'A'],
      N: ['READY'],
      E: ['HLDA_OUT', 'CLK', 'RST', 'HOLD_OUT', 'FLUSH'],
      S: ['D', 'DONE'],
    },
    caps: [812, 436, 1],
  },
};

/** Small parts: left, top, quarter turns to the right. */
export const PARTS: Record<string, [number, number, number]> = {
  // Supply, along the left edge.
  j1: [16, 68, 0],
  c4: [84, 32, 1],
  c5: [84, 112, 1],
  vr1: [148, 28, 0],
  vr2: [148, 112, 0],
  c6: [212, 32, 1],
  c7: [212, 112, 1],
  supply_plus: [272, 36, 0],
  supply_zero: [272, 76, 0],
  supply_minus: [272, 116, 0],
  r4: [148, 200, 0],
  sw4: [1196, 816, 0],
  d1: [212, 196, 0],
  // The interrupt lines of U24 that nobody uses are tied to -.
  free_lines: [520, 844, 0],
  // Clock and reset, beside U2.
  x1: [84, 380, 1],
  r1: [120, 384, 1],
  c1: [44, 376, 2],
  c2: [44, 424, 2],
  sw3: [16, 472, 0],
  r2: [60, 480, 0],
  c3: [60, 508, 0],
  // Switches, lamps and the debug connector along the upper edge.
  sw1: [388, 28, 0],
  sw2: [888, 28, 0],
  j2: [540, 24, 0],
  r3: [604, 40, 0],
  r6: [480, 68, 0],
  d3: [480, 92, 0],
  // Resistors that pull the data bus to 0 when nobody drives it.
  rn1: [536, 128, 0],
  rn2: [596, 128, 0],
  rn3: [636, 128, 0],
  rn4: [1228, 8, 3],
  rn5: [1296, 12, 0],
  rn6: [1228, 652, 3],
  // Connectors to the world.
  j6: [500, 900, 0],
  r5: [576, 860, 0],
  d2: [628, 856, 0],
  j7: [844, 896, 0],
  j8: [928, 904, 0],
  j9: [40, 896, 0],
  j5: [1760, 592, 0],
  j10: [1784, 176, 3],
  rn7: [1728, 128, 0],
  rn8: [1744, 296, 2],
  rn9: [1744, 440, 2],
  // The same for address, direction and size, for the moment in which nobody has the bus.
  rn10: [676, 128, 0],
  rn11: [716, 128, 0],
  rn12: [796, 128, 0],
};

/** A hand-made first trace of a net. It starts at a pin or at a point, and is cut back to its last branch. */
export interface Trunk {
  from: string | [number, number];
  to: ['x' | 'y', number][];
}

/** The ways of the main buses. Everything else is found by the router. */
export const TRUNKS: Record<string, Trunk[]> = {
  data_bus: [
    { from: 'u1.D', to: [['x', 848]] },
    { from: [140, 584], to: [['x', 1008]] },
    { from: [580, 308], to: [['y', 584]] },
    { from: 'u8.D', to: [['y', 756], ['x', 1008], ['y', 584]] },
    { from: 'u8.D', to: [['y', 756], ['x', 1588], ['y', 188]] },
  ],
  address_bus: [
    { from: 'u1.A', to: [['x', 848]] },
    { from: [628, 276], to: [['y', 464], ['x', 268]] },
  ],
  // The router would make a small bend here, and lay it on the trace beside it.
  bus_free_disk: [{ from: 'u12.HLDA_IN', to: [['y', 436], ['x', 436], ['y', 396]] }],
  // The lanes between the memory controller and the memory. Order and distance leave every branch a straight way.
  'u3.TO_BANKS': [{ from: [1224, 44], to: [['y', 720]] }],
  from_banks: [{ from: [1260, 8], to: [['y', 740]] }],
  'u3.ROW0': [{ from: [1292, 20], to: [['y', 720]] }],
  'u3.ROW1': [{ from: [1312, 20], to: [['y', 720]] }],
  'u3.ROW2': [{ from: [1332, 20], to: [['y', 720]] }],
  'u3.RAM': [{ from: [1352, 20], to: [['y', 720]] }],
  'u3.ROM': [{ from: [1360, 20], to: [['y', 720]] }],
  'u3.VIDEO': [{ from: [1368, 20], to: [['y', 720]] }],
  'u3.UPPER': [{ from: [1184, 20], to: [['y', 720]] }],
  'u3.READ': [{ from: [1376, 20], to: [['y', 720]] }],
  'u3.WRITE': [{ from: [1384, 20], to: [['y', 720]] }],
  interrupt_lines: [{ from: 'u9.LINE', to: [['y', 836], ['x', 864]] }],
  more_interrupt_lines: [{ from: 'u24.LINE', to: [['y', 880], ['x', 1024]] }],
};

/** Names of the main buses, printed beside them: text, left end, baseline. The space is kept free of traces. */
export const CAPTIONS: Record<string, { text: string; x: number; y: number; room: number }> = {
  address_bus: { text: 'address bus', x: 436, y: 448, room: 120 },
  data_bus: { text: 'data bus', x: 436, y: 564, room: 112 },
};
