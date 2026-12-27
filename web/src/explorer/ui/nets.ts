import type { CellDto, PortDto } from '../../net/protocol';
import { LEVEL_UNKNOWN } from '../draw/palette';

export interface End {
  /** Position among the instances of the module. */
  index: number;
  name: string;
  title: string;
  port: string;
}

type Net = NonNullable<CellDto['nets']>[number];

/** What a wire of a module connects: parts that drive it, parts that read it, and pins of the module itself. */
export function ends(cell: CellDto, children: readonly CellDto[], roots: ArrayLike<number>, wire: ReadonlySet<number>): { drivers: End[]; readers: End[]; ports: PortDto[] } {
  const drivers: End[] = [];
  const readers: End[] = [];
  const nets = cell.nets!;
  const touches = (net: number, first: number, count: number): boolean => {
    for (let i = 0; i < count; i++) {
      if (wire.has(roots[nets[net]!.offset + first + i]!)) {
        return true;
      }
    }
    return false;
  };
  cell.instances!.forEach((instance, index) => {
    for (const port of children[index]!.ports) {
      if (instance.connections[port.name]?.some(([net, first, count]) => touches(net, first, count))) {
        const end: End = { index, name: instance.name, title: instance.title, port: port.name };
        if (port.direction !== 'in') {
          drivers.push(end);
        }
        if (port.direction !== 'out') {
          readers.push(end);
        }
      }
    }
  });
  return { drivers, readers, ports: cell.ports.filter((port) => touches(cell.portNets![port.name]!, 0, port.width)) };
}

/** The net that holds most trits of a wire. Among equals the one with a name that a person chose. */
export function mainNet(cell: CellDto, roots: ArrayLike<number>, wire: ReadonlySet<number>): Net {
  let best = cell.nets![0]!;
  let bestCount = 0;
  for (const net of cell.nets!) {
    let count = 0;
    for (let i = 0; i < net.width; i++) {
      count += wire.has(roots[net.offset + i]!) ? 1 : 0;
    }
    if (count > bestCount || (count > 0 && count === bestCount && best.name.includes('.') && !net.name.includes('.'))) {
      best = net;
      bestCount = count;
    }
  }
  return best;
}

const SIGNS = '-0+~!';

/** Levels as signs, highest trit first. */
export function levelText(levels: ArrayLike<number>, trits: readonly number[]): string {
  let text = '';
  for (let i = trits.length - 1; i >= 0; i--) {
    // Some wires of a block diagram have a level that nothing tells the page.
    text += levels[trits[i]!] === LEVEL_UNKNOWN ? '?' : (SIGNS[levels[trits[i]!]!] ?? '~');
  }
  return text;
}

/** The number that signs stand for, or null while a trit has no valid level. */
export function textValue(text: string): number | null {
  return /^[-0+]+$/.test(text) ? [...text].reduce((sum, sign) => sum * 3 + SIGNS.indexOf(sign) - 1, 0) : null;
}

/** Trits that stand in one line of a sheet: a word. */
const LINE = 18;

/** Spaces from the right, as in large decimal numbers: "0+- +00". */
export const inGroups = (signs: string): string => signs.replace(/(.)(?=(...)+$)/gsu, '$1 ');

/** Many trits in lines of a fixed length, highest first. The places depend on the number of trits only, never on their levels. */
export function tritLines(signs: string): string[] {
  const lines: string[] = [];
  for (let end = signs.length; end > 0; end -= LINE) {
    lines.unshift(inGroups(signs.slice(Math.max(0, end - LINE), end)));
  }
  return lines;
}
