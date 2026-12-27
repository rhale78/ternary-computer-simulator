import type { ElkExtendedEdge, ElkNode, ElkPort } from 'elkjs/lib/elk-api';
import type { CellDto } from '../../net/protocol';
import { buildNetlist, type Netlist } from './netlist';
import { familyOf, isCommutative, padOf, sideOf } from './outline';
import type { GeoBar, GeoNode, GeoWire, Outline, Pin, Side } from './types';

/** The part of ELK that is used here, so that tests and the worker can bring their own. */
export interface LayoutEngine {
  layout(graph: ElkNode): Promise<ElkNode>;
}

/** Drawing of the inside before the margin with the module's own pins is added. */
export interface Core {
  w: number;
  h: number;
  ports: Pin[];
  nodes: GeoNode[];
  wires: GeoWire[];
  bars: GeoBar[];
  dots: number[];
}

const SIDES: Record<Side, string> = { W: 'WEST', E: 'EAST', N: 'NORTH', S: 'SOUTH' };
const BAR_WIDTH = 5;

const OPTIONS: Record<string, string> = {
  'elk.algorithm': 'layered',
  'elk.direction': 'RIGHT',
  'elk.edgeRouting': 'ORTHOGONAL',
  'elk.portConstraints': 'FIXED_SIDE',
  'elk.padding': '[top=16,left=16,bottom=16,right=16]',
  'elk.spacing.nodeNode': '26',
  // Defaults are in ELK's units, which are much smaller than those of the drawing (see GRAIN), so nothing may be left to them.
  'elk.spacing.portPort': '11',
  'elk.spacing.edgeNode': '13',
  'elk.spacing.edgeEdge': '11',
  'elk.layered.spacing.nodeNodeBetweenLayers': '34',
  'elk.layered.spacing.edgeNodeBetweenLayers': '15',
  'elk.layered.spacing.edgeEdgeBetweenLayers': '11',
  'elk.layered.nodePlacement.strategy': 'NETWORK_SIMPLEX',
  'elk.layered.nodePlacement.favorStraightEdges': 'true',
  'elk.layered.crossingMinimization.greedySwitch.type': 'TWO_SIDED',
  'elk.layered.thoroughness': '12',
  'elk.separateConnectedComponents': 'false',
};

/** Above this many connections more rounds against crossings only cost time. */
const MANY = 90;
const FAST: Record<string, string> = { 'elk.layered.thoroughness': '5' };

/** Modules with a natural order from left to right that wires in both directions would hide: the five stages. */
const COLUMNS: Record<string, readonly (readonly string[])[]> = {
  Core: [
    ['predictor', 'return_point', 'fetch'],
    ['fetchDecode'],
    ['decode', 'registers'],
    ['decodeExecute', 'hazards'],
    ['x_loads', 'x_writes_rd', 'x_writes_base', 'commit', 'trap_now', 'execute', 'special', 'control', 'learn_now'],
    ['executeMemory'],
    ['memory'],
    ['memoryWriteback'],
    ['writeback'],
  ],
};

/** In such a module wires against the order of the list run back, and they are many, so they lie closer together. */
const ORDERED: Record<string, string> = {
  'elk.layered.cycleBreaking.strategy': 'MODEL_ORDER',
  'elk.layered.thoroughness': '1',
  'elk.spacing.edgeEdge': '8',
  'elk.spacing.edgeNode': '12',
  'elk.layered.spacing.edgeEdgeBetweenLayers': '8',
  'elk.layered.spacing.edgeNodeBetweenLayers': '12',
};
/** Smallest size of a part there. The drawing is so wide that a small stage could not show its name otherwise. */
const STAGE_WIDTH = 420;
const STAGE_HEIGHT = 300;
const MOST = 3.6;

/** Places the parts of a module with ELK: layers from left to right, wires at right angles. */
export async function arrange(
  cell: CellDto,
  children: ReadonlyMap<string, CellDto>,
  outlines: ReadonlyMap<string, Outline>,
  engine: LayoutEngine,
): Promise<Core> {
  const netlist = buildNetlist(cell, children);
  // ELK only accepts ports on a node that lies in another graph.
  const result = await engine.layout({ id: 'around', layoutOptions: { 'elk.algorithm': 'layered' }, children: [sized(toGraph(cell, children, outlines, netlist), GRAIN)] });
  return fromGraph(cell, netlist, sized(result.children![0]!, 1 / GRAIN));
}

/**
 * ELK moves pins to whole numbers. The box of a part and its inside must agree about the pins far better than that,
 * because the camera can come very close, so ELK gets the drawing in much smaller units.
 */
const GRAIN = 64;

/** The same graph in other units. */
function sized(node: ElkNode, factor: number): ElkNode {
  const times = (value: number | undefined): number | undefined => (value === undefined ? undefined : value * factor);
  const place = <T extends { x?: number; y?: number; width?: number; height?: number }>(box: T): T => {
    const result = { ...box };
    for (const key of ['x', 'y', 'width', 'height'] as const) {
      if (box[key] !== undefined) {
        result[key] = times(box[key]);
      }
    }
    return result;
  };
  const point = ({ x, y }: { x: number; y: number }): { x: number; y: number } => ({ x: x * factor, y: y * factor });
  const options = Object.entries(node.layoutOptions ?? {}).map(([key, value]) => [key, /spacing|padding/i.test(key) ? value.replace(/[\d.]+/g, (n) => String(Number(n) * factor)) : value]);
  return {
    ...place(node),
    ...(node.layoutOptions ? { layoutOptions: Object.fromEntries(options) } : {}),
    ...(node.ports ? { ports: node.ports.map(place) } : {}),
    ...(node.children ? { children: node.children.map((child) => sized(child, factor)) } : {}),
    ...(node.edges
      ? {
          edges: node.edges.map((edge) => ({
            ...edge,
            ...(edge.sections ? { sections: edge.sections.map((part) => ({ ...part, startPoint: point(part.startPoint), endPoint: point(part.endPoint), ...(part.bendPoints ? { bendPoints: part.bendPoints.map(point) } : {}) })) } : {}),
            ...(edge.junctionPoints ? { junctionPoints: edge.junctionPoints.map(point) } : {}),
          })),
        }
      : {}),
  };
}

function toGraph(cell: CellDto, children: ReadonlyMap<string, CellDto>, outlines: ReadonlyMap<string, Outline>, netlist: Netlist): ElkNode {
  const columns = COLUMNS[familyOf(cell.name)];
  const nodes: ElkNode[] = (cell.instances ?? []).map((instance, index) => {
    const outline = outlines.get(instance.cell)!;
    const free = isCommutative(children.get(instance.cell)!);
    const { kind } = children.get(instance.cell)!;
    // Box and inside keep their common shape, so a part may be shown at any size.
    const scale = columns && (kind === 'module' || kind === 'macro') ? Math.min(MOST, Math.max(1, STAGE_WIDTH / outline.w, STAGE_HEIGHT / outline.h)) : 1;
    return {
      id: `i${index}`,
      width: outline.w * scale,
      height: outline.h * scale,
      layoutOptions: { 'elk.portConstraints': free ? 'FIXED_SIDE' : 'FIXED_POS', 'elk.portAlignment.default': 'DISTRIBUTED' },
      ports: outline.pins.map((pin): ElkPort => ({
        id: `i${index}:${pin.port}`,
        width: 0,
        height: 0,
        ...(free ? {} : { x: pin.x * scale, y: pin.y * scale }),
        layoutOptions: { 'elk.port.side': SIDES[pin.side] },
      })),
    };
  });
  netlist.bars.forEach((bar, index) => {
    const pins = Math.max(bar.inputs.length, bar.outputs.length);
    nodes.push({
      id: `b${index}`,
      width: BAR_WIDTH,
      height: Math.max(20, (pins + 1) * 13),
      layoutOptions: { 'elk.portConstraints': 'FIXED_SIDE', 'elk.portAlignment.default': 'DISTRIBUTED' },
      ports: [
        ...bar.inputs.map((port): ElkPort => ({ id: `b${index}:${port}`, width: 0, height: 0, layoutOptions: { 'elk.port.side': 'WEST' } })),
        ...bar.outputs.map((port): ElkPort => ({ id: `b${index}:${port}`, width: 0, height: 0, layoutOptions: { 'elk.port.side': 'EAST' } })),
      ],
    });
  });
  if (columns) {
    const ranks = ranksOf(cell, netlist, columns);
    nodes.sort((a, b) => ranks.get(a.id)! - ranks.get(b.id)!);
  }
  const isDie = cell.ports.every((port) => padOf(port.name, cell));
  return {
    id: 'root',
    layoutOptions: { ...OPTIONS, ...(netlist.links.length > MANY ? FAST : {}), ...(columns ? ORDERED : {}), ...(isDie ? { 'elk.portConstraints': 'FIXED_ORDER' } : {}) },
    children: nodes,
    ports: cell.ports.map((port) => {
      const side = sideOf(port, cell);
      // ELK counts clockwise.
      const at = (padOf(port.name, cell)?.at ?? 0) * (side === 'N' || side === 'E' ? 1 : -1) + 100;
      return { id: `root:${port.name}`, width: 0, height: 0, layoutOptions: { 'elk.port.side': SIDES[side], ...(isDie ? { 'elk.port.index': String(at) } : {}) } };
    }),
    edges: netlist.links.map((link, index): ElkExtendedEdge => ({
      id: `e${index}`,
      sources: [`${link.from.node}:${link.from.port}`],
      targets: [`${link.to.node}:${link.to.port}`],
    })),
  };
}

/** Place of every part and bar in the order from left to right. A bar belongs right behind what feeds it. */
function ranksOf(cell: CellDto, netlist: Netlist, columns: readonly (readonly string[])[]): ReadonlyMap<string, number> {
  const ranks = new Map<string, number>();
  cell.instances!.forEach(({ name }, i) => {
    const column = columns.findIndex((names) => names.includes(name));
    ranks.set(`i${i}`, column < 0 ? columns.length / 2 : column);
  });
  const rank = (id: string): number => {
    let found = ranks.get(id);
    if (found === undefined) {
      ranks.set(id, -0.5);
      found = 0.1 + Math.max(-0.5, ...netlist.links.filter((l) => l.to.node === id && l.from.node !== 'root').map((l) => rank(l.from.node)));
      ranks.set(id, found);
    }
    return found;
  };
  netlist.bars.forEach((_, i) => rank(`b${i}`));
  return ranks;
}

function fromGraph(cell: CellDto, netlist: Netlist, graph: ElkNode): Core {
  const widths = new Map(cell.ports.map((p) => [p.name, p.width]));
  const nodes: GeoNode[] = [];
  const bars: GeoBar[] = [];
  for (const node of graph.children ?? []) {
    const box = { x: node.x!, y: node.y!, w: node.width!, h: node.height! };
    const index = Number(node.id.slice(1));
    if (node.id.startsWith('b')) {
      bars[index] = { ...box, kind: netlist.bars[index]!.kind, net: netlist.bars[index]!.net };
    } else {
      nodes[index] = { ...box, instance: index, pins: (node.ports ?? []).map((port) => toPin(port, box.w, box.h, 0)) };
    }
  }
  for (const link of netlist.links) {
    for (const end of [link.from, link.to]) {
      if (end.node.startsWith('i')) {
        nodes[Number(end.node.slice(1))]!.pins.find((p) => p.port === end.port)!.width = link.width;
      }
    }
  }
  const wires: GeoWire[] = [];
  const dots: number[] = [];
  for (const edge of graph.edges ?? []) {
    const index = Number(edge.id.slice(1));
    const link = netlist.links[index]!;
    const points: number[] = [];
    for (const section of edge.sections ?? []) {
      points.push(section.startPoint.x, section.startPoint.y);
      section.bendPoints?.forEach((p) => points.push(p.x, p.y));
      points.push(section.endPoint.x, section.endPoint.y);
    }
    wires[index] = { net: link.net, trits: link.trits, width: link.width, points };
    edge.junctionPoints?.forEach((p) => {
      if (!hasDot(dots, p.x, p.y)) {
        dots.push(index, p.x, p.y);
      }
    });
  }
  const w = graph.width!;
  const h = graph.height!;
  const ports = (graph.ports ?? []).map((port) => ({ ...toPin(port, w, h, 0), width: widths.get(port.id.slice(5))! }));
  return { w, h, ports, nodes, wires, bars, dots };
}

function hasDot(dots: number[], x: number, y: number): boolean {
  for (let i = 0; i < dots.length; i += 3) {
    if (Math.abs(dots[i + 1]! - x) < 0.01 && Math.abs(dots[i + 2]! - y) < 0.01) {
      return true;
    }
  }
  return false;
}

function toPin(port: ElkPort, w: number, h: number, width: number): Pin {
  const x = port.x!;
  const y = port.y!;
  const side: Side = x <= 0.01 ? 'W' : x >= w - 0.01 ? 'E' : y <= h / 2 ? 'N' : 'S';
  return { port: port.id.slice(port.id.indexOf(':') + 1), side, x, y, width };
}
