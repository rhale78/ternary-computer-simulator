import type { ElkNode } from 'elkjs/lib/elk-api';
import type { LayoutEngine } from '../../explorer/layout/arrange';
import { JOINT, type Circuit } from './circuit';
import { Draft } from './draft';
import { snap } from './edit';
import { INPUTS, OUTPUTS, type PartLibrary, type Side } from './library';
import { Netlist } from './nets';

const SIDE_NAMES: Record<Side, string> = { E: 'EAST', S: 'SOUTH', W: 'WEST', N: 'NORTH' };

const OPTIONS: Record<string, string> = {
  'elk.algorithm': 'layered',
  'elk.direction': 'RIGHT',
  'elk.edgeRouting': 'ORTHOGONAL',
  'elk.spacing.nodeNode': '40',
  'elk.spacing.edgeNode': '20',
  'elk.spacing.edgeEdge': '10',
  'elk.layered.spacing.nodeNodeBetweenLayers': '60',
  'elk.layered.spacing.edgeNodeBetweenLayers': '20',
  'elk.layered.spacing.edgeEdgeBetweenLayers': '10',
  'elk.layered.nodePlacement.strategy': 'NETWORK_SIMPLEX',
  'elk.layered.nodePlacement.favorStraightEdges': 'true',
  'elk.layered.considerModelOrder.strategy': 'PREFER_EDGES',
};

/** Inputs stand at the left edge and outputs at the right one, where their names have room. */
function columnOf(type: string): Record<string, string> {
  if (INPUTS.has(type) || type === 'clock' || type === 'frompin') {
    return { 'elk.layered.layering.layerConstraint': 'FIRST' };
  }
  return OUTPUTS.has(type) || type === 'topin' ? { 'elk.layered.layering.layerConstraint': 'LAST' } : {};
}

/** Arranges the parts from left to right in the direction of the signals and draws all wires again. Labels stay. */
export async function tidyUp(circuit: Circuit, library: PartLibrary, engine: LayoutEngine): Promise<Circuit> {
  const parts = circuit.parts.filter((part) => part.type !== JOINT && part.type !== 'text').sort((a, b) => a.y - b.y || a.x - b.x);
  if (parts.length === 0) {
    return circuit;
  }
  const nets = new Netlist(circuit, library).nets
    .map((net) => net.pins.filter(({ end }) => end.pin !== 'J'))
    .filter((pins) => pins.length > 1)
    .map((pins) => [...pins].sort((a, b) => Number(b.pin.direction === 'out') - Number(a.pin.direction === 'out')));
  const graph: ElkNode = {
    id: 'bench',
    layoutOptions: OPTIONS,
    children: parts.map((part) => {
      const { w, h, pins } = library.shape(part);
      return {
        id: String(part.id),
        width: w,
        height: h,
        layoutOptions: { 'elk.portConstraints': 'FIXED_POS', ...columnOf(part.type) },
        ports: pins.map((pin) => ({ id: `${part.id}.${pin.name}`, x: pin.x, y: pin.y, width: 0, height: 0, layoutOptions: { 'elk.port.side': SIDE_NAMES[pin.side] } })),
      };
    }),
    edges: nets.flatMap(([first, ...others], n) =>
      others.map((other, i) => ({ id: `${n}:${i}`, sources: [`${first!.end.part}.${first!.end.pin}`], targets: [`${other.end.part}.${other.end.pin}`] })),
    ),
  };
  const laid = await engine.layout(graph);
  const places = new Map(laid.children!.map((node) => [Number(node.id), { x: node.x ?? 0, y: node.y ?? 0 }]));
  const old = { x: Math.min(...parts.map((part) => part.x)), y: Math.min(...parts.map((part) => part.y)) };
  const now = { x: Math.min(...[...places.values()].map((at) => at.x)), y: Math.min(...[...places.values()].map((at) => at.y)) };
  const draft = new Draft(circuit, library);
  draft.wires.clear();
  for (const part of circuit.parts) {
    const place = places.get(part.id);
    if (part.type === JOINT) {
      draft.parts.delete(part.id);
    } else if (place) {
      draft.parts.set(part.id, { ...part, x: snap(place.x - now.x + old.x), y: snap(place.y - now.y + old.y) });
    }
  }
  // All wires are laid on one map: connecting them one by one would draw the bench anew for each.
  const wires = nets.flatMap(([first, ...others]) => others.map((other) => draft.addWire(first!.end, other.end, []).id));
  draft.reroute(new Set(wires));
  draft.settle();
  return draft.done();
}
