# Week 8: Down to the gates, and when not

**Kind:** Slides
**Level:** College and Advanced.
**Time:** 90 minutes

The last step is to build hardware for the job. It is the most expensive step, and you cannot easily take it back. This lesson shows one case where it was done, four where it was not, and gives you a checklist.

> **Notes.** Lab: [Lab 8](../labs/08-down-to-the-gates.md). Reading: [The binary coprocessor](../../../hardware/binary-chip.md).

## Try it first

A chip can do the checksum step in hardware. The program calls it through the kernel. How many cycles for each byte do you expect: 1, 5, 15, 30?

## The chip U27

U27 is the one chip on the board that counts with 0 and 1, with 32 places. One part of it makes CRC-32. Inside, a bit is `-` for 0 and `+` for 1, so:

| Binary | Gate |
|---|---|
| a and b | the smaller one |
| a or b | the larger one |
| a exclusive or b | minus their product |

## The checksum in gates

One step of the checksum moves the sum down by one bit, and if a 1 falls out, 13 of the bits turn round: 13 gates. The chip has four such steps in a row, so four bits go through in one cycle.

No instructions to fetch, no loop to count.

## Level 6

| Level | `tern cc` | `-O2` | `CC` |
|---|---|---|---|
| 1 textbook | 3717.5 | 3717.8 | 3745.7 |
| 2 one bit in each trit | 210.5 | 204.5 | 348.6 |
| 3 a table | 31.2 | 29.1 | 59.7 |
| 4 tidied | 29.2 | 27.2 | 58.2 |
| 5 in assembly | 28.3 | 28.3 | 28.2 |
| 6 with the chip | 15.1 | 15.1 | 15.2 |

From level 1 to level 6: 246 times.

## Where the 15 cycles go

The chip takes 12 cycles for two bytes, that is 6 for each byte. The rest is the way: the kernel checks whether each tryte holds a byte, and writes the ports of the chip.

Even at the last level, the way costs more than the work.

> **Stop here if you like.** The six levels are complete. The next slides are about the price and about saying no.

## The price

| U27 | |
|---|---|
| gates | 1,662 |
| flip-flops | 128 |
| transistors | 26,429<!--=u27.transistors--> |
| share of the transistors of the board (449,615<!--=board.transistors-->) | 6 % |

The longest path on the board also grew: the shortest possible clock period went from 187.6 to 189.1<!--=board.ns--> ns. It is still enough for the clock crystal of 5 MHz, which needs 200 ns.

> **Notes.** A chip costs even when nobody uses it: gates, power, and here a slightly slower possible clock for the whole board.

## Four times no

| Idea | Gain | Price | Answer |
|---|---|---|---|
| shorter division for small numbers | 0 to 1.4 % | more circuit | no |
| another fill rule for the instruction cache | 13 % on `TREE`, 9 % on `CC`, most others 1 to 7 % | about 20 flip-flops, and every cycle count in the book, labs and keys | no |
| the chip for single 32-bit operations | none, or slower | the way | no |
| SHA-256 in the chip | about 400 instead of 33,000 cycles for a block | 1,000 flip-flops and 2,000 gates, 18 % of the board, for one command | not for now |

Which of the four is hardest to decide? Why?

> **Notes.** Let groups take one case each and argue for the other side. A fifth case for fast groups: a binary multiplier instead of the ternary one would take 29 steps instead of 18.

## Software or hardware? A checklist

1. Did you measure? What part of the time is it (`p`)?
2. Is there a better method, or a better form of the data?
3. Did you try the compiler, and then assembly?
4. Is the job done in long pieces, so that the way is paid rarely?
5. How many programs need it?
6. What does it cost in gates, flip-flops and clock period?
7. What else must change: compilers, system, documents, tests?
8. Can you take it back?

## Review

| Week | Question to ask |
|---|---|
| 1 | Did I measure, and do I trust the number? |
| 2 | Is there a better way, or no work at all? |
| 3 | Is the data in the right form? |
| 4 | What does the compiler do already? |
| 5 | How often do I travel a long way? |
| 6 | Does what I use fit near the processor? |
| 7 | Is assembly worth it, compared to what? |
| 8 | Is hardware worth its price? |

## What you can do now

- say what a chip gains and what it costs
- defend a "no" with numbers
- take a slow program and work down the levels in order
