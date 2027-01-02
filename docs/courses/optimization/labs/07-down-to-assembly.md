# Lab 7: Down to assembly

**Kind:** Worksheet
**Level:** College and Advanced.
**Time:** 120 minutes

Files: `code/crc.c`, `code/crcfast.asm`, `code/measure.h`. Work in copies.

## 1. Read the loop

Open `crcfast.asm`. The loop begins at `.next:` and ends at `DJNZ`.

1. How many instructions has one round? ______
2. Find the loads. For each, say which instruction first uses the value, and what stands between: ______

## 2. Take the gap away

In a copy, move the line `SHL D, B, 10` so that it stands **before** `LDT C, [X]+`.

3. Is the result still the same? Why? ______
4. Guess the new cycles for each byte of level 5: ______
5. Build with `CC CRC.C CRCFAST.ASM` and measure: ______ . Is the sum right? ______
6. Explain the difference: ______

Put the line back.

## 3. Compare with what?

Build three times: `tern cc`, `tern cc -O2`, and `CC` in TernDOS. Each time with `crc.c` and `crcfast.asm`.

7. Levels 4 and 5 for each of the three: ______
8. With which compiler is the assembly worth writing? ______
9. Level 5 hardly changes between compilers. Why? ______

## 4. The common case

`atoi` went from 1,075 to 125 cycles with a fast way for plain decimal numbers and the old code for the rest.

10. Write in words the test that sends a text to the old code: ______
11. Which texts would you use to check that both ways give the same answers? ______

## Hand in

The sheet and your changed `crcfast.asm`.
