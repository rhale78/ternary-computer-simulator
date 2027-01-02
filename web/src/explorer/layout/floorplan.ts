import type { Side } from './types';

/** Where everything lies on the TERN-1 board. All positions are multiples of the routing grid. */
export const BOARD = { w: 1920, h: 940 };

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
    pins: {
      W: ['CFLUSH', 'HOLD', 'IRQ', 'CDROP', 'VEC'],
      N: ['CFG', 'STOP', 'STOPPED'],
      E: ['SPACE', 'CODE', 'RETIRE', 'SIZE', 'HALTED', 'HLDA', 'LENT', 'A', 'D', 'READY', 'RW'],
      S: ['CLK', 'RST'],
    },
    caps: [336, 164, 0],
  },
  u2: {
    x: 144,
    y: 388,
    w: 124,
    h: 116,
    pins: {
      W: ['XI', 'BUTTON', 'XO'],
      N: ['DROP_DISK', 'DROP_NETWORK', 'SEL_NETWORK', 'SEL_COUNTERS', 'FLUSH_HOST', 'DROP_BLOCKS', 'SEL_PINS'],
      E: ['SPACE', 'RESET', 'CDROP', 'CLK', 'A', 'REG', 'RW', 'CFLUSH', 'SEL_BLOCKS'],
      S: ['SEL_HOST', 'SEL_TIMER', 'SEL_INTERRUPTS', 'SEL_DISK', 'PORT_RW', 'SEL_INTERRUPTS2', 'SEL_SOUND', 'SEL_MATH', 'SEL_SYSTEM', 'SEL_KEYBOARD', 'SEL_CLOCK', 'SEL_VIDEO', 'SEL_WATCH', 'SEL_BINARY', 'SEL_SERIAL', 'SEL_MOUSE'],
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
  u4: { x: 1512, y: 40, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1640, 48, 1] },
  u5: { x: 1512, y: 148, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1640, 156, 1] },
  u6: { x: 1512, y: 256, w: 120, h: 84, pins: { W: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1640, 264, 1] },
  u7: { x: 1512, y: 388, w: 120, h: 120, pins: { W: ['ROW0', 'ROW1', 'ROW2', 'Q0', 'Q1', 'Q2', 'SELECT', 'READ'] }, caps: [1640, 412, 1] },
  u8: {
    x: 1512,
    y: 528,
    w: 148,
    h: 172,
    pins: { W: ['ROW0', 'ROW1', 'ROW2', 'BANK_D', 'Q0', 'Q1', 'Q2', 'BANK_SELECT', 'READ', 'WRITE'], S: ['SELECT', 'REG', 'READY', 'D', 'RW'], E: ['RED', 'GREEN', 'BLUE', 'SYNC'] },
    caps: [1668, 536, 1],
  },
  u9: { ...device(140, ['SELECT'], ['LINE']), pins: { N: ['IRQ', 'VEC', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK', 'RST'], S: ['IRQ_IN', 'VEC_IN', 'LINE', 'SECOND'] } },
  u10: { ...device(260, ['SELECT'], ['TICK']), pins: { N: ['D', 'REG', 'RW', 'READY', 'SELECT', 'CLK', 'RST'], S: ['TICK'] } },
  // The order of the legs of most chips was found by trying (2026-12-27, again on 2026-12-31 when U26 came and the board got 96 units wider, and on 2027-01-01 for U27): with it every
  // trace has a free way.
  u11: {
    x: 380,
    y: 740,
    w: 96,
    h: 72,
    pins: { N: ['RST', 'CLK', 'D', 'SEL_MOUSE', 'REG', 'SEL_KEYBOARD', 'READY'], W: ['RW', 'IRQ_MOUSE'], S: ['IRQ_KEYBOARD'] },
    caps: [480, 748, 1],
  },
  // The disk controller drives the bus as well, so it stands between the two buses, like the block mover.
  u12: {
    x: 300,
    y: 488,
    w: 144,
    h: 76,
    pins: {
      N: ['SELECT', 'REG', 'A', 'HLDA_IN', 'SIZE', 'ACTIVE', 'DROP', 'CLK', 'D', 'RW', 'RST', 'READY'],
      W: ['HALTED', 'IRQ', 'HOLD_OUT', 'HOLD_IN', 'HLDA_OUT', 'LENT'],
    },
    caps: [448, 496, 1],
  },
  u13: {
    x: 620,
    y: 740,
    w: 96,
    h: 72,
    pins: { N: ['CLK', 'D', 'FLUSH', 'REG', 'RW', 'SELECT', 'READY', 'RST'], W: ['IRQ'] },
    caps: [720, 748, 1],
  },
  u14: {
    x: 884,
    y: 740,
    w: 96,
    h: 72,
    pins: { N: ['SEL_SOUND', 'SEL_SYSTEM', 'CLK', 'REG', 'READY', 'LEFT', 'RST', 'RW'], S: ['D', 'RIGHT'] },
    caps: [984, 748, 1],
  },
  u23: { ...device(740, ['SELECT'], ['RANG']), pins: { N: ['D', 'REG', 'RST', 'RW', 'READY', 'SELECT', 'CLK'], S: ['RANG'] } },
  u15: { ...device(16, ['SELECT'], ['RX', 'SENSE', 'TX', 'RATE', 'IRQ']), pins: { N: ['REG', 'READY', 'RW', 'SELECT', 'CLK', 'RST', 'D'], S: ['RX', 'SENSE', 'TX', 'RATE', 'IRQ'] } },
  // No room is left in the row, but between the two buses there is some.
  u16: {
    x: 876,
    y: 464,
    w: 112,
    h: 120,
    pins: {
      N: ['READY', 'RW', 'CLK', 'HLDA_IN'],
      W: ['TX', 'SIZE', 'A', 'HLDA_OUT', 'LENT', 'TX_ON', 'HOLD_OUT', 'HOLD_IN'],
      S: ['RX_ON', 'RST', 'STATION', 'D', 'IRQ', 'RX', 'DROP'],
      E: ['REG', 'SELECT'],
    },
    caps: [996, 472, 1],
  },
  // The two chips for everybody's own circuits stand together at the right edge, beside their header.
  u17: { x: 1704, y: 356, w: 96, h: 104, pins: { W: ['RST', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK'], E: ['OUT', 'IN'], S: ['IRQ'] }, caps: [1708, 332, 0] },
  u18: { x: 1704, y: 172, w: 96, h: 104, pins: { W: ['D', 'SELECT', 'RW', 'REG', 'READY', 'CLK', 'RST'], E: ['A', 'DRIVES_A', 'DRIVES_B', 'B'], S: ['IRQ'] }, caps: [1708, 148, 0] },
  // The place that the disk controller has left.
  u24: { ...device(500, ['SELECT'], ['LINE']), pins: { N: ['IRQ', 'VEC', 'D', 'REG', 'RW', 'READY', 'SELECT', 'CLK', 'RST'], S: ['IRQ_IN', 'VEC_IN', 'LINE', 'SECOND'] } },
  // The math chip has the free place below the data bus, with its switch beside it.
  u25: {
    x: 1096,
    y: 792,
    w: 120,
    h: 80,
    pins: { N: ['RST', 'CLK', 'SELECT', 'READY', 'RW', 'POWER'], W: ['DONE'], S: ['REG', 'D'] },
    caps: [1228, 824, 1],
  },
  // The bus watcher listens to nearly every wire of the bus, and the corner below the video chip still had room for so many legs.
  u26: {
    x: 1452,
    y: 788,
    w: 168,
    h: 84,
    pins: { N: ['D', 'REG', 'CLK', 'SPACE', 'SELECT'], W: ['RST', 'READY', 'LENT', 'CODE', 'IRQ', 'SIZE'], S: ['A', 'RETIRE', 'HALTED'], E: ['RW'] },
    caps: [1632, 800, 1],
  },
  // The binary coprocessor hears only the port bus, so it may stand far away.
  u27: {
    x: 1760,
    y: 780,
    w: 120,
    h: 84,
    pins: { N: ['D', 'REG', 'RW', 'SELECT', 'READY', 'CLK', 'RST'] },
    caps: [1888, 792, 1],
  },
  // The banks of the upper RAM stand on the other side of the lanes, below the pins with which U3 reaches them.
  u20: { x: 1136, y: 408, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1116, 416, 1] },
  u21: { x: 1136, y: 516, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1116, 524, 1] },
  u22: { x: 1136, y: 624, w: 120, h: 84, pins: { E: ['ROW', 'D', 'Q', 'SELECT', 'READ', 'WRITE'] }, caps: [1116, 632, 1] },
  // The block mover sits between the two buses it drives, close to the processor that lends them.
  u19: {
    x: 680,
    y: 428,
    w: 116,
    h: 88,
    pins: {
      W: ['SELECT', 'LENT', 'HOLD_IN', 'HLDA_IN', 'REG', 'SIZE', 'RW', 'A'],
      N: ['READY'],
      E: ['RST', 'DROP', 'HLDA_OUT', 'HOLD_OUT', 'CLK'],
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
  sw4: [1292, 816, 0],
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
  rn4: [1324, 8, 3],
  rn5: [1392, 12, 0],
  rn6: [1324, 652, 3],
  // Connectors to the world.
  j6: [500, 900, 0],
  r5: [576, 860, 0],
  d2: [628, 856, 0],
  j7: [844, 900, 0],
  j8: [928, 904, 0],
  j9: [40, 896, 0],
  j5: [1856, 592, 0],
  j10: [1880, 176, 3],
  rn7: [1824, 128, 0],
  rn8: [1840, 296, 2],
  rn9: [1840, 440, 2],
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
    { from: [140, 584], to: [['x', 1104]] },
    { from: [580, 308], to: [['y', 584]] },
    { from: 'u8.D', to: [['y', 756], ['x', 1104], ['y', 584]] },
    { from: 'u8.D', to: [['y', 756], ['x', 1684], ['y', 188]] },
  ],
  address_bus: [
    { from: 'u1.A', to: [['x', 848]] },
    { from: [628, 276], to: [['y', 464], ['x', 268]] },
  ],
  // The router would make a small bend here, and lay it on the trace beside it.
  bus_free_disk: [{ from: 'u12.HLDA_IN', to: [['y', 436], ['x', 436], ['y', 396]] }],
  // The lanes between the memory controller and the memory. Order and distance leave every branch a straight way.
  'u3.TO_BANKS': [{ from: [1320, 44], to: [['y', 720]] }],
  from_banks: [{ from: [1356, 8], to: [['y', 740]] }],
  'u3.ROW0': [{ from: [1388, 20], to: [['y', 720]] }],
  'u3.ROW1': [{ from: [1408, 20], to: [['y', 720]] }],
  'u3.ROW2': [{ from: [1428, 20], to: [['y', 720]] }],
  'u3.RAM': [{ from: [1448, 20], to: [['y', 720]] }],
  'u3.ROM': [{ from: [1456, 20], to: [['y', 720]] }],
  'u3.VIDEO': [{ from: [1464, 20], to: [['y', 720]] }],
  'u3.UPPER': [{ from: [1280, 20], to: [['y', 720]] }],
  'u3.READ': [{ from: [1472, 20], to: [['y', 720]] }],
  'u3.WRITE': [{ from: [1480, 20], to: [['y', 720]] }],
  interrupt_lines: [{ from: 'u9.LINE', to: [['y', 836], ['x', 864]] }],
  more_interrupt_lines: [{ from: 'u24.LINE', to: [['y', 880], ['x', 1120]] }],
};

/** Names of the main buses, printed beside them: text, left end, baseline. The space is kept free of traces. */
export const CAPTIONS: Record<string, { text: string; x: number; y: number; room: number }> = {
  address_bus: { text: 'address bus', x: 436, y: 448, room: 120 },
  data_bus: { text: 'data bus', x: 436, y: 564, room: 112 },
};
