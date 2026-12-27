import { describe, expect, it } from 'vitest';
import { colourAssembly, colourC, colourSource, namesIn } from './syntax';

const flat = (line: { kind: string; text: string }[]): string => line.map((span) => (span.kind === 'plain' ? span.text : `<${span.kind}:${span.text}>`)).join('');

it('tells words of C, comments and texts apart', () => {
  expect(colourC('int a = 3; // three\nputs("if");').map(flat)).toEqual(['<word:int> a = 3; <comment:// three>', 'puts(<text:"if">);']);
});

it('remembers a comment over several lines', () => {
  expect(colourC('/* one\n two */ return;').map(flat)).toEqual(['<comment:/* one>', '<comment: two */> <word:return>;']);
});

it('splits an instruction into its name and its operands', () => {
  expect(colourAssembly('ADD   A, 1')).toEqual({ name: 'ADD', operands: 'A, 1' });
  expect(colourAssembly('RET')).toEqual({ name: 'RET', operands: '' });
});

it('does not take assembly for C', () => {
  expect(colourSource('crt0.asm', "main: LD A, 1 ; if this\n  .text \"a;b\"  // no").map(flat)).toEqual(['main: LD A, 1 <comment:; if this>', '  .text <text:"a;b">  // no']);
  expect(colourSource('a.c', 'int a;').map(flat)).toEqual(['<word:int> a;']);
});

describe('names in a line of C', () => {
  const asked = (text: string): (string | null)[] => namesIn(text).filter((part) => part.expression !== null).map((part) => part.expression);
  it('stand for variables, and members for the way to them', () => {
    expect(asked('    result += n->value;')).toEqual(['result', 'n', 'n->value']);
    expect(asked('a.b . c = list[i].next->x + 1')).toEqual(['a', 'a.b', 'a.b.c', 'list', 'i', 'list[i].next', 'list[i].next->x']);
  });
  it('do not stand for functions, or for members of something longer', () => {
    expect(asked('stop(f(x)->y, v[i + 1].z)')).toEqual(['x', 'v', 'i']);
  });
  it('lose no character', () => {
    const text = ' x1 = 0x1F + 12 * y_2 ;';
    expect(namesIn(text).map((part) => part.text).join('')).toBe(text);
    expect(asked(text)).toEqual(['x1', 'y_2']);
  });
});
