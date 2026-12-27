# 09. Packed text and numbers

How several characters or digits share a tryte. Contract for the memory view, `pack.h`, the assembler and the C# (`src/TernarySim.Core/PackedText.cs`) and TypeScript encoders. Test cases for all of them: `tests/shared/packed-text.json`. The programmer chooses: packings with more characters per tryte save memory, the simple ones are quicker to take apart.

A tryte has 19,683 values. Below, `code` is 0 to 19,682 and the tryte is `code`, or `code - 19683` when that is more than 9,841. In a string, code 0 ends it, so cleared memory reads as empty.

| No. | Name | Characters | Code of a tryte | Per tryte | Marks |
|---|---|---|---|---|---|
| 0 | `base64dense` | base 64 | see below | 7 in three trytes | yes |
| 1 | `base64` | base 64 | 1 + 64 · first + second | 2 | yes |
| 2 | `lower` | blank, a to z | one base-27 digit each | 3 | no |
| 3 | `upper` | blank, A to Z | one base-27 digit each | 3 | no |
| 4 | `ascii` | 7-bit ASCII, 1 to 127 | 128 · first + second | 2 | yes |
| 5 | `unicode` | up to 9,841 | the character | 1 | no |
| 6 | `bytes` | any 8-bit values | see below | 7 in four trytes | yes |
| 7 | `digits` | 0 to 9 | 1 + the number of four digits | 4 | yes |
| 8 | `symbols` | blank, digits and 16 signs | one base-27 digit each | 3 | no |
| 9 | `wide` | all of Unicode | one character per word | 1/2 | no |

- Base-27 digits: the first character is in the lowest three trits, as its place in the list, 0 to 26; more than 13 becomes negative (place - 27). So a character is taken out with a shift by 3 and a mask, without a division. Place 0 is the blank. Three blanks in one tryte are code 0 and end the string; where that matters use a counted run (below).
- `symbols` in order: blank `0 1 2 3 4 5 6 7 8 9 + - . , : ; / * = ( ) % $ # & E`.
- `ascii` with an odd number of characters has 0 as the last second one. `base64` and `digits` with an incomplete last tryte end with a mark; the first digit is the highest.
- Letters and `symbols` are filled up with blanks in the last tryte. A reader leaves out the blanks at the end of the last tryte, so blanks at the end of such a text are lost, unless it is counted.
- `wide` writes the low tryte first and ends with a word of 0.

Why three base-64 characters do not share a tryte: they need 64^3 = 262,144 values.

## Fourteen bits and marks

`base64dense`, `ascii` and `bytes` use at most 16,384 = 2^14 values of a tryte, codes 1 to 16,384 (`ascii`: 1 to 16,383). `base64dense` and `bytes` are a stream of bits cut into pieces of 14: tryte code = 1 + piece.

- `base64dense`: a group is seven characters, 42 bits, in three trytes. So 27 trits, one bus transaction, carry seven characters; three trytes could hold 42.8 bits at best. Piece i = 64 · c[2i] + c[2i + 1] + 4096 · part i; the parts 0, 1, 2 are the seventh character, two bits each, highest first. Each tryte is taken apart alone.
- `bytes`: a group is seven bytes, 56 bits, in four trytes, highest bit first.

The 3,298 codes above 16,384 are free in all packings that say "yes" in the table. They are **marks**:

| Code | Mark |
|---|---|
| 16384 + r, r = 1 to 6 | end; the group before this mark holds only r characters, bytes or digits, in as many trytes as they need; unused places are 0 |
| 16400 + e, e = 0 to 26 | the characters that follow use packing e of the table. The next tryte is a count n: after n trytes the packing from before goes on. n = 0: until the end of the string |
| 17000 + n, n = 2 to 2,186 | the group before this mark stands here n times in all |
| others | reserved; a reader shows them as unknown and stops |

A mark stands only after a full group. Inside a counted run (n greater than 0) code 0 does not end the string, and there are no further changes of packing. An end mark in it counts as one of its n trytes, is the last of them and ends only the run. Blanks that fill up a counted run are part of the text; so a writer packs only full groups of letters there and puts the one or two left over into an `ascii` run.

**A string that explains itself** begins with a change mark and a count of 0, for example `16403, 0` for capital letters. A reader that meets a string without knowing its packing starts in `base64dense`, and the mark tells it the rest. This way one text can hold capitals, numbers and a few Unicode letters, each packed as tightly as its set allows.

**A reader trusts nothing.** Packed text can come from a file or from another computer. So a reader knows how many trytes it may read and refuses a count that goes beyond them; it reads a chain of changes in a loop and not by calling itself; and it expects that a repeat mark turns two trytes into thousands of characters (the C# reader stops after about a million, `unpack` writes only what fits).

A string needs no end mark when its last group is full: code 0 is enough. Its length in trytes includes the end.

## Ternary-coded decimal

For numbers, not for strings: fixed length, no end. Each decimal digit has three trits and is simply its value, so a tryte holds three digits and a word six, up to 999,999. In base 27 such a word reads like the decimal number, as binary-coded decimal does in hexadecimal: 123,456 is `0z123456`. A negative number has all its digits negative, so the sign costs nothing and turning it is one `NEG`. The values 10 to 13 of a digit are unused. An ordinary `ADD` is not enough for a sum: 9 + 9 is 18, more than three trits hold, and runs into the next digit. `DAA` after it puts the six digits right when both numbers have the same sign, and `DAS` when the signs differ (`01-isa.md`). `tcd_add` in `tcd.h` chooses between the two.

It is slower than whole numbers, and worth it where decimal digits come in and go out all the time: counters, prices, displays.
