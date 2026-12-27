import { signalOf, WIRES, type Wire } from './drawing';
import { shown, type Moment, type Write } from './moment';

/** A name written in the drawing. */
export interface Label {
  x: number;
  y: number;
  text: string;
  /** Height of the letters in units of the drawing. Short lines get small ones, which appear when the camera comes closer. */
  size?: number;
  /** Written upwards, for the narrow gaps between a block and a stage register. */
  turned?: boolean;
  /** Only when a long value has pushed the name out of its usual place. */
  spare?: boolean;
}

export interface Line {
  /** In plain words, as on the card. */
  name: string;
  from: string;
  to: string;
  labels: readonly Label[];
}

const FETCH_DECODE = 'the register between Fetch and Decode';
const DECODE_EXECUTE = 'the register between Decode and Execute';
const EXECUTE_MEMORY = 'the register between Execute and Memory';
const MEMORY_WRITEBACK = 'the register between Memory and Writeback';
const PC_SELECTOR = 'the selector in front of the PC';
const label = (x: number, y: number, text: string, size?: number): Label => ({ x, y, text, size });
const spare = (x: number, y: number, text: string): Label => ({ x, y, text, spare: true });
const turned = (x: number, y: number, text: string, size: number): Label => ({ x, y, text, size, turned: true });

/** Name, ends and label of every line of the drawing, by its id. */
export const LINES: Readonly<Record<string, Line>> = {
  // Fetch
  'next-loop': { name: 'next address', from: 'the adder of the PC', to: PC_SELECTOR, labels: [label(19, 310, 'next')] },
  'next-bar': { name: 'next address', from: 'the adder of the PC', to: FETCH_DECODE, labels: [label(22, 484, 'next address'), spare(22, 502, 'next address')] },
  'mux-pc': { name: 'new PC', from: PC_SELECTOR, to: 'the PC', labels: [label(110, 232, 'new PC')] },
  'pc-bar': { name: 'address of the instruction', from: 'the PC', to: FETCH_DECODE, labels: [turned(197.3, 256, 'address', 6.5)] },
  'pc-adder': { name: 'address of the instruction', from: 'the PC', to: 'the adder of the PC', labels: [label(75, 305, 'address')] },
  'pc-cache': { name: 'address to read', from: 'the PC, or the address that is still being read', to: 'the instruction cache and the bus', labels: [label(153.5, 340, 'address', 11)] },
  length: { name: 'length of the instruction', from: 'the top trit of its first tryte', to: 'the adder of the PC', labels: [label(95, 380, 'length')] },
  instruction: { name: 'instruction', from: 'the instruction cache or the bus', to: FETCH_DECODE, labels: [turned(198, 423, 'instruction', 6)] },
  // Decode
  'to-decoder': { name: 'instruction', from: FETCH_DECODE, to: 'the decoder', labels: [turned(226, 91, 'instruction', 6)] },
  'next-predictor': { name: 'next address', from: FETCH_DECODE, to: 'the predictor', labels: [label(222, 204, 'next')] },
  'to-constant': { name: 'trytes of the constant', from: FETCH_DECODE, to: 'the constant unit, which makes a word of them', labels: [label(223, 265, 'trytes')] },
  'constant-predictor': { name: 'jump distance', from: 'the constant unit', to: 'the predictor', labels: [label(305, 247, 'distance')] },
  guess: { name: 'guessed address', from: 'the predictor', to: PC_SELECTOR, labels: [label(232, 174, 'guessed address')] },
  read1: { name: 'number of the first register', from: 'the instruction, by way of the decoder', to: 'the registers, first read port', labels: [label(221.5, 332, 'number', 10.5)] },
  read2: { name: 'number of the second register', from: 'the instruction, by way of the decoder', to: 'the registers, second read port', labels: [label(221.5, 394, 'number', 10.5)] },
  'constant-bar': { name: 'constant', from: 'the constant unit', to: DECODE_EXECUTE, labels: [turned(427.3, 266, 'constant', 6.5)] },
  'a-bar': { name: 'operand A', from: 'the registers, first read port', to: DECODE_EXECUTE, labels: [turned(427.3, 332, 'operand A', 6.5)] },
  'b-bar': { name: 'operand B', from: 'the registers, second read port', to: DECODE_EXECUTE, labels: [turned(427.3, 394, 'operand B', 6.5)] },
  'control-bar': { name: 'control lines', from: 'the decoder', to: DECODE_EXECUTE, labels: [turned(428.3, 91, 'control lines', 5)] },
  // Execute
  'next-branch': { name: 'next address', from: DECODE_EXECUTE, to: 'the jump decision, and to memory when a call saves it', labels: [label(458, 208, 'next address'), spare(458, 226, 'next address')] },
  constant: { name: 'constant', from: DECODE_EXECUTE, to: 'the selector of the second input', labels: [label(458, 264, 'constant'), spare(458, 282, 'constant')] },
  'constant-branch': { name: 'jump distance', from: DECODE_EXECUTE, to: 'the jump decision', labels: [label(585, 231, 'distance', 11)] },
  a: { name: 'operand A', from: DECODE_EXECUTE, to: 'the selector of operand A', labels: [label(455, 331, 'A')] },
  b: { name: 'operand B', from: DECODE_EXECUTE, to: 'the selector of operand B', labels: [label(451, 393, 'B', 11)] },
  left: { name: 'newest value of A', from: 'the selector of operand A', to: 'the ALU', labels: [label(598, 330, 'newest A'), spare(598, 349, 'newest A')] },
  'left-address': { name: 'operand A as address', from: 'the selector of operand A', to: 'the address selector', labels: [label(700, 287, 'A as address')] },
  'left-multiplier': { name: 'first factor', from: 'the selector of operand A', to: 'the multiplier', labels: [label(635.5, 444, 'factor A', 11)] },
  second: { name: 'newest value of B', from: 'the selector of operand B', to: 'the selector of the second input', labels: [label(526, 414, 'newest B'), spare(526, 393, 'B')] },
  store: { name: 'value to store', from: 'the selector of operand B, or the next address for a call', to: EXECUTE_MEMORY, labels: [label(530, 500, 'to store')] },
  right: { name: 'second input', from: 'the selector of the second input', to: 'the ALU', labels: [label(627, 393, 'input B')] },
  'right-multiplier': { name: 'second factor', from: 'the selector of the second input', to: 'the multiplier', labels: [label(635.5, 462, 'factor B', 11)] },
  'alu-result': { name: 'result of the ALU', from: 'the ALU', to: 'the result selector', labels: [label(793, 382, 'result')] },
  'alu-address': { name: 'computed address', from: 'the ALU', to: 'the address selector', labels: [label(762, 313, 'address')] },
  'multiplier-result': { name: 'product or quotient', from: 'the multiplier', to: 'the result selector', labels: [label(792.5, 446, 'product', 11)] },
  'special-result': { name: 'special register', from: 'the special registers, or the condition', to: 'the result selector', labels: [label(826, 494, 'special')] },
  result: { name: 'result', from: 'the result selector', to: EXECUTE_MEMORY, labels: [label(859, 405, 'result')] },
  address: { name: 'address', from: 'the address selector', to: EXECUTE_MEMORY, labels: [label(856, 299, 'address', 11)] },
  jump: { name: 'jump target', from: 'the jump decision', to: PC_SELECTOR, labels: [label(458, 160, 'jump target')] },
  // Memory
  'memory-address': { name: 'address', from: EXECUTE_MEMORY, to: 'the data cache and the bus', labels: [turned(929.3, 300, 'address', 7)] },
  'memory-store': { name: 'value to store', from: EXECUTE_MEMORY, to: 'the data cache and the bus', labels: [label(951, 460, 'to store')] },
  loaded: { name: 'loaded value', from: 'the data cache or the bus', to: MEMORY_WRITEBACK, labels: [turned(1058, 326, 'loaded value', 6)] },
  pass: { name: 'result', from: EXECUTE_MEMORY, to: MEMORY_WRITEBACK, labels: [label(950, 405, 'result'), spare(950, 424, 'result')] },
  return: { name: 'return address', from: 'the word that Memory reads from the stack', to: PC_SELECTOR, labels: [label(640, 146, 'return address')] },
  'cache-bus': { name: 'address on the bus', from: 'Memory or Fetch, whichever has the bus', to: 'the memory chips and the devices', labels: [label(1009, 277, 'address', 11)] },
  'forward-memory1': { name: 'forwarded result', from: EXECUTE_MEMORY, to: 'the selector of operand A', labels: [label(560, 516, 'forwarded result'), label(475.5, 317.5, 'to A', 6.3)] },
  'forward-memory2': { name: 'forwarded result', from: EXECUTE_MEMORY, to: 'the selector of operand B', labels: [label(560, 516, 'forwarded result'), label(475.5, 379.5, 'to B', 6.3)] },
  // Writeback
  'writeback-loaded': { name: 'loaded value', from: MEMORY_WRITEBACK, to: 'the write back selector', labels: [label(1080.7, 326, 'loaded', 6.3)] },
  'writeback-result': { name: 'result', from: MEMORY_WRITEBACK, to: 'the write back selector', labels: [label(1080.7, 407, 'result', 6.3)] },
  'writeback-value': { name: 'value for the register', from: 'the write back selector', to: 'the registers, and Execute if it needs it at once', labels: [turned(1130.3, 366, 'value', 7)] },
  write: { name: 'write back', from: 'Writeback', to: 'the registers, first write port', labels: [label(850, 530, 'write back')] },
  'write-step': { name: 'stepped address', from: MEMORY_WRITEBACK, to: 'the registers, second write port', labels: [label(830, 544, 'stepped address')] },
  ...Object.fromEntries(
    ([1, 2] as const).flatMap((operand): [string, Line][] => {
      const [letter, y] = operand === 1 ? ['A', 349.5] : ['B', 411.5];
      const stub = label(475.5, y, `to ${letter}`, 6.3);
      return [
        [`forward-writeback${operand}`, { name: 'forwarded value', from: 'Writeback', to: `the selector of operand ${letter}`, labels: [label(560, 530, 'forwarded value'), stub] }],
        [`forward-step${operand}`, { name: 'forwarded step', from: MEMORY_WRITEBACK, to: `the selector of operand ${letter}`, labels: [stub] }],
      ];
    }),
  ),
};

export interface Area {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** A name as it stands in the drawing now, with the value beside it on a used line. */
export interface Name extends Label {
  size: number;
  value?: string;
  /** The value begins here, and is set closer when it is wider than its room. */
  valueX: number;
  valueWidth: number;
  /** The lines it speaks for. Two that begin with the same piece share one name. */
  wires: string[];
  wire: Wire;
}

/** Smaller letters than these many pixels cannot be read. */
const READABLE = 8.7;
const NORMAL = 12;
const LETTER = 0.55;
/** Capitals and m are wider than the others by this much. */
const WIDE = 0.36;
const GAP = 6;
/** Widths of one letter of a value, on the whole width and on half of it. */
const DIGIT = { normal: 8.2, small: 12.1 };
const DIGITS_HEIGHT = { normal: 13.5, small: 20 };

export const widthOf = (text: string, size: number): number => (text.length * LETTER + (text.match(/[A-Zmw]/g)?.length ?? 0) * WIDE) * size;

export function boxOf({ x, y, size, turned: up, text, value, valueX, valueWidth }: Name, small: unknown = false): Area {
  const height = value === undefined ? size : DIGITS_HEIGHT[small === true ? 'small' : 'normal'];
  const width = value === undefined ? widthOf(text, size) : valueX + valueWidth - x;
  const [above, below] = [height * 0.7, height * 0.2];
  return up ? { x: x - above, y: y - width, width: above + below, height: width } : { x, y: y - above, width, height: above + below };
}

const cross = (a: Area, b: Area): boolean => a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;

/**
 * The names to write now. Used lines come first, with their values. A name that would lie on another one is left out.
 * @param scale Pixels of the screen per unit of the drawing.
 */
export function namesShown(moment: Moment, scale: number, write: Write, small = false): Name[] {
  const names: Name[] = [];
  const put = (name: Name): void => {
    const same = names.find((other) => other.x === name.x && other.y === name.y && signalOf(other.wire.signal, moment) === signalOf(name.wire.signal, moment));
    if (same && same.text !== '') {
      same.wires.push(...name.wires);
    } else if (!names.some((other) => cross(boxOf(other, small), boxOf(name, small)))) {
      names.push(name);
    }
  };
  const readable = NORMAL * scale >= READABLE;
  const digit = small ? DIGIT.small : DIGIT.normal;
  const strong = WIRES.filter((wire) => wire.used(moment));
  for (const wire of strong) {
    if (wire.tag) {
      const { x, y, name = '', room } = wire.tag;
      const value = shown(moment, signalOf(wire.signal, moment), write);
      const before = name === '' || small || !readable ? 0 : widthOf(name, NORMAL) + GAP;
      const fits = before + value.length * digit <= room;
      const start = fits ? before : 0;
      put({ x, y, size: NORMAL, text: fits && before > 0 ? name : '', value, valueX: x + start, valueWidth: Math.min(value.length * digit, room - start), wires: [wire.id], wire });
    }
  }
  const named = new Set(names.filter((name) => name.text !== '').flatMap((name) => name.wires));
  for (const wire of [...strong, ...WIRES.filter((candidate) => !candidate.used(moment) && !candidate.shy)]) {
    // Also when the long value belongs to another line that begins with the same piece.
    const place = LINES[wire.id]!.labels.find((candidate) => !candidate.size) ?? wire.tag;
    const pushedOut = !named.has(wire.id) && names.some((name) => name.value !== undefined && name.text === '' && name.wire.tag?.name !== undefined && name.y === place?.y && name.x === place.x);
    for (const { size = NORMAL, spare: only, ...rest } of LINES[wire.id]!.labels) {
      const own = named.has(wire.id) && size === NORMAL;
      if (size * scale >= READABLE && !own && (!only || pushedOut)) {
        put({ ...rest, size, valueX: rest.x, valueWidth: 0, wires: [wire.id], wire });
      }
    }
  }
  return names;
}
