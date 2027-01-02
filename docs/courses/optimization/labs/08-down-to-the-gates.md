# Lab 8: Down to the gates, and when not

**Kind:** Worksheet
**Level:** College and Advanced.
**Time:** 120 minutes

Files: `code/crc.c`, `code/crcfast.asm`, `code/calls.c`, `code/measure.h`. Work in copies.

## 1. The last level

1. Run `crc.c`. Level 5 and level 6, cycles for each byte: ______
2. The chip takes 12 cycles for two bytes. How many of your level 6 cycles are "the way"? ______

## 2. Where does the chip begin to pay?

`SIZE` must be even. In copies of `crc.c`, try `SIZE` 2, 20 and 200.

3. Guess at which size level 6 beats level 5: ______
4. Fill in.

| `SIZE` | level 5, each byte | level 6, each byte |
|---|---|---|
| 2 | | |
| 20 | | |
| 200 | | |
| 2000 | | |

5. Explain the numbers of level 6 with the words "way" and "work": ______
6. Level 3 has the same kind of fixed cost. Which? ______

## 3. Four times no

For each case write: the gain, the price, your decision, and one fact that would make you change it.

7. A shorter division for small numbers: ______
8. Another fill rule for the instruction cache: ______
9. The chip for single 32-bit operations: ______
10. SHA-256, a checksum, in the chip: ______

## 4. Your checklist

11. Use the checklist of lesson 8 on one idea of your own. Write the answers to the eight questions: ______

## Hand in

The sheet.
