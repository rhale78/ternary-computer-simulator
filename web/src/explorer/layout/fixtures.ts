import type { CellDto, CellKind, InstanceDto, NetRole, NetSlice, PortDto } from '../../net/protocol';

/** Small hand-made designs for the tests. */

const NO_TOTALS = { gates: 1, flops: 0, transistors: 8 };

function port(name: string, direction: PortDto['direction'], width = 1, role: NetRole = 'data', binary = false): PortDto {
  return { name, direction, width, role, binary };
}

function leaf(name: string, kind: CellKind, ports: PortDto[], extra: Partial<CellDto> = {}): CellDto {
  return { name, title: name, summary: '', doc: '', kind, ports, totals: NO_TOTALS, ...extra };
}

export const gate = (name: string, symbol: string, inputs: string[], selects: string[] = []): CellDto =>
  leaf(
    name,
    'gate',
    [...inputs.map((i) => port(i, 'in', 1, selects.includes(i) ? 'control' : 'data', selects.includes(i))), port('Y', 'out')],
    { symbol, inputs },
  );

export const SUM = gate('SUM', 'sum', ['A', 'B']);
export const CONS = gate('CONS', 'cons', ['A', 'B']);
export const ANY = gate('ANY', 'any', ['A', 'B']);
export const STI = gate('STI', 'inverter', ['A']);
export const MUX3 = gate('MUX3', 'mux3', ['S', 'N', 'Z', 'P']);
export const MUX2 = gate('MUX2', 'mux2', ['S', 'A', 'B'], ['S']);
export const DFF = leaf('DFFE', 'flop', [
  port('D', 'in'),
  port('EN', 'in', 1, 'control', true),
  port('CLK', 'in', 1, 'clock'),
  port('Q', 'out'),
]);
export const TBUF = leaf('TBUF', 'tristate', [port('EN', 'in', 1, 'control', true), port('A', 'in'), port('Y', 'out')]);

type Wire = NetSlice[];

/** Builds a module the way ModuleBuilder does on the server. */
export class Sketch {
  private readonly nets: NonNullable<CellDto['nets']> = [];
  private readonly ports: PortDto[] = [];
  private readonly portNets: Record<string, number> = {};
  private readonly instances: InstanceDto[] = [];
  private readonly aliases: { target: Wire; source: Wire }[] = [];
  private offset = 0;

  constructor(private readonly name: string) {}

  net(name: string, width = 1, role: NetRole = 'data'): Wire {
    const id = this.nets.length;
    this.nets.push({ id, name, width, role, binary: false, offset: this.offset });
    this.offset += width;
    return [[id, 0, width]];
  }

  input(name: string, width = 1, role: NetRole = 'data'): Wire {
    return this.addPort(name, 'in', width, role);
  }

  output(name: string, source: Wire, role: NetRole = 'data'): void {
    const target = this.addPort(name, 'out', source.reduce((sum, slice) => sum + slice[2], 0), role);
    this.aliases.push({ target, source });
  }

  add(cell: CellDto, name: string, connections: Record<string, Wire>): Record<string, Wire> {
    const all: Record<string, Wire> = {};
    for (const p of cell.ports) {
      all[p.name] = connections[p.name] ?? this.net(`${name}.${p.name}`, p.width, p.role);
    }
    this.instances.push({ name, cell: cell.name, title: cell.title, kind: cell.kind, connections: all });
    return all;
  }

  build(extra: Partial<CellDto> = {}): CellDto {
    return leaf(this.name, 'module', this.ports, {
      nets: this.nets,
      portNets: this.portNets,
      instances: this.instances,
      aliases: this.aliases,
      ...extra,
    });
  }

  private addPort(name: string, direction: PortDto['direction'], width: number, role: NetRole): Wire {
    const wire = this.net(name, width, role);
    this.ports.push(port(name, direction, width, role));
    this.portNets[name] = wire[0]![0];
    return wire;
  }
}

export const trit = (wire: Wire, index: number): Wire => part(wire, index, 1);

export function part(wire: Wire, offset: number, width: number): Wire {
  const result: Wire = [];
  let skip = offset;
  let need = width;
  for (const [net, start, count] of wire) {
    if (skip >= count) {
      skip -= count;
      continue;
    }
    const take = Math.min(count - skip, need);
    result.push([net, start + skip, take]);
    need -= take;
    skip = 0;
    if (need === 0) {
      break;
    }
  }
  return result;
}

function fullAdder(): CellDto {
  const s = new Sketch('FullAdder');
  const a = s.input('A');
  const b = s.input('B');
  const carry = s.input('CIN');
  const first = s.add(SUM, 'half', { A: a, B: b })['Y']!;
  const both = s.add(CONS, 'both', { A: a, B: b })['Y']!;
  const sum = s.add(SUM, 'sum', { A: first, B: carry })['Y']!;
  const again = s.add(CONS, 'again', { A: first, B: carry })['Y']!;
  const out = s.add(ANY, 'carry', { A: both, B: again })['Y']!;
  s.output('S', sum);
  s.output('COUT', out);
  return s.build({ title: 'Full adder' });
}

function ripple(width: number): CellDto {
  const s = new Sketch(`Ripple${width}`);
  const a = s.input('A', width);
  const b = s.input('B', width);
  let carry = s.input('CIN');
  const sums: Wire = [];
  for (let i = 0; i < width; i++) {
    const fa = s.add(FULL_ADDER, `fa${i}`, { A: trit(a, i), B: trit(b, i), CIN: carry });
    sums.push(...fa['S']!);
    carry = fa['COUT']!;
  }
  s.output('S', sums);
  s.output('COUT', carry);
  return s.build({ title: 'Ripple adder' });
}

function vector(cell: CellDto, width: number, shared: string[]): CellDto {
  const s = new Sketch(`${cell.name}x${width}`);
  const wires: Record<string, Wire> = {};
  for (const p of cell.ports.filter((q) => q.direction === 'in')) {
    wires[p.name] = s.input(p.name, shared.includes(p.name) ? 1 : width, p.role);
  }
  const outputs: Wire = [];
  for (let i = 0; i < width; i++) {
    const connections = Object.fromEntries(Object.entries(wires).map(([k, w]) => [k, shared.includes(k) ? w : trit(w, i)]));
    const made = s.add(cell, `t${i}`, connections);
    outputs.push(...made[cell.ports.at(-1)!.name]!);
  }
  s.output(cell.ports.at(-1)!.name, outputs);
  return s.build({ title: `${cell.title} × ${width}`, vectorOf: cell.name });
}

function datapath(): CellDto {
  const s = new Sketch('Datapath');
  const data = s.input('IN', 9);
  const pick = s.input('PICK', 1, 'control');
  const load = s.input('LOAD', 1, 'control');
  const drive = s.input('DRIVE', 1, 'control');
  const clock = s.input('CLK', 1, 'clock');
  const back = s.net('accumulator', 9);
  const chosen = s.add(MUX2_9, 'choose', { S: pick, A: data, B: back })['Y']!;
  const sum = s.add(RIPPLE9, 'adder', { A: back, B: chosen, CIN: trit(data, 0) });
  s.add(DFF_9, 'register', { D: sum['S']!, EN: load, CLK: clock, Q: back });
  const high = s.add(STI, 'invert', { A: trit(back, 8) })['Y']!;
  const bus = s.net('bus', 9);
  s.add(TBUF_9, 'drive1', { EN: drive, A: back, Y: bus });
  s.add(TBUF_9, 'drive2', { EN: pick, A: [...part(data, 0, 5), ...part(chosen, 5, 4)], Y: bus });
  s.output('BUS', bus);
  s.output('SIGN', high, 'flag');
  s.output('SWAPPED', [...part(back, 4, 5), ...part(back, 0, 4)]);
  return s.build({ title: 'Accumulator' });
}

/** The nine columns of the processor, with more wires running back than forward and split buses, as forwarding and stalls have them. */
function core(): CellDto {
  const s = new Sketch('Core');
  const names = ['writeback', 'memory', 'execute', 'decode', 'fetch', 'memoryWriteback', 'executeMemory', 'decodeExecute', 'fetchDecode'];
  const order = ['fetch', 'fetchDecode', 'decode', 'decodeExecute', 'execute', 'executeMemory', 'memory', 'memoryWriteback', 'writeback'];
  const out = Object.fromEntries(names.map((name) => [name, s.net(name, 3)]));
  const clock = s.input('CLK', 1, 'clock');
  for (const name of names) {
    const at = order.indexOf(name);
    s.add(STAGE, name, { A: trit(out[order[at - 1] ?? 'execute']!, 0), B: trit(out[order[at + 2] ?? 'writeback']!, 1), C: trit(out[order[at + 4] ?? 'writeback']!, 2), CLK: clock, Y: out[name]! });
  }
  s.output('OUT', out['writeback']!);
  return s.build();
}

export const FULL_ADDER = fullAdder();
export const RIPPLE9 = ripple(9);
export const MUX2_9 = vector(MUX2, 9, ['S']);
export const MUX3_18 = vector(MUX3, 18, ['S']);
export const DFF_9 = vector(DFF, 9, ['EN', 'CLK']);
export const TBUF_9 = vector(TBUF, 9, ['EN']);
export const DATAPATH = datapath();
/** A small box, as a stage with little in it is. */
export const STAGE = leaf('STAGE', 'macro', [port('A', 'in'), port('B', 'in'), port('C', 'in'), port('CLK', 'in', 1, 'clock'), port('Y', 'out', 3)]);
export const CORE = core();

export const ALL = [
  SUM, CONS, ANY, STI, MUX3, MUX2, DFF, TBUF, FULL_ADDER, RIPPLE9, MUX2_9, MUX3_18, DFF_9, TBUF_9, DATAPATH, STAGE, CORE,
];

export const byName = (name: string): Promise<CellDto> => {
  const cell = ALL.find((c) => c.name === name);
  return cell ? Promise.resolve(cell) : Promise.reject(new Error(`No fixture called ${name}.`));
};
