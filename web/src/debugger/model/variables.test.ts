import { describe, expect, it } from 'vitest';
import type { Variable } from '../../net/protocol';
import { encodeFloat } from './typed';
import { changeOf, kindOf, pageOf, placeText, tipOf, valueOf, whereParts } from './variables';

const make = (more: Partial<Variable>): Variable => ({
  image: 'p5', name: 'v', type: 'int', code: 'i', role: 'local', state: 'known', value: 7, address: 600, register: null, parts: 0, text: null, isCut: false, target: null, contents: null, ...more,
});
const codes = (text: string): number[] => Array.from(text, (character) => character.charCodeAt(0));

describe('the value of a variable', () => {
  it('is written by its type', () => {
    expect(valueOf(make({ value: -12 }))).toBe('-12');
    expect(valueOf(make({ code: 'c', value: 104 }))).toBe("'h' 104");
    expect(valueOf(make({ code: 'c', value: 32 }))).toBe("' ' 32");
    expect(valueOf(make({ code: 'c', value: 0 }))).toBe("'\\0' 0");
    expect(valueOf(make({ code: 't', value: -1 }))).toBe('-');
    expect(valueOf(make({ code: 'f', value: encodeFloat(1.5) }))).toBe('1.5');
    expect(valueOf(make({ code: '*i', value: 637036 }))).toBe('→637036');
  });
  it('shows what a pointer points to, if that has a name or is a text', () => {
    expect(valueOf(make({ code: '*#1', value: 900, target: 'pool[2]' }))).toBe('→900 pool[2]');
    expect(valueOf(make({ code: '*c', value: 900, text: codes('drive C') }))).toBe('→900 "drive C"');
    expect(valueOf(make({ code: '*c', value: 900, text: codes('long'), isCut: true }))).toBe('→900 "long" ...');
    expect(valueOf(make({ code: '*c', value: 0 }))).toBe('→0');
  });
  it('is a text for an array of characters, and a number of parts for other arrays and structs', () => {
    expect(valueOf(make({ code: '[12]c', value: null, parts: 12, text: codes('hi\n') }))).toBe('"hi\\n"');
    expect(valueOf(make({ code: '[60]i', value: null, parts: 60 }))).toBe('60 elements');
    expect(valueOf(make({ code: '#1', value: null, parts: 3 }))).toBe('3 members');
    expect(valueOf(make({ code: '#1', value: null, parts: 1 }))).toBe('1 member');
  });
  it('is never invented: a value nobody knows is said in words', () => {
    expect(valueOf(make({ state: 'unset', value: null }))).toBe('no value yet');
    expect(valueOf(make({ state: 'nowhere', value: null }))).toBe('not in memory or a register at this point');
    expect(valueOf(make({ state: 'lost', value: null }))).toMatch(/register/);
    expect(valueOf(make({ value: null, code: 'v' }))).toBe('');
  });
});

describe('what the last stop left behind', () => {
  const struct = (contents: number | null): Variable => make({ code: '#1', value: null, parts: 3, contents });
  it('tells the old value of a variable that has changed', () => {
    expect(changeOf(make({ value: 7 }), make({ value: 8 }))).toBe('Was 7');
    expect(changeOf(make({ value: 7 }), make({ value: 7 }))).toBeNull();
    expect(changeOf(null, make({ value: 7 }))).toBeNull();
    expect(changeOf(make({ state: 'unset', value: null }), make({ value: 7 }))).toBe('Was no value yet');
  });
  it('sees a change inside a struct or an array that is closed', () => {
    expect(changeOf(struct(1), struct(2))).toBe('Something in it has changed');
    expect(changeOf(struct(1), struct(1))).toBeNull();
    expect(changeOf(struct(null), struct(null))).toBeNull();
  });
  it('prefers the old text of an array of characters', () => {
    const text = (now: string, contents: number): Variable => make({ code: '[9]c', value: null, parts: 9, text: codes(now), contents });
    expect(changeOf(text('ab', 1), text('ac', 2))).toBe('Was "ab"');
    // Behind the 0 at the end of the text.
    expect(changeOf(text('ab', 1), text('ab', 2))).toBe('Something in it has changed');
  });
});

it('names the kind that memory is edited by', () => {
  expect(['i', 'c', 't', 'f', '*#1', '[3]i', '#1', 'v'].map(kindOf)).toEqual(['word', 'char', 'trit', 'float', 'pointer', null, null, null]);
});

it('opens a pointer where it points to, everything else where it stands', () => {
  expect(whereParts(make({ code: '*#1', value: 900, address: 600, parts: 3 }))).toBe(900);
  expect(whereParts(make({ code: '#1', value: null, address: 600, parts: 3 }))).toBe(600);
  expect(whereParts(make({ code: '#1', value: null, address: null, parts: 3 }))).toBeNull();
  expect(whereParts(make({ code: '*#1', value: 0, parts: 0 }))).toBeNull();
});

it('cuts large arrays into pages', () => {
  expect(pageOf(60, 0)).toEqual({ first: 0, last: 49, before: null, after: 50 });
  expect(pageOf(60, 50)).toEqual({ first: 50, last: 59, before: 0, after: null });
  expect(pageOf(3, 0)).toEqual({ first: 0, last: 2, before: null, after: null });
  // The array of the same name in another call may be shorter.
  expect(pageOf(20, 50)).toEqual({ first: 0, last: 19, before: null, after: null });
});

it('says where a variable is', () => {
  expect(placeText(make({ register: 'X', address: null }))).toBe('in register X');
  expect(placeText(make({}))).toBe('at address 600');
  expect(placeText(make({ address: null }))).toBe('not in memory now; the compiler or the stack still knows the value');
  expect(placeText(make({ state: 'unset', address: null, value: null }))).toBe('');
});

it('puts name, value and type into a tip', () => {
  expect(tipOf('n->value', make({ value: 5 }))).toBe('n->value = 5\nint, at address 600');
  expect(tipOf('later', make({ state: 'unset', value: null, address: null }))).toBe('later: no value yet\nint');
});
