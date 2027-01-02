import type { CellDto, NetSlice } from '../../net/protocol';

/**
 * Every value the drawing shows, by the name it has in the design: a part, seen from the CPU, and one of its ports.
 * The levels of a module hold the ports of all parts in it, so watching a dozen modules is enough.
 */
export const SIGNALS = [
  // The caches and the bus unit beside the core
  'icache.HIT', 'icache.MISS', 'icache.READY', 'icache.DATA', 'icache.ENABLE', 'icache.READ',
  'dcache.HIT', 'dcache.MISS', 'dcache.READY', 'dcache.DATA', 'dcache.ENABLE',
  'bus.A', 'bus.RW', 'bus.SPACE', 'bus.READY', 'bus.IN_FLIGHT', 'bus.LENT', 'bus/grant_data.Y',
  // Fetch
  'core/fetch.PC', 'core/fetch.NEXT', 'core/fetch.ADDRESS', 'core/fetch.VALID', 'core/fetch.READ', 'core/fetch.READY', 'core/fetch.INSTR',
  'core/fetch.RETURN', 'core/fetch.RETURN_TO', 'core/fetch.REDIRECT', 'core/fetch.TARGET', 'core/fetch.PREDICT', 'core/fetch.PREDICTED',
  'core/fetch/pc.D', 'core/fetch/pc.EN', 'core/fetch/adder.B', 'core/fetch/adder.CIN', 'core/fetch/unwanted.Y',
  // Fetch to Decode
  'core/fetchDecode.LOAD', 'core/fetchDecode.VALID', 'core/fetchDecode.PC', 'core/fetchDecode.NEXT', 'core/fetchDecode.INSTR',
  // Decode
  'core/decode.SOURCE1', 'core/decode.SOURCE2', 'core/decode.IMM', 'core/decode/control.PORT1', 'core/decode/control.PORT2',
  'core/decode.USES1', 'core/decode.USES2', 'core/decode.ALU_OP', 'core/decode.OPERAND_B', 'core/decode.STEP', 'core/decode.RESULT',
  'core/decode.SETS_FLAGS', 'core/decode.WRITES_RD', 'core/decode.WRITES_BASE', 'core/decode.ACCESS', 'core/decode.SIZE', 'core/decode.MEMORY',
  'core/decode.ADDRESS_A', 'core/decode.JUMP', 'core/decode.VIA_REGISTER', 'core/decode.CALL', 'core/decode.RET', 'core/decode.BR3',
  'core/decode.DJNZ', 'core/decode.SET', 'core/decode.INT', 'core/decode.ILLEGAL', 'core/decode.RETI', 'core/decode.SEI', 'core/decode.MTS',
  'core/decode.HALT',
  'core/registers.RD1', 'core/registers.RD2', 'core/registers.WE1', 'core/registers.WA1', 'core/registers.WD1', 'core/registers.WE2',
  'core/registers.WA2', 'core/registers.WD2',
  'core/registers/sp.Q', 'core/registers/fp.Q', 'core/registers/y.Q', 'core/registers/x.Q', 'core/registers/a.Q', 'core/registers/b.Q',
  'core/registers/c.Q', 'core/registers/d.Q', 'core/registers/e.Q',
  'core/predictor.TAKE', 'core/predictor.TARGET', 'core/predictor.COUNTER', 'core/predictor.ENABLE',
  'core/hazards.STALL', 'core/hazards.FORWARDING', 'core/hazards.FORWARD1', 'core/hazards.FORWARD2', 'core/hazards.STEPPED1', 'core/hazards.STEPPED2',
  'core/hazards/wait1.BUSY', 'core/hazards/wait1.LOAD_USE', 'core/hazards/wait2.BUSY', 'core/hazards/wait2.LOAD_USE',
  // Decode to Execute
  'core/decodeExecute.VALID', 'core/decodeExecute.PC', 'core/decodeExecute.NEXT', 'core/decodeExecute.INSTR', 'core/decodeExecute.A',
  'core/decodeExecute.B', 'core/decodeExecute.IMM', 'core/decodeExecute.SOURCE1', 'core/decodeExecute.SOURCE2', 'core/decodeExecute.PREDICTED',
  'core/decodeExecute.IRQ', 'core/decodeExecute.USES1', 'core/decodeExecute.USES2', 'core/decodeExecute.ALU_OP', 'core/decodeExecute.OPERAND_B',
  'core/decodeExecute.STEP', 'core/decodeExecute.RESULT', 'core/decodeExecute.SETS_FLAGS', 'core/decodeExecute.WRITES_RD',
  'core/decodeExecute.WRITES_BASE', 'core/decodeExecute.ACCESS', 'core/decodeExecute.SIZE', 'core/decodeExecute.MEMORY',
  'core/decodeExecute.ADDRESS_A', 'core/decodeExecute.JUMP', 'core/decodeExecute.VIA_REGISTER', 'core/decodeExecute.CALL',
  'core/decodeExecute.RET', 'core/decodeExecute.BR3', 'core/decodeExecute.DJNZ', 'core/decodeExecute.SET', 'core/decodeExecute.INT',
  'core/decodeExecute.ILLEGAL', 'core/decodeExecute.RETI', 'core/decodeExecute.SEI', 'core/decodeExecute.MTS', 'core/decodeExecute.HALT',
  // Execute
  'core/execute.LIVE', 'core/execute.BUSY', 'core/execute.LEAVES', 'core/execute.COMPLETES', 'core/execute.TRAP', 'core/execute.TRAP_NUMBER',
  'core/execute.TARGET', 'core/execute.TAKEN', 'core/execute.ADDRESS', 'core/execute.STORE', 'core/execute.RESULT_WORD', 'core/execute.DO_FLAGS',
  'core/execute/trap.FORBIDDEN', 'core/execute.DO_ACCESS', 'core/execute.DO_WRITE_RD', 'core/execute.DO_WRITE_BASE', 'core/execute.DO_RET', 'core/execute.NEW_S', 'core/execute.NEW_C',
  'core/execute/operands.LEFT', 'core/execute/operands.SECOND', 'core/execute/operands.RIGHT', 'core/execute/alu.Y', 'core/execute/alu.S',
  'core/execute/muldiv.Y', 'core/execute/muldiv.DONE', 'core/execute/muldiv.START', 'core/execute/muldiv.ZERODIV',
  'core/execute/muldiv/control.LOAD', 'core/execute/muldiv/count.Q',
  'core/execute/condition.YES', 'core/execute/branch.WRONG', 'core/execute/branch.TARGET',
  'core/special.FLAGS', 'core/special.READ', 'core/special.EPC', 'core/special.ASLEEP', 'core/special.PIPE', 'core/special.PREDICTION', 'core/special.COMMIT',
  // Execute to Memory
  'core/executeMemory.VALID', 'core/executeMemory.PC', 'core/executeMemory.INSTR', 'core/executeMemory.RESULT', 'core/executeMemory.ADDRESS',
  'core/executeMemory.STORE', 'core/executeMemory.ACCESS', 'core/executeMemory.SIZE', 'core/executeMemory.MEMORY', 'core/executeMemory.WRITES_RD',
  'core/executeMemory.WRITES_BASE', 'core/executeMemory.BASE', 'core/executeMemory.RET',
  // Memory
  'core/memory.LOADED', 'core/memory.IS_LOAD', 'core/memory.WAITS', 'core/memory.RETURN', 'core/guard.REFUSED', 'core/guard.KNOWN',
  // Memory to Writeback
  'core/memoryWriteback.VALID', 'core/memoryWriteback.PC', 'core/memoryWriteback.INSTR', 'core/memoryWriteback.RESULT',
  'core/memoryWriteback.LOADED', 'core/memoryWriteback.IS_LOAD', 'core/memoryWriteback.WRITES_RD', 'core/memoryWriteback.WRITES_BASE',
  'core/memoryWriteback.BASE',
  'core/writeback.VALUE', 'core/writeback.RETIRE',
  // Pipeline control
  'core/control.RUN', 'core/control.ACCEPT', 'core/control.LOAD_DECODE', 'core/control.ISSUE', 'core/control.TAKE_IRQ', 'core/control.MOVE_EXECUTE',
  'core/control.MOVE_MEMORY', 'core/control.REDIRECT', 'core/control.PREDICT', 'core/control.STOPPED', 'core/control.STOP', 'core/control/interrupt.WAIT',
] as const;

export type Signal = (typeof SIGNALS)[number];

export const partOf = (signal: string): string => signal.slice(0, signal.indexOf('.'));
export const portOf = (signal: string): string => signal.slice(signal.indexOf('.') + 1);
const parentOf = (part: string): string => part.slice(0, Math.max(0, part.lastIndexOf('/')));

/** The modules to watch, seen from the CPU; '' is the CPU itself. */
export const MODULES: readonly string[] = [...new Set(SIGNALS.map((signal) => parentOf(partOf(signal))))];

/** For each signal, the module whose levels hold it and where its trits lie there, lowest first. */
export type Places = ReadonlyMap<Signal, { module: string; trits: number[]; net: number }>;

type Cell = Pick<CellDto, 'nets' | 'instances'>;

export function place(signal: Signal, module: Cell): { trits: number[]; net: number } {
  const part = partOf(signal);
  const name = part.slice(part.lastIndexOf('/') + 1);
  const instance = module.instances?.find((candidate) => candidate.name === name);
  const slices: NetSlice[] | undefined = instance?.connections[portOf(signal)];
  if (!slices || slices.length === 0) {
    throw new Error(`The design has no ${signal}.`);
  }
  const offsets = new Map(module.nets!.map((net) => [net.id, net.offset]));
  return { trits: slices.flatMap(([net, first, count]) => Array.from({ length: count }, (_, i) => offsets.get(net)! + first + i)), net: slices[0]![0] };
}

/** Looks every signal up. Fails when the design lacks one, because a drawing with holes would lie. */
export async function findPlaces(top: string, cpu: string, load: (cell: string) => Promise<Cell>): Promise<Places> {
  const walk = async (cell: string, path: string): Promise<Cell> => {
    let now = await load(cell);
    for (const step of path.split('/').filter(Boolean)) {
      const next = now.instances?.find((instance) => instance.name === step);
      if (!next) {
        throw new Error(`The design has no part ${path}.`);
      }
      now = await load(next.cell);
    }
    return now;
  };
  const modules = new Map(await Promise.all(MODULES.map(async (module) => [module, await walk(top, `${cpu}/${module}`)] as const)));
  return new Map(
    SIGNALS.map((signal) => {
      const module = parentOf(partOf(signal));
      return [signal, { module, ...place(signal, modules.get(module)!) }];
    }),
  );
}

const SIGNS = '-0+~!';

/** The levels of one moment, as signs with the highest trit first. */
export type Levels = Readonly<Record<Signal, string>>;

export function readLevels(places: Places, bytes: (module: string) => ArrayLike<number> | undefined): Levels | null {
  const levels: Partial<Record<Signal, string>> = {};
  for (const [signal, { module, trits }] of places) {
    const from = bytes(module);
    if (!from) {
      return null;
    }
    let text = '';
    for (let i = trits.length - 1; i >= 0; i--) {
      text += SIGNS[from[trits[i]!]!] ?? '~';
    }
    levels[signal] = text;
  }
  return levels as Levels;
}

/** The number that signs stand for, or null while a trit has no valid level. */
export function valueOf(text: string): number | null {
  let sum = 0;
  for (const sign of text) {
    const trit = SIGNS.indexOf(sign) - 1;
    if (trit > 1) {
      return null;
    }
    sum = sum * 3 + trit;
  }
  return sum;
}
