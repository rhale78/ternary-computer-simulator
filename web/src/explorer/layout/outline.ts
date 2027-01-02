import type { CellDto, PortDto } from '../../net/protocol';
import type { Outline, Pin, Side } from './types';

/** Space between neighbouring pins of a box. */
export const PIN_PITCH = 13;

/** Gates whose inputs may change places, because the result stays the same. */
const COMMUTATIVE = new Set(['min', 'max', 'nmin', 'nmax', 'sum', 'cons', 'any', 'mul', 'same', 'and', 'or', 'nand', 'nor', 'xor', 'xnor']);

export const isCommutative = (cell: CellDto): boolean => cell.kind === 'gate' && COMMUTATIVE.has(cell.symbol ?? '');

const pin = (port: PortDto, side: Side, x: number, y: number): Pin => ({ port: port.name, side, x, y, width: port.width });

/**
 * Pads of the dies on the board, on each side from left to right or from top to bottom. They follow the legs of the
 * package, so that the bond wires do not cross.
 */
const PADS: Record<string, Partial<Record<Side, string>>> = {
  T18: { W: 'CFLUSH HOLD IRQ CDROP VEC', N: 'CFG STOP STOPPED', E: 'SPACE CODE RETIRE SIZE HALTED HLDA LENT A D READY RW', S: 'CLK RST' },
  MemoryController: { N: 'WAITS', E: 'ROW0 ROW1 ROW2 TO_BANKS FROM_BANKS RAM ROM VIDEO UPPER READ WRITE', S: 'CLK RST', W: 'SPACE SIZE RW A D READY' },
  SystemController: { W: 'XI BUTTON XO', N: 'DROP_DISK DROP_NETWORK SEL_NETWORK SEL_COUNTERS FLUSH_HOST DROP_BLOCKS SEL_PINS', E: 'SPACE RESET CDROP CLK A REG RW CFLUSH SEL_BLOCKS', S: 'SEL_HOST SEL_TIMER SEL_INTERRUPTS SEL_DISK PORT_RW SEL_INTERRUPTS2 SEL_SOUND SEL_MATH SEL_SYSTEM SEL_KEYBOARD SEL_CLOCK SEL_VIDEO SEL_WATCH SEL_BINARY SEL_SERIAL SEL_MOUSE' },
  InterruptController: { N: 'IRQ VEC D REG RW READY SELECT CLK RST', S: 'IRQ_IN VEC_IN LINE SECOND' },
  Timer: { N: 'D REG RW READY SELECT CLK RST', S: 'TICK' },
  RealTimeClock: { N: 'D REG RST RW READY SELECT CLK', S: 'RANG' },
  MathChip: { N: 'RST CLK SELECT READY RW POWER', W: 'DONE', S: 'REG D' },
  BusWatcher: { N: 'D REG CLK SPACE SELECT', W: 'RST READY LENT CODE IRQ SIZE', S: 'A RETIRE HALTED', E: 'RW' },
  BinaryChip: { N: 'D REG RW SELECT READY CLK RST' },
  HostBridge: { N: 'CLK D FLUSH REG RW SELECT READY RST', W: 'IRQ' },
  SerialPort: { N: 'REG READY RW SELECT CLK RST D', S: 'RX SENSE TX RATE IRQ' },
  DiskController: { N: 'SELECT REG A HLDA_IN SIZE ACTIVE DROP CLK D RW RST READY', W: 'HALTED IRQ HOLD_OUT HOLD_IN HLDA_OUT LENT' },
  InputController: { N: 'RST CLK D SEL_MOUSE REG SEL_KEYBOARD READY', W: 'RW IRQ_MOUSE', S: 'IRQ_KEYBOARD' },
  SystemPort: { N: 'SEL_SOUND SEL_SYSTEM CLK REG READY LEFT RST RW', S: 'D RIGHT' },
  NetworkPort: { N: 'READY RW CLK HLDA_IN', W: 'TX SIZE A HLDA_OUT LENT TX_ON HOLD_OUT HOLD_IN', S: 'RX_ON RST STATION D IRQ RX DROP', E: 'REG SELECT' },
  Counters: { W: 'RST D REG RW READY SELECT CLK', E: 'OUT IN', S: 'IRQ' },
  BlockMover: { W: 'SELECT LENT HOLD_IN HLDA_IN REG SIZE RW A', N: 'READY', E: 'RST DROP HLDA_OUT HOLD_OUT CLK', S: 'D DONE' },
  GeneralPins: { W: 'D SELECT RW REG READY CLK RST', E: 'A DRIVES_A DRIVES_B B', S: 'IRQ' },
  RamChip: { W: 'ROW D Q SELECT READ WRITE' },
  UpperRamChip: { E: 'ROW D Q SELECT READ WRITE' },
  RomChip: { W: 'ROW0 ROW1 ROW2 Q0 Q1 Q2 SELECT READ' },
  VideoChip: { W: 'ROW0 ROW1 ROW2 BANK_D Q0 Q1 Q2 BANK_SELECT READ WRITE', E: 'RED GREEN BLUE SYNC', S: 'SELECT REG READY D RW RST SLOT CLK' },
  PinHeader: { W: 'A DRIVES_A DRIVES_B B OUT IN' },
};

/** Place of a pad on its side of the die, or null for a cell that is no chip. */
export function padOf(port: string, cell: CellDto): { side: Side; at: number } | null {
  for (const [side, names] of Object.entries(PADS[familyOf(cell.name)] ?? {})) {
    const at = names.split(' ').indexOf(port);
    if (at >= 0) {
      return { side: side as Side, at };
    }
  }
  return null;
}

/** Cells that are built in several ways, for example with other adders, are drawn the same way. */
export const familyOf = (name: string): string => name.replace(/^((?:TERN1|T18|Core)(?:Fast)?(?:Small)?)Guard/, '$1').replace(/(Fast)?(Small)?(EveryGate)?$/, '');

/** Inputs west, outputs east, control north, clock and reset south. */
export function sideOf(port: PortDto, cell: CellDto): Side {
  const pad = padOf(port.name, cell);
  if (pad) {
    return pad.side;
  }
  if (port.direction !== 'in') {
    return 'E';
  }
  if (port.role === 'clock' || port.name === 'CLK' || port.name === 'RST') {
    return 'S';
  }
  if (port.role === 'control') {
    const inputs = cell.ports.filter((p) => p.direction === 'in' && p.role !== 'clock' && p.name !== 'RST');
    const control = inputs.filter((p) => p.role === 'control').length;
    // A box with nothing but control inputs, or with very many of them, reads better from the left.
    return control === inputs.length || control > 12 ? 'W' : 'N';
  }
  return 'W';
}

/** Outline of everything except modules, whose shape follows from their inside. */
export function leafOutline(cell: CellDto): Outline {
  switch (cell.kind) {
    case 'gate':
      return gateOutline(cell);
    case 'flop':
      return flopOutline(cell);
    case 'tristate':
      return {
        w: 48,
        h: 36,
        pins: cell.ports.map((p) => (p.name === 'EN' ? pin(p, 'N', 22, 0) : p.direction === 'in' ? pin(p, 'W', 0, 18) : pin(p, 'E', 48, 18))),
      };
    case 'const': {
      const w = 16 + String(cell.value ?? 0).length * 7;
      return { w, h: 18, pins: cell.ports.map((p) => pin(p, 'E', w, 9)) };
    }
    case 'passive':
      return passiveOutline(cell);
    default:
      return boxOutline(cell);
  }
}

function gateOutline(cell: CellDto): Outline {
  const inputs = cell.ports.filter((p) => p.direction === 'in');
  const output = cell.ports.find((p) => p.direction !== 'in')!;
  const select = cell.symbol === 'mux3' || cell.symbol === 'mux2' || cell.symbol === 'gate0' ? inputs[0]! : null;
  const west = inputs.filter((p) => p !== select);
  const w = select ? 48 : west.length === 1 ? 50 : 62;
  const h = west.length === 1 ? 34 : (west.length + 1) * (select ? 17 : 15);
  const pins = west.map((p, i) => pin(p, 'W', 0, (h * (i + 1)) / (west.length + 1)));
  if (select) {
    pins.unshift(pin(select, 'N', w / 2, 0));
  }
  pins.push(pin(output, 'E', w, h / 2));
  return { w, h, pins };
}

function flopOutline(cell: CellDto): Outline {
  const w = 84;
  const h = 48;
  const place: Record<string, [Side, number, number]> = {
    D: ['W', 0, 17],
    EN: ['N', 58, 0],
    CLK: ['S', 24, h],
    RST: ['S', 62, h],
    Q: ['E', w, 17],
  };
  return { w, h, pins: cell.ports.map((p) => pin(p, ...(place[p.name] ?? ['W', 0, 40]))) };
}

function passiveOutline(cell: CellDto): Outline {
  if (cell.ports.length > 2) {
    return boxOutline(cell);
  }
  const w = 46;
  const h = 26;
  return { w, h, pins: cell.ports.map((p, i) => pin(p, i === 0 ? 'W' : 'E', i === 0 ? 0 : w, h / 2)) };
}

/** A plain box, for macro parts. */
function boxOutline(cell: CellDto): Outline {
  const sides: Record<Side, PortDto[]> = { W: [], E: [], N: [], S: [] };
  for (const port of cell.ports) {
    sides[sideOf(port, cell)].push(port);
  }
  const w = Math.max(96, cell.title.length * 6 + 24, (Math.max(sides.N.length, sides.S.length) + 1) * 26);
  const h = Math.max(64, (Math.max(sides.W.length, sides.E.length) + 1) * PIN_PITCH + 16);
  const pins: Pin[] = [];
  for (const side of ['W', 'E', 'N', 'S'] as const) {
    sides[side].forEach((port, i) => {
      const along = (i + 1) / (sides[side].length + 1);
      pins.push(side === 'W' || side === 'E' ? pin(port, side, side === 'W' ? 0 : w, h * along) : pin(port, side, w * along, side === 'N' ? 0 : h));
    });
  }
  return { w, h, pins };
}
