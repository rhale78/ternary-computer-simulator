import { describe, expect, it } from 'vitest';
import { clockNote, designFacts } from './designFacts';

const design = { gates: 3724, flops: 862, transistors: 101_839, depth: 91, maxHz: 4_886_625 };

describe('what the processor is made of', () => {
  it('names the numbers in words', () => {
    expect(designFacts(design)).toEqual([
      ['Gates', '3,724'],
      ['Flip-flops', '862'],
      ['Transistors', '101,839'],
      ['Longest way', '91 gates'],
      ['Highest safe clock', '4.89 MHz'],
    ]);
  });

  it('says what a clock above the limit would do to a real board', () => {
    expect(clockNote(4_000_000, design.maxHz)).toBeNull();
    expect(clockNote(5_000_000, design.maxHz)).toContain('mistakes');
    // As fast as possible is not a clock rate at all.
    expect(clockNote(0, design.maxHz)).toBeNull();
  });
});
