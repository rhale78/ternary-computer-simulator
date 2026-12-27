import { describe, expect, it } from 'vitest';
import { bookAddress, parse, paragraphs } from './markup';

describe('lesson text', () => {
  it('splits paragraphs at blank lines and joins the lines of one paragraph', () => {
    expect(paragraphs('one\n  two\n\n three ')).toEqual(['one two', 'three']);
  });

  it('knows bold, code, trits and links to parts of the circuit', () => {
    expect(parse('A **trit** is {-}, {0} or {+}: <CALC 5> or [[u1/core|the core]].')).toEqual([
      { kind: 'text', text: 'A ' },
      { kind: 'bold', text: 'trit' },
      { kind: 'text', text: ' is ' },
      { kind: 'trits', text: '-' },
      { kind: 'text', text: ', ' },
      { kind: 'trits', text: '0' },
      { kind: 'text', text: ' or ' },
      { kind: 'trits', text: '+' },
      { kind: 'text', text: ': ' },
      { kind: 'code', text: 'CALC 5' },
      { kind: 'text', text: ' or ' },
      { kind: 'link', text: 'the core', path: 'u1/core' },
      { kind: 'text', text: '.' },
    ]);
  });

  it('knows links to a chapter of the book, and only plain names in them', () => {
    expect(parse('See [[book:1-counting/01-the-balance-scale#exercises|the exercises]].')[1]).toEqual({ kind: 'book', text: 'the exercises', path: '1-counting/01-the-balance-scale#exercises' });
    expect(bookAddress('1-counting/01-the-balance-scale#exercises')).toBe('/book/1-counting/01-the-balance-scale.html#exercises');
    expect(bookAddress('')).toBe('/book/');
    for (const bad of ['../api/files', '//evil.example', 'a/../../b', 'a"b', 'a.html', 'a#b#c', 'javascript:x']) {
      expect(() => bookAddress(bad), bad).toThrow();
    }
  });

  it('leaves stars, braces and less-than signs alone when they mean something else', () => {
    expect(parse('2 * 3 { x } < 7')).toEqual([{ kind: 'text', text: '2 * 3 { x } < 7' }]);
  });
});
