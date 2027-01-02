import type { CellDto, NetSlice } from '../../net/protocol';
import { aliasTable, isBoard } from './board';
import { crosses } from './check';
import { sheetMarks, titleRoom } from './labels';
import { Lattice, type Lane, type LatticeNet } from './lattice';
import type { CellLayout, GeoNode, GeoWire, Outline, Pin, SheetArt, Side } from './types';

/** The schematic of the board has a name of its own, because one cell has only one drawing of its inside. */
export const SHEET = '#schematic';

const W = 6600;
const H = 1990;

const AREAS: Omit<SheetArt['areas'][number], 'at'>[] = [
  { title: 'Clock and reset', x: 40, y: 10, w: 640, h: 1090 },
  { title: 'Processor', x: 720, y: 10, w: 1160, h: 1090 },
  { title: 'Bus watcher', x: 1920, y: 10, w: 440, h: 1090 },
  { title: 'Memory', x: 2400, y: 10, w: 1940, h: 1090 },
  { title: 'Video', x: 4380, y: 10, w: 1220, h: 1090 },
  { title: 'Power', x: 40, y: 1240, w: 640, h: 710 },
  { title: 'Input and output', x: 720, y: 1240, w: 4880, h: 710 },
  { title: 'Binary coprocessor', x: 5640, y: 10, w: 920, h: 420 },
  { title: 'Pins and counters', x: 5640, y: 460, w: 920, h: 1490 },
];

/** Pins of a chip by side, sorted by purpose, not like the pads on its die; a bar leaves a gap between two groups of pins. */
interface Chip {
  x: number;
  y: number;
  w: number;
  pins: Partial<Record<Side, string>>;
}

const PERIPHERAL = 'D | REG RW READY SELECT';
const CLOCKED = `${PERIPHERAL} | CLK RST`;
/** What a chip needs in addition when it can take the place of the processor on the bus. */
const MASTER = 'HOLD_IN HLDA_OUT | HOLD_OUT HLDA_IN LENT | A SIZE';

const CHIPS: Record<string, Chip> = {
  u1: { x: 960, y: 200, w: 260, pins: { N: 'CFG', W: 'HOLD STOP | CFLUSH CDROP | IRQ VEC', E: 'HLDA LENT STOPPED | HALTED RETIRE CODE | SPACE SIZE RW | A | D | READY', S: 'CLK RST' } },
  u2: { x: 310, y: 170, w: 250, pins: { W: 'XI XO | BUTTON', N: 'DROP_DISK FLUSH_HOST DROP_NETWORK SEL_NETWORK SEL_COUNTERS SEL_PINS', E: 'CFLUSH CDROP DROP_BLOCKS SEL_BLOCKS | CLK RESET | SPACE RW | A | REG PORT_RW', S: 'SEL_VIDEO SEL_INTERRUPTS2 SEL_INTERRUPTS SEL_TIMER SEL_KEYBOARD SEL_MOUSE SEL_DISK SEL_HOST SEL_CLOCK SEL_SOUND SEL_SYSTEM SEL_SERIAL SEL_MATH SEL_WATCH' } },
  u3: { x: 2560, y: 170, w: 250, pins: { N: 'WAITS', W: 'SPACE SIZE RW | A | D | READY', E: 'ROW0 ROW1 ROW2 | TO_BANKS | FROM_BANKS | RAM ROM VIDEO UPPER | READ WRITE', S: 'CLK RST' } },
  u4: { x: 3060, y: 120, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u5: { x: 3060, y: 440, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u6: { x: 3060, y: 760, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u7: { x: 3940, y: 440, w: 200, pins: { W: 'ROW0 ROW1 ROW2 | SELECT READ', E: 'Q0 Q1 Q2' } },
  u20: { x: 3500, y: 120, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u21: { x: 3500, y: 440, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u22: { x: 3500, y: 760, w: 200, pins: { W: 'ROW | D | SELECT READ WRITE', E: 'Q' } },
  u8: { x: 4550, y: 200, w: 260, pins: { W: 'ROW0 ROW1 ROW2 | BANK_D | Q0 Q1 Q2 | READ WRITE BANK_SELECT | D | REG RW READY SELECT', E: 'RED GREEN BLUE | SYNC' } },
  u9: { x: 800, y: 1330, w: 250, pins: { N: `IRQ VEC | ${CLOCKED}`, S: 'IRQ_IN VEC_IN | LINE | SECOND' } },
  u24: { x: 4760, y: 1330, w: 250, pins: { N: `IRQ VEC | ${CLOCKED}`, S: 'IRQ_IN VEC_IN | LINE | SECOND' } },
  u10: { x: 1220, y: 1330, w: 220, pins: { N: CLOCKED, S: 'TICK' } },
  u11: { x: 1620, y: 1330, w: 260, pins: { N: 'D | REG RW READY SEL_KEYBOARD SEL_MOUSE | CLK RST', S: 'IRQ_KEYBOARD IRQ_MOUSE' } },
  u12: { x: 2060, y: 1330, w: 270, pins: { N: `${CLOCKED} | DROP`, W: `${MASTER} | HALTED`, S: 'IRQ | ACTIVE' } },
  u13: { x: 2500, y: 1330, w: 250, pins: { N: `${CLOCKED} | FLUSH`, S: 'IRQ' } },
  u14: { x: 2920, y: 1330, w: 260, pins: { N: 'D | REG RW READY SEL_SOUND SEL_SYSTEM | CLK RST', S: 'LEFT RIGHT' } },
  u15: { x: 3380, y: 1330, w: 260, pins: { N: CLOCKED, S: 'IRQ | RX SENSE TX RATE' } },
  u16: { x: 3840, y: 1330, w: 290, pins: { N: `${CLOCKED} | DROP`, W: MASTER, S: 'IRQ | RX RX_ON STATION TX TX_ON' } },
  u23: { x: 4340, y: 1330, w: 220, pins: { N: CLOCKED, S: 'RANG' } },
  u17: { x: 5720, y: 1330, w: 260, pins: { N: CLOCKED, S: 'IRQ | OUT IN' } },
  u25: { x: 5240, y: 1330, w: 250, pins: { N: CLOCKED, S: 'DONE | POWER' } },
  u26: { x: 2030, y: 440, w: 220, pins: { W: 'HALTED RETIRE CODE | LENT | SPACE SIZE | A', S: `${CLOCKED} | IRQ` } },
  u27: { x: 5720, y: 130, w: 260, pins: { S: CLOCKED } },
  u19: { x: 1500, y: 200, w: 240, pins: { W: 'HLDA_IN HOLD_OUT LENT | HOLD_IN HLDA_OUT | DROP | SIZE RW | A | D | READY', S: 'SELECT REG | CLK RST | DONE' } },
  u18: { x: 5720, y: 640, w: 260, pins: { S: CLOCKED, W: 'IRQ', E: 'A DRIVES_A DRIVES_B B' } },
};

/** Small parts, by the sides of their pins. Those with two pins lie flat, the first pin on the left. */
const SMALL: Record<string, [x: number, y: number, side?: Side]> = {
  x1: [170, 150],
  r1: [170, 80],
  c1: [100, 240],
  c2: [100, 290],
  sw3: [100, 370, 'E'],
  r2: [225, 470],
  c3: [225, 540],
  sw1: [770, 480, 'E'],
  r3: [800, 740],
  j2: [1330, 600, 'W'],
  r6: [1290, 860],
  d3: [1380, 860],
  rn1: [830, 960, 'W'],
  rn2: [1050, 960, 'W'],
  rn3: [1270, 960, 'W'],
  rn10: [1490, 960, 'W'],
  rn11: [1710, 960, 'W'],
  rn12: [1710, 860, 'W'],
  sw2: [2430, 640, 'E'],
  rn4: [4170, 120, 'W'],
  rn5: [4170, 780, 'W'],
  rn6: [4170, 920, 'W'],
  j5: [4960, 230, 'W'],
  j1: [90, 1320, 'E'],
  c4: [270, 1500],
  c5: [270, 1590],
  vr1: [330, 1310],
  vr2: [330, 1400],
  c6: [500, 1500],
  c7: [500, 1590],
  r4: [130, 1730],
  d1: [280, 1730],
  supply_plus: [130, 1830],
  supply_zero: [280, 1830],
  supply_minus: [430, 1830],
  free_lines: [4980, 1620, 'W'],
  sw4: [5400, 1800, 'W'],
  r5: [2310, 1640],
  d2: [2410, 1640],
  j6: [2240, 1780, 'W'],
  j8: [3060, 1780, 'W'],
  j9: [3460, 1760, 'W'],
  j7: [3940, 1760, 'W'],
  j10: [6360, 760, 'W'],
  rn7: [6360, 480, 'W'],
  rn8: [6360, 600, 'W'],
  rn9: [6360, 1500, 'W'],
};

/** Buses that many chips share run as one straight line, and every pin taps it. Net, first point, last point. */
const TRUNKS: [string, number[]][] = [
  ['data_bus', [760, 1140, 5940, 1140]],
  ['address_bus', [640, 1170, 3840, 1170]],
  ['from_banks', [4310, 110, 4310, 1070]],
  ['interrupt_lines', [900, 1690, 5780, 1690]],
  ['more_interrupt_lines', [700, 1210, 5600, 1210]],
];

const STEP = 20;
const STUB = 14;
const OUT: Record<Side, [number, number]> = { W: [-1, 0], E: [1, 0], N: [0, -1], S: [0, 1] };

const SUPPLY: Record<string, string> = { plus_5_volts: '+5 V', zero_volts: '0 V', minus_5_volts: '-5 V', plus_9_volts: '+9 V', minus_9_volts: '-9 V' };

/** Draws the board as a schematic: what is connected to what, sorted by purpose. Null for another module. */
export function sheetLayout(cell: CellDto, parts: ReadonlyMap<string, CellDto>): CellLayout | null {
  const instances = cell.instances ?? [];
  if (!isBoard(cell) || instances.some((i) => !parts.has(i.cell))) {
    return null;
  }
  let strays = 0;
  const nodes = instances.map((instance, index): GeoNode => {
    const part = parts.get(instance.cell)!;
    const chip = CHIPS[instance.name];
    if (chip) {
      return { instance: index, x: chip.x, y: chip.y, ...chipBox(part, chip) };
    }
    const [x, y, side] = SMALL[instance.name] ?? bypassPlace(instance.name) ?? [760 + 90 * strays++, 1900];
    return { instance: index, x, y, ...smallBox(part, side ?? 'E') };
  });

  const supplies: SheetArt['supplies'] = [];
  const stubs: GeoWire[] = [];
  const nets = new Map<number, LatticeNet>();
  const rename = aliasTable(cell);
  const renamed = new Set((cell.aliases ?? []).flatMap((a) => a.source.map(([net]) => net)));
  nodes.forEach((node, index) => {
    const instance = instances[index]!;
    for (const pin of node.pins) {
      for (const slice of apart(instance.connections[pin.port] ?? [], renamed)) {
        const [x, y] = [node.x + pin.x, node.y + pin.y];
        const text = SUPPLY[cell.nets![slice[0]]!.name];
        if (text !== undefined) {
          // Several trits of a pin on the same rail: one symbol.
          if (supplies.some((s) => s.node === index && s.net === slice[0] && Math.hypot(s.x - x, s.y - y) <= STUB)) {
            continue;
          }
          const [dx, dy] = OUT[pin.side];
          const net = cell.nets![slice[0]]!;
          supplies.push({ net: slice[0], node: index, text, x: x + dx * STUB, y: y + dy * STUB, side: pin.side });
          stubs.push({ net: slice[0], trits: [[net.offset, 1]], width: 1, points: [x, y, x + dx * STUB, y + dy * STUB] });
          continue;
        }
        const [net, first, trits] = rename(slice);
        const drives = parts.get(instance.cell)!.ports.find((p) => p.name === pin.port)!.direction === 'out';
        const list = nets.get(net) ?? { id: net + 1, anchors: [] };
        list.anchors.push({ x, y, side: pin.side, first, trits, drives });
        nets.set(net, list);
      }
    }
  });

  const small = nodes.flatMap((node, i) => (node.pins.length === 2 && node.w < 60 ? [i] : []));
  const marks = sheetMarks({ nodes, sheet: { areas: [], supplies, small } });
  const lattice = new Lattice(W, H, [...nodes, ...marks], [...nets.values()], {
    xs: TRUNKS.flatMap(([, p]) => [p[0]!, p[2]!]),
    ys: TRUNKS.flatMap(([, p]) => [p[1]!, p[3]!]),
  });
  const trunks = new Map<number, Lane>();
  for (const [name, points] of TRUNKS) {
    const net = cell.nets!.find((n) => n.name === name);
    if (net && nets.has(net.id)) {
      const lane: Lane = { net: net.id + 1, first: 0, trits: net.width, points };
      trunks.set(net.id, lane);
      lattice.lay(lane);
    }
  }
  const widest = (net: LatticeNet): number => Math.max(...net.anchors.map((a) => a.trits));
  const reach = ({ anchors }: LatticeNet): number => span(anchors.map((a) => a.x)) + span(anchors.map((a) => a.y));
  const order = [...nets.values()].sort((a, b) => Number(trunks.has(b.id - 1)) - Number(trunks.has(a.id - 1)) || widest(b) - widest(a) || reach(a) - reach(b));
  const fans: Lane[] = [];
  for (const net of order) {
    const trunk = trunks.get(net.id - 1);
    if (trunk || net.anchors.length > 1) {
      const lanes = trunk ? [trunk] : fan(net, lattice);
      lattice.connect(net, lanes);
      fans.push(...(trunk ? [] : lanes));
    }
  }
  // A trunk ends where the last pin taps it.
  for (const lane of trunks.values()) {
    trim(lane, lattice.lanes);
  }
  // A short piece of bus keeps the end at its driver.
  for (const lane of fans) {
    const [x, y] = lane.points;
    trim(lane, lattice.lanes);
    const far = Math.abs(lane.points[2]! - x!) + Math.abs(lane.points[3]! - y!) > Math.abs(lane.points[0]! - x!) + Math.abs(lane.points[1]! - y!) ? 2 : 0;
    lane.points = [x!, y!, lane.points[far]!, lane.points[far + 1]!];
  }
  const wires = [...stubs, ...lattice.lanes.map((lane): GeoWire => ({ net: lane.net - 1, trits: [[cell.nets![lane.net - 1]!.offset + lane.first, lane.trits]], width: lane.trits, points: lane.points }))];
  const areas = AREAS.map((area) => ({ ...area, at: titlePlace(area, [...nodes, ...marks], wires) }));
  return {
    outline: { w: W, h: H, pins: [] },
    inside: { cell: cell.name, w: W, h: H, ports: [], nodes, wires, bars: [], dots: joints(wires), labels: [], sheet: { areas, supplies, small } },
  };
}

/** The first free place for the title along the upper edge of an area, or else along the lower one. */
function titlePlace(area: (typeof AREAS)[number], solid: readonly { x: number; y: number; w: number; h: number }[], wires: readonly GeoWire[]): [number, number] {
  const { w, h } = titleRoom(area.title);
  for (const y of [area.y + 4, area.y + area.h - h - 4]) {
    for (let x = area.x + 10; x + w < area.x + area.w; x += 10) {
      const free = (b: { x: number; y: number; w: number; h: number }): boolean => b.x >= x + w || b.x + b.w <= x || b.y >= y + h || b.y + b.h <= y;
      if (solid.every(free) && !wires.some((wire) => crosses(wire.points, { x, y, w, h }))) {
        return [x, y];
      }
    }
  }
  return [area.x + 10, area.y + 4];
}

/** Parts of a pin whose trits go to different nets, or that are joined to others trit by trit. */
function apart(slices: readonly NetSlice[], renamed: ReadonlySet<number>): NetSlice[] {
  return slices.flatMap(([net, first, count]): NetSlice[] => (renamed.has(net) ? Array.from({ length: count }, (_, i): NetSlice => [net, first + i, 1]) : [[net, first, count]]));
}

/** A wide driver whose readers each take a few trits gets a short piece of bus for them to tap. */
function fan(net: LatticeNet, lattice: Lattice): Lane[] {
  const driver = net.anchors.find((a) => a.drives);
  if (!driver || driver.trits === 1 || net.anchors.some((a) => a !== driver && a.trits === driver.trits)) {
    return [];
  }
  const [dx, dy] = OUT[driver.side];
  const lane: Lane = { net: net.id, first: driver.first, trits: driver.trits, points: [driver.x, driver.y, driver.x + dx * 100, driver.y + dy * 100] };
  lattice.lay(lane);
  net.anchors.splice(net.anchors.indexOf(driver), 1);
  return [lane];
}

function trim(lane: Lane, lanes: readonly Lane[]): void {
  const p = lane.points;
  const along = p[1] === p[3] ? 0 : 1;
  const taps = lanes
    .filter((l) => l !== lane && l.net === lane.net)
    .flatMap(({ points: q }) => [[q[0]!, q[1]!], [q.at(-2)!, q.at(-1)!]])
    .filter((end) => Math.abs(end[1 - along]! - p[1 - along]!) < 0.01)
    .map((end) => end[along]!);
  if (taps.length > 1) {
    p[along] = Math.min(...taps);
    p[along + 2] = Math.max(...taps);
  }
}

const span = (values: readonly number[]): number => Math.max(...values) - Math.min(...values);

/** The two capacitors of a chip stand under it, or on a side that has no pins. */
function bypassPlace(name: string): [number, number] | null {
  const match = /^c(\d+)([12])$/.exec(name);
  const chip = CHIPS[`u${match?.[1]}`];
  if (!match || !chip) {
    return null;
  }
  const second = match[2] === '2' ? 1 : 0;
  const height = chipHeight(chip);
  if (!chip.pins.S) {
    return [chip.x + 10 + second * 130, chip.y + height + 24];
  }
  return chip.pins.E ? [chip.x - 20 + second * (chip.w - 6), chip.y - 50] : [chip.x + chip.w + 50, chip.y + height - 78 + second * 48];
}

const slots = (list: string | undefined): string[] => (list ? list.split(' ') : []);

const chipHeight = (chip: Chip): number => Math.max(110, (Math.max(slots(chip.pins.W).length, slots(chip.pins.E).length) + 1) * STEP);

function chipBox(cell: CellDto, chip: Chip): Outline {
  const h = chipHeight(chip);
  const known = new Set(Object.values(chip.pins).flatMap(slots));
  const missing = cell.ports.filter((p) => !known.has(p.name)).map((p) => p.name);
  const pins = (['W', 'E', 'N', 'S'] as const).flatMap((side): Pin[] => {
    const list = [...slots(chip.pins[side]), ...(side === 'S' ? missing : [])];
    const flat = side === 'W' || side === 'E';
    const step = flat ? STEP : Math.min(24, (chip.w - 20) / list.length);
    const start = (flat ? h : chip.w) / 2 - ((list.length - 1) * step) / 2;
    return list.flatMap((name, i) => {
      const port = cell.ports.find((p) => p.name === name);
      const along = Math.round(start + i * step);
      return port ? [{ port: name, side, width: port.width, x: flat ? (side === 'W' ? 0 : chip.w) : along, y: flat ? along : side === 'N' ? 0 : h }] : [];
    });
  });
  return { w: chip.w, h, pins };
}

function smallBox(cell: CellDto, side: Side): Outline {
  const { ports } = cell;
  if (ports.length <= 2 && cell.part !== 'connector' && cell.part !== 'switch') {
    const [w, h] = [46, 26];
    return { w, h, pins: ports.map((p, i): Pin => ({ port: p.name, width: p.width, side: i === 0 && ports.length > 1 ? 'W' : 'E', x: i === 0 && ports.length > 1 ? 0 : w, y: h / 2 })) };
  }
  const w = 110;
  if (cell.part === 'regulator') {
    return { w, h: 56, pins: ports.map((p): Pin => ({ port: p.name, width: p.width, ...(p.name === 'IN' ? { side: 'W', x: 0, y: 20 } : p.name === 'OUT' ? { side: 'E', x: w, y: 20 } : { side: 'S', x: w / 2, y: 56 }) })) };
  }
  // The supplies of connectors and switches leave on the far side, so that their symbols do not stand among the signals.
  const far: Side = side === 'W' ? 'E' : 'W';
  const lists: Record<string, string[]> = { [side]: [], [far]: [] };
  ports.forEach((p) => lists[p.role === 'power' || /^(PLUS|ZERO|MINUS)/.test(p.name) ? far : side]!.push(p.name));
  const h = Math.max(60, (Math.max(lists[side]!.length, lists[far]!.length) + 1) * STEP);
  const pins = ports.map((p): Pin => {
    const at = lists[side]!.includes(p.name) ? side : far;
    const list = lists[at]!;
    return { port: p.name, width: p.width, side: at, x: at === 'W' ? 0 : w, y: h / 2 + (list.indexOf(p.name) - (list.length - 1) / 2) * STEP };
  });
  return { w, h, pins };
}

/** Dots where a wire of equal width branches off; taps of buses are drawn as slanted entries by the renderer. */
function joints(wires: readonly GeoWire[]): number[] {
  const dots: number[] = [];
  wires.forEach((wire, index) => {
    for (const [x, y] of [[wire.points[0]!, wire.points[1]!], [wire.points.at(-2)!, wire.points.at(-1)!]] as const) {
      const on = wires.some((other) => {
        if (other === wire || other.net !== wire.net || other.width !== wire.width) {
          return false;
        }
        const q = other.points;
        const end = (Math.abs(q[0]! - x) < 0.01 && Math.abs(q[1]! - y) < 0.01) || (Math.abs(q.at(-2)! - x) < 0.01 && Math.abs(q.at(-1)! - y) < 0.01);
        return !end && q.some((_, i) => i % 2 === 0 && i >= 2 && Math.min(q[i - 2]!, q[i]!) <= x && Math.max(q[i - 2]!, q[i]!) >= x && Math.min(q[i - 1]!, q[i + 1]!) <= y && Math.max(q[i - 1]!, q[i + 1]!) >= y);
      });
      if (on) {
        dots.push(index, x, y);
      }
    }
  });
  return dots;
}
