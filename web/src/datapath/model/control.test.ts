import { describe, expect, it } from 'vitest';
import { CONTROL_LINES, lineSignal, linesIn, meaningOf, operationWord, OPERATIONS } from './control';
import { cell, film } from './film';

describe('the control lines', () => {
  it('are exactly the ones that the control table of the circuit has', async () => {
    const table = await cell('ControlTable');
    const outputs = table.ports.filter((port) => port.direction === 'out');
    expect(CONTROL_LINES.map((line) => line.name).sort()).toEqual(outputs.map((port) => port.name).sort());
  });

  it('cover every control input of the stage registers', async () => {
    const register = await cell('DecodeExecuteRegister');
    const own = ['VALID', 'PREDICTED', 'IRQ'];
    const carried = register.ports.filter((port) => port.direction === 'out' && port.role === 'control' && !own.includes(port.name)).map((port) => port.name);
    expect(carried.filter((name) => lineSignal(name, 2) === null)).toEqual([]);
    // CHECK does not come from the instruction. Execute makes it from the mode and the switch of the page guard. SWAP is no line of the decoder either: a load that needs a second register.
    const later = (await cell('ExecuteMemoryRegister')).ports.filter((port) => port.direction === 'out' && port.role === 'control' && !['VALID', 'CHECK', 'SWAP'].includes(port.name));
    expect(later.filter((port) => lineSignal(port.name, 3) === null)).toEqual([]);
  });

  it('have a meaning for every level they can take', () => {
    for (const line of CONTROL_LINES) {
      const levels = line.name === 'ALU_OP' ? ['0+-0'] : line.name === 'STEP' ? ['-+', '0-', '+-'] : typeof line.says !== 'function' && line.says['0'] ? ['-', '0', '+'] : ['-', '+'];
      for (const level of levels) {
        expect(meaningOf(line, level), `${line.name} ${level}`).not.toBe('');
      }
    }
  });

  it('travel with their instruction, and show what the last step changed', () => {
    const frames = film('arithmetic');
    // ADD A, B is in Decode in the fourth cycle, in Execute one later.
    const decode = linesIn(1, frames[3]!, frames[2]!);
    const execute = linesIn(2, frames[4]!, frames[3]!);
    const at = (lines: typeof decode, name: string) => lines.find((state) => state.line.name === name)!;
    expect(at(decode, 'OPERAND_B')).toMatchObject({ level: '-', meaning: 'a register', matters: true, changed: true });
    expect(at(execute, 'ALU_OP')).toMatchObject({ meaning: 'add', matters: true });
    expect(at(execute, 'SETS_FLAGS')).toMatchObject({ level: '+', changed: true });
    expect(linesIn(4, frames[6]!, null).map((state) => state.line.name)).toEqual(['WRITES_RD', 'WRITES_BASE']);
    expect(at(decode, 'STEP').matters).toBe(false);
  });

  it('write the operation as a word, because a sign beside a name is a level', () => {
    for (const operation of Object.keys(OPERATIONS)) {
      expect(operationWord(Number(operation)), operation).toMatch(/^[a-z]{2,4}$/);
    }
    expect([6, 7, 10, 23].map(operationWord)).toEqual(['add', 'sub', 'cmp', 'mul']);
  });
});
