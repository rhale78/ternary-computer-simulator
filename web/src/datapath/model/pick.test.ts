import { describe, expect, it } from 'vitest';
import { WIRES } from './drawing';
import { film } from './film';
import { lineAt, middleOf, nextLine } from './pick';

const add = film('arithmetic').find((moment) => moment.pipeline.stages[2]!.text === 'ADD A, 1')!;

describe('pointing at a line', () => {
  it('finds the line under the pointer, and none where there is none', () => {
    expect(lineAt(add, 540, 214)).toBe('next-branch');
    expect(lineAt(add, 540, 217)).toBe('next-branch');
    expect(lineAt(add, 540, 240)).toBeNull();
  });

  it('means the used line where several run together', () => {
    // The constant goes to the ALU and to the jump decision over the same first piece.
    expect(lineAt(add, 500, 270)).toBe('constant');
    expect(lineAt(add, 580, 250)).toBe('constant-branch');
    expect(lineAt(add, 800, 520)).toBe('forward-memory1');
    const jump = film('jumps').find((moment) => WIRES.find((wire) => wire.id === 'constant-branch')!.used(moment))!;
    expect(lineAt(jump, 500, 270)).toBe('constant-branch');
  });

  it('does not find a line that is not drawn', () => {
    expect(lineAt(add, 700, 548)).toBe('write-step');
    expect(lineAt(add, 463, 500)).toBe('forward-writeback1');
  });

  it('can reach every line at its own middle', () => {
    for (const wire of WIRES.filter((candidate) => !candidate.shy)) {
      const [x, y] = middleOf(wire);
      expect(lineAt(add, x, y, wire.id), wire.id).toBe(wire.id);
    }
  });
});

describe('the keyboard', () => {
  it('goes along the data path through every drawn line, and stops at its ends', () => {
    const seen = [WIRES[0]!.id];
    for (let i = 0; i < 100; i++) {
      const next = nextLine(add, seen.at(-1)!, 'ArrowRight')!;
      if (next === seen.at(-1)) {
        break;
      }
      seen.push(next);
    }
    expect(seen).toEqual(WIRES.filter((wire) => !wire.shy || wire.used(add)).map((wire) => wire.id));
    expect(nextLine(add, seen[3]!, 'ArrowUp')).toBe(seen[2]);
    expect(nextLine(add, seen[0]!, 'ArrowLeft')).toBe(seen[0]);
    expect(nextLine(add, seen[5]!, 'Home')).toBe(seen[0]);
    expect(nextLine(add, seen[5]!, 'End')).toBe(seen.at(-1));
    expect(nextLine(add, seen[5]!, 'x')).toBeNull();
  });
});
