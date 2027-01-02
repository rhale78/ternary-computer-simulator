import type { CellDto } from '../../net/protocol';
import type { Core } from './arrange';
import { CROSS, Lattice, type Anchor, type Lane } from './lattice';
import { familyOf } from './outline';
import type { GeoNode, GeoWire, Outline, Pin, Side } from './types';

/** Place of a part: left, top, and its height. Its shape follows from what is in it. */
type Place = [x: number, y: number, h: number];

interface Bundle {
  name: string;
  from: string;
  to: string;
  /** Further away from the target than usual, where another bundle ends beside the same pins. */
  apart?: number;
}

/**
 * The floor plan of the processor: the five stages from left to right with the pipeline registers as bars between
 * them, control and hazards above, registers, special registers and their switches below.
 */
const PLAN = {
  w: 5520,
  h: 2520,
  places: {
    predictor: [160, 320, 290],
    learn_now: [620, 120, 84],
    control: [1150, 190, 370],
    x_loads: [1940, 270, 56],
    x_writes_rd: [1980, 390, 72],
    x_writes_base: [1940, 500, 72],
    x_swaps: [1980, 610, 72],
    hazards: [2670, 220, 330],

    fetch: [230, 1120, 200],
    fetchDecode: [810, 820, 440],
    decode: [1260, 810, 500],
    decodeExecute: [1940, 760, 640],
    execute: [2600, 850, 450],
    executeMemory: [3840, 860, 440],
    memory: [4300, 1030, 160],
    memoryWriteback: [4760, 880, 380],
    writeback: [5160, 1020, 130],

    return_point: [880, 1560, 130],
    registers: [1270, 1580, 310],
    goes_on: [4420, 560, 72],
    writes_rd_after_all: [4420, 680, 72],
    writes_base_after_all: [4420, 800, 72],
    guard: [4180, 1460, 172],
    swaps: [3860, 1440, 56],
    const0: [3900, 1560, 24],
    access_to_judge: [4030, 1440, 60],
    check_now: [4030, 1560, 56],
    refused_amplifier: [3960, 1700, 56],
    ordinary_access: [4700, 1430, 60],
    may_go_out: [4700, 1590, 60],
    cache_answers: [4860, 1440, 56],
    translation: [3460, 1960, 320],
    bus_is_taken: [3300, 2180, 60],
    trap_page: [3430, 1580, 100],
    refused_pc: [3430, 1770, 100],
    culprit: [2330, 1870, 130],
    commit: [2370, 1530, 72],
    trap_now: [2400, 1710, 72],
    special: [2750, 1550, 400],
    reset_buffer: [190, 1890, 60],
    clock_buffers: [1740, 1990, 150],
  } as Record<string, Place>,
  /** Between these most wires go up and down. */
  stages: ['fetch', 'fetchDecode', 'decode', 'decodeExecute', 'execute', 'executeMemory', 'memory', 'memoryWriteback', 'writeback'],
  /** Where the wires from outside come in: from the left end of the upper and lower edge, from the top of the others. */
  ports: {
    N: { IN_FLIGHT: 520, LENT: 560, IRQ: 1120, STOP: 1160, VEC: 1740, SWITCHES: 3180, DATA_READY: 4110 },
    W: { INSTR: 1120, LOAD: 2150, INSTR_READY: 2230 },
    E: { FETCH_ADDRESS: 60, FETCH: 100, STOPPED: 150, MEMORY_WAITS: 200, RETIRE: 1108, ADDRESS: 1400, STORE: 1440, ACCESS: 1480, SIZE: 1520, MEMORY: 1560, ALLOWED: 1600, HALTED: 1640, DCACHE: 1720, ICACHE: 1770, CLEAR: 1890 },
    S: { RST: 180, CLK: 1700 },
  } as Record<Side, Record<string, number>>,
  bundles: [
    { name: 'decoded control', from: 'decode', to: 'decodeExecute' },
    { name: 'control of execute', from: 'decodeExecute', to: 'execute' },
    { name: 'forwarding', from: 'hazards', to: 'execute', apart: 14 },
    { name: 'fetch control', from: 'control', to: 'fetch' },
    { name: 'memory control', from: 'execute', to: 'executeMemory' },
  ] as Bundle[],
  /**
   * What the control units have to know comes from everywhere. It is gathered by one bundle that runs above all
   * stages: from its right end to the control unit, then down along the pins on the left of both units.
   */
  status: { name: 'pipeline status', y: 170, right: 5480, units: ['control', 'hazards'] },
};

/** Nets wider than this stay by themselves. */
const NARROW = 4;
/** Distance from the pins to the wire that collects them. */
const SPINE = 40;
/** How often wires that lie on each other may look for a new way. */
const ROUNDS = 40;
/** After so many rounds all wires look for a new way, not only those that lie on each other. */
const STUCK = 14;

/** How much time a drawing may take. */
export interface Effort {
  /** Price of a crossing. A higher one makes the wires longer and the search slower. */
  crossing: number;
  /** How often all wires look for their way again, now that they know the others. */
  passes: number;
}

/** Ready in a moment, for a processor that was never drawn before. */
const QUICK: Effort = { crossing: CROSS, passes: 1 };

/** Lays out the processor core by hand. Returns null for another module, or when the core has other parts than the plan. */
export function arrangeCore(cell: CellDto, outlines: ReadonlyMap<string, Outline>, effort = QUICK): Core | null {
  const instances = cell.instances ?? [];
  if (familyOf(cell.name) !== 'Core' || instances.length !== Object.keys(PLAN.places).length || instances.some((i) => !(i.name in PLAN.places))) {
    return null;
  }
  const { w, h } = PLAN;
  const nodes = instances.map((instance, index): GeoNode => {
    const [x, y, height] = PLAN.places[instance.name]!;
    const outline = outlines.get(instance.cell)!;
    const scale = height / outline.h;
    return { instance: index, x, y, w: outline.w * scale, h: height, pins: outline.pins.map((p) => ({ ...p, x: p.x * scale, y: p.y * scale })) };
  });
  const ports = cell.ports.map((port): Pin => {
    for (const side of ['N', 'W', 'E', 'S'] as const) {
      const at = PLAN.ports[side][port.name];
      if (at !== undefined) {
        const flat = side === 'W' || side === 'E';
        return { port: port.name, side, width: port.width, x: flat ? (side === 'W' ? 0 : w) : at, y: flat ? at : side === 'N' ? 0 : h };
      }
    }
    return { port: port.name, side: 'E', width: port.width, x: w, y: h - 40 };
  });

  /** For each net the pins on it, with the part that each belongs to. */
  const pins = new Map<number, (Anchor & { part: string })[]>();
  const add = (net: number, pin: Anchor & { part: string }): void => {
    pins.set(net, [...(pins.get(net) ?? []), pin]);
  };
  const outward: Record<Side, Side> = { W: 'E', E: 'W', N: 'S', S: 'N' };
  for (const port of ports) {
    const net = cell.portNets![port.port]!;
    const drives = cell.ports.find((p) => p.name === port.port)!.direction === 'in';
    add(net, { x: port.x, y: port.y, side: outward[port.side], first: 0, trits: port.width, drives, part: '' });
  }
  nodes.forEach((node, index) => {
    const instance = instances[index]!;
    for (const pin of node.pins) {
      let done = 0;
      for (const [net, first, count] of instance.connections[pin.port] ?? []) {
        add(net, { x: node.x + pin.x, y: node.y + pin.y, side: pin.side, first, trits: count, drives: pin.side === 'E', part: instance.name });
        done += count;
      }
      pin.width = done || pin.width;
    }
  });

  const nets = [...pins].map(([id, anchors]) => ({ id: id + 1, anchors }));
  const status = planStatus(nets, nodes.filter((_, i) => PLAN.status.units.includes(instances[i]!.name)));
  const gathered = new Set(status.members.map((m) => m.id));
  const plans = PLAN.bundles.flatMap((bundle) => planBundle(bundle, nets));
  const lattice = new Lattice(w, h, nodes, nets, {
    xs: [...plans.flatMap((b) => [b.start.x, ...b.spines.flatMap((s) => [s[0]!, s[2]!])]), ...status.lines.flatMap((l) => [l[0]!, l[2]!])],
    ys: [...plans.flatMap((b) => [b.start.y, ...b.spines.flatMap((s) => [s[1]!, s[3]!])]), ...status.lines.flatMap((l) => [l[1]!, l[3]!])],
    // The clocks of all stages leave their amplifiers side by side.
    crowded: [...gaps(nodes.filter((_, i) => PLAN.stages.includes(instances[i]!.name))), ...nodes.filter((_, i) => instances[i]!.name === 'clock_buffers').map((n): [number, number] => [n.x + n.w, n.x + n.w + 90])],
  }, effort.crossing);
  const offset = (net: number): number => cell.nets![net - 1]!.offset;
  const bundled: GeoWire[] = [];
  const taken = new Map<number, Lane[]>();
  /** For nets in a bundle between two stages: the short wire from the pin that drives it to the bundle. */
  const leaves = new Map<number, Lane>();
  const wireOf = (lane: Lane): GeoWire => ({ net: lane.net - 1, trits: [[offset(lane.net) + lane.first, lane.trits]], width: lane.trits, points: lane.points });

  const gather = status.lines.map((points): Lane => ({ net: 999_999, first: 0, trits: status.width, points }));
  gather.forEach((lane) => lattice.lay(lane));
  if (status.members.length > 0) {
    const trits = status.members.map(({ id, width }): [number, number] => [offset(id), width]);
    gather.forEach((lane) => bundled.push({ net: status.members[0]!.id - 1, trits, width: status.width, points: lane.points, bundle: PLAN.status.name }));
  }
  for (const member of status.members) {
    const lanes = gather.map((lane): Lane => ({ ...lane, net: member.id, trits: member.width }));
    for (const points of member.taps) {
      const tap: Lane = { net: member.id, first: 0, trits: member.width, points };
      lattice.lay(tap);
      lanes.push(tap);
    }
    taken.set(member.id, lanes);
  }

  plans.forEach((plan, index) => {
    const id = 1_000_000 + index;
    const spines = plan.spines.map((points): Lane => ({ net: id, first: 0, trits: plan.width, points }));
    spines.forEach((s) => lattice.lay(s));
    const before = lattice.lanes.length;
    lattice.connect({ id, anchors: [plan.start] }, [spines[1]!]);
    const whole = [...spines, ...lattice.lanes.slice(before)];
    const trits = plan.members.map(({ id: net, width }): [number, number] => [offset(net), width]);
    whole.forEach((lane) => bundled.push({ net: plan.members[0]!.id - 1, trits, width: plan.width, points: lane.points, bundle: plan.name }));
    for (const member of plan.members) {
      const lanes = whole.map((lane): Lane => ({ ...lane, net: member.id, trits: member.width }));
      for (const points of member.taps) {
        const tap: Lane = { net: member.id, first: 0, trits: member.width, points };
        lattice.lay(tap);
        lanes.push(tap);
      }
      leaves.set(member.id, lanes.at(-member.taps.length)!);
      taken.set(member.id, [...lanes, ...(taken.get(member.id) ?? [])]);
    }
  });

  const length = (list: readonly Anchor[]): number => Math.max(...list.map((a) => a.x)) - Math.min(...list.map((a) => a.x)) + Math.max(...list.map((a) => a.y)) - Math.min(...list.map((a) => a.y));
  const last = (net: { id: number }): number => (/^(CLK|RST|reset_buffer.*)$/.test(cell.nets![net.id - 1]!.name) ? 1 : 0);
  const widest = (list: readonly Anchor[]): number => Math.max(...list.map((a) => a.trits));
  const order = [...nets].sort((a, b) => last(a) - last(b) || widest(b.anchors) - widest(a.anchors) || length(a.anchors) - length(b.anchors));
  const lead = (net: (typeof nets)[number]): void => {
    const lanes = taken.get(net.id)?.slice();
    // The part that a stage bundle collects and the part above all stages are two wires until something joins them.
    if (lanes && gathered.has(net.id) && !net.anchors.some((a) => a.drives && !lanes.some((l) => endsAt(l.points, a.x, a.y)))) {
      joinStatus(lattice, net.id, lanes, gather, leaves.get(net.id));
    }
    const open = lanes ? net.anchors.filter((a) => !lanes.some((l) => endsAt(l.points, a.x, a.y))) : net.anchors;
    if (lanes ? open.length > 0 : open.length > 1) {
      lattice.connect({ id: net.id, anchors: open }, lanes ?? []);
    }
  };
  order.forEach(lead);
  // The first wires could not know where the later ones have to go, so each one looks for its way once more. Those that
  // still lie on each other go on one after the other, while the places they quarrel about get dearer from round to round.
  const again = (net: (typeof nets)[number]): void => {
    lattice.remove(net.id);
    lead(net);
  };
  for (let pass = 0; pass < effort.passes; pass++) {
    order.forEach(again);
  }
  const members = new Map<number, Set<number>>([[999_999, gathered], ...plans.map((plan, i): [number, Set<number>] => [1_000_000 + i, new Set(plan.members.map((m) => m.id))])]);
  const kin = (a: Lane, b: Lane): boolean =>
    a.net === b.net ? a.first < b.first + b.trits && b.first < a.first + a.trits : Boolean(members.get(a.net)?.has(b.net) || members.get(b.net)?.has(a.net));
  for (let round = 0; round < ROUNDS; round++) {
    const bad = lattice.quarrels(kin);
    if (bad.size === 0) {
      break;
    }
    for (const net of order.filter((n) => bad.has(n.id))) {
      if (lattice.clashes(net.id, kin)) {
        again(net);
      }
    }
    // Two wires that find no way out need the others to make room.
    if (round % STUCK === STUCK - 1) {
      order.forEach(again);
    }
  }

  trimStatus(gather, lattice.lanes);
  const wires = [...bundled, ...lattice.lanes.filter((lane) => lane.net < 999_999).map(wireOf)];
  return { w, h, ports, nodes, wires, bars: [], dots: dotsOf(wires) };
}

interface PlannedBundle {
  name: string;
  width: number;
  members: { id: number; width: number; taps: number[][] }[];
  /** The wires that collect the members at each end. */
  spines: [number[], number[]];
  /** Where the bundle leaves its first end. */
  start: Anchor;
}

/** The bundle that gathers the state of all stages: its lines, and the short wires from it to the pins of the units. */
function planStatus(nets: readonly { id: number; anchors: (Anchor & { part: string })[] }[], units: readonly GeoNode[]): { width: number; lines: number[][]; members: { id: number; width: number; taps: number[][] }[] } {
  const { y, right, units: names } = PLAN.status;
  const members: { id: number; width: number; taps: number[][] }[] = [];
  const lines = new Map<number, number>();
  for (const { id, anchors } of nets) {
    const source = anchors.find((a) => a.drives);
    const goals = anchors.filter((a) => names.includes(a.part) && !a.drives && (a.side === 'W' || a.side === 'N'));
    // The two units also talk to each other, which needs no way around the whole processor.
    if (!source || names.includes(source.part) || source.trits > NARROW || goals.length === 0 || goals.some((g) => g.trits !== source.trits)) {
      continue;
    }
    const taps = goals.map((goal) => {
      if (goal.side === 'N') {
        return [goal.x, y, goal.x, goal.y];
      }
      const x = Math.round(units.find((u) => Math.abs(u.x - goal.x) < 0.01)!.x - SPINE * 1.4);
      lines.set(x, Math.max(lines.get(x) ?? 0, goal.y));
      return [x, goal.y, goal.x, goal.y];
    });
    members.push({ id, width: source.trits, taps });
  }
  const left = Math.min(...lines.keys());
  return {
    width: members.reduce((sum, m) => sum + m.width, 0),
    members,
    lines: members.length === 0 ? [] : [[left, y, right, y], ...[...lines].map(([x, low]) => [x, y, x, low])],
  };
}

/** Shortens the line above the stages to where the last wire joins it. */
function trimStatus([line]: readonly Lane[], lanes: readonly Lane[]): void {
  if (line) {
    const y = line.points[1]!;
    const joints = lanes.filter((l) => l.net !== line.net).flatMap(({ points: p }) => [[p[0]!, p[1]!], [p.at(-2)!, p.at(-1)!]]).filter((end) => same(end[1]!, y));
    line.points[2] = Math.max(...joints.map((end) => end[0]!).filter((x) => x <= line.points[2]! + 0.01));
  }
}

/** Leads a wire from where a net enters its bundle between two stages up to the one that gathers the state. */
function joinStatus(lattice: Lattice, net: number, lanes: Lane[], gather: readonly Lane[], leaf: Lane | undefined): void {
  if (leaf) {
    const [x, y] = [leaf.points[2]!, leaf.points[3]!];
    const found = lattice.link({ x, y, side: 'E', first: 0, trits: leaf.trits, drives: true }, net, gather.map((g): Lane => ({ ...g, net, trits: leaf.trits })));
    if (found) {
      lanes.push(found);
    }
  }
}

function planBundle({ name, from, to, apart = 0 }: Bundle, nets: readonly { id: number; anchors: (Anchor & { part: string })[] }[]): PlannedBundle[] {
  const pairs = nets.flatMap(({ id, anchors }) => {
    const source = anchors.find((a) => a.drives && a.part === from);
    const goals = anchors.filter((a) => !a.drives && a.part === to && a.trits === source?.trits);
    return source && goals.length === 1 && source.trits <= NARROW ? [{ id, source, goal: goals[0]! }] : [];
  });
  // Pins on another side than most would need a second collector.
  const side = pairs[0]?.goal.side;
  const chosen = pairs.filter((p) => p.goal.side === side);
  if (chosen.length < 3) {
    return [];
  }
  chosen.sort((a, b) => a.source.y - b.source.y);
  const width = chosen.reduce((sum, p) => sum + p.source.trits, 0);
  const collect = (anchors: readonly Anchor[], far: number): number[] => {
    const [first] = anchors;
    const upright = first!.side === 'W' || first!.side === 'E';
    const line = upright ? first!.x + (first!.side === 'E' ? far : -far) : first!.y + (first!.side === 'S' ? far : -far);
    const along = anchors.map((a) => (upright ? a.y : a.x));
    const [low, high] = [Math.min(...along), Math.max(...along)];
    return upright ? [line, low, line, high] : [low, line, high, line];
  };
  const spines: [number[], number[]] = [collect(chosen.map((p) => p.source), SPINE), collect(chosen.map((p) => p.goal), SPINE + apart)];
  const tap = (a: Anchor, spine: readonly number[]): number[] => (a.side === 'W' || a.side === 'E' ? [a.x, a.y, spine[0]!, a.y] : [a.x, a.y, a.x, spine[1]!]);
  const members = chosen.map(({ id, source, goal }) => ({ id, width: source.trits, taps: [tap(source, spines[0]), reversed(tap(goal, spines[1]))] }));
  const middle = Math.floor(chosen.length / 2);
  const y = (chosen[middle - 1]!.source.y + chosen[middle]!.source.y) / 2;
  return [{ name, width, members, spines, start: { x: spines[0][0]!, y, side: 'E', first: 0, trits: width, drives: true } }];
}

/** The stretches from left to right between parts that stand side by side. */
function gaps(row: readonly GeoNode[]): [number, number][] {
  const sorted = [...row].sort((a, b) => a.x - b.x);
  return sorted.slice(1).map((node, i): [number, number] => [sorted[i]!.x + sorted[i]!.w, node.x]);
}

const reversed = ([x1, y1, x2, y2]: number[]): number[] => [x2!, y2!, x1!, y1!];

const same = (a: number, b: number): boolean => Math.abs(a - b) < 0.01;

const endsAt = (p: readonly number[], x: number, y: number): boolean => (same(p[0]!, x) && same(p[1]!, y)) || (same(p.at(-2)!, x) && same(p.at(-1)!, y));

/** Where a wire begins or ends in the middle of another wire of its net. */
function dotsOf(wires: readonly GeoWire[]): number[] {
  const dots: number[] = [];
  wires.forEach((wire, index) => {
    const p = wire.points;
    for (const [x, y] of [[p[0]!, p[1]!], [p.at(-2)!, p.at(-1)!]] as const) {
      const meets = wires.some((other) => {
        if (other === wire || other.net !== wire.net || other.bundle || endsAt(other.points, x, y)) {
          return false;
        }
        const q = other.points;
        for (let i = 2; i < q.length; i += 2) {
          if (x >= Math.min(q[i - 2]!, q[i]!) - 0.01 && x <= Math.max(q[i - 2]!, q[i]!) + 0.01 && y >= Math.min(q[i - 1]!, q[i + 1]!) - 0.01 && y <= Math.max(q[i - 1]!, q[i + 1]!) + 0.01) {
            return true;
          }
        }
        return false;
      });
      if (meets) {
        dots.push(index, x, y);
      }
    }
  });
  return dots;
}
