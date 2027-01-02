# The binary coprocessor (U27)

Everything on this board counts with three digits, except one chip. U27 thinks as other computers do: with 0 and 1, and with 32 places. It calculates, it translates numbers between the two worlds, and it makes the checksum of ZIP and PNG files.

There are two reasons to have it. Files from other computers carry sums that only binary arithmetic can check. And it is the one place where you can open a binary circuit and a ternary one side by side, both doing the same job.

The contract is in [02-machine.md](../spec/02-machine.md), section k=15. The sources are `src/TernarySim.Hardware/Board/BinaryChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/BinaryDevice.cs` (the same for the fast engine).

## Summary

| | U27 |
|---|---|
| Port base | 135, ports 131 to 139 |
| Can do | and, or, exclusive or, not, add, subtract, multiply, divide, four kinds of shifts; ternary number to binary and back; CRC-32 |
| Numbers | 32 bits, in the registers A, B and UPPER |
| Interrupt | none |
| Gates / flip-flops / transistors | 1,662 / 128 / 26,429<!--=u27.transistors--> |
| Clock cycles | 2 for an order without steps, 34 for a product or a quotient, 20 to bring in a number, 12 for two bytes of a checksum |

Counted on 2027-01-01. The 18 bus drivers are not in the number of gates.

## Ports

| Port | Name | |
|---|---|---|
| 135 | ORDER, STATUS | write an order, read how far it is |
| 136 | NUMBER | write: the number becomes the 32 bits of A. Read: the number that order -2 or -3 has made |
| 137 | SECOND | write: the number becomes the 32 bits of B |
| 138, 139 | HALF, SECOND HALF | write: 16 bits of A or B as a number from 0 to 65535, the upper half first |
| 134 | BYTES | write: two bytes, the first in the lower tryte, go into the checksum in A |
| 133, 132 | LOW, UPPER | the bits of A, 16 in a word, each as a trit 0 or 1 |
| 131 | BITS | always 32 |

| ORDER | | ORDER | |
|---|---|---|---|
| 1 | A = A and B | 8 | A = A / B, UPPER = the rest |
| 2 | A = A or B | 9 | A moves to the left by B places |
| 3 | A = A exclusive or B | 10 | to the right |
| 4 | A = not A | 11 | to the right, and the sign stays |
| 5 | A = A + B | 12 | round to the left: what falls out comes in again |
| 6 | A = A - B | 13 | A and UPPER change places |
| 7 | A = A × B, UPPER = the upper 32 bits | -1 | B = A |
| -2 | NUMBER = A, a whole number with its sign | -3 | NUMBER = the upper 16 bits of A, and A turns by 16 places |

STATUS has four trits: the sign of A, a carry or borrow, an overflow, and whether the chip works (+) or has finished (-).

## A bit in a trit

Inside, a bit is - for 0 and + for 1. The third level is never used. That wastes a third of every flip-flop, but look what the gates become:

| Binary | With - and + | Gate |
|---|---|---|
| a and b | the smaller one | AND2 |
| a or b | the larger one | OR2 |
| a exclusive or b | minus their product | XOR2 |
| not a | -a | INV |

Exclusive or is a multiplication of signs: minus times minus is plus.

## A carry is a trit

This is the best part. Add two binary numbers on paper, and ask at one place: what happens to a carry here?

| a | b | | |
|---|---|---|---|
| 0 | 0 | a carry that comes in ends here | **-** |
| 0 | 1 | a carry that comes in goes on | **0** |
| 1 | 0 | a carry that comes in goes on | **0** |
| 1 | 1 | a carry goes out in any case | **+** |

Three answers, so one trit holds the answer, and the gate CONS gives it at once: both equal, that one; different, 0.

Now take two places together. The higher one decides, and only if it says "goes on", the lower one does. Again the answer is one of the three, and the gate LEAD does just that: the first of two trits that is not 0. So pairs become fours, fours become eights, and after four rows of gates every place knows what all places below it do. The carry does not have to walk. In the explorer these rows are the four columns in `u27/sum/low`.

Binary chips do the same. They need two wires for each of these answers, called *generate* and *propagate*, because two bits have four values for three cases. **The fast binary adder is a ternary circuit that had to be built out of bits.**

The adder of the processor, for 18 trits, walks from place to place, and the fast one of them guesses all three carries. Compare `u1/core/execute` with `u27/sum/low`.

## From base 3 to base 2

*Three times what you have, and the next digit.* That is how everybody reads a number aloud, with ten instead of three. Three times a number is the number and its double, and doubling is only wiring. So one adder does a step, and a word is done after 18.

There is a snag. A balanced trit may be -1, and this adder cannot take away. So the chip counts each trit one more: 0, 1 or 2. In the end the result is too large by 1 + 3 + 9 + ..., always by the same number.

It could take that off at the end. It does something nicer: it *begins* with a number that makes up for it. This is 25, which is `10T1`, on its way through the port HALF with its 11 trits. N is the ternary number, whose first trit goes in next:

```text
 steps left   N                    UPPER
    11        000000010T10000000   48222F99     1,210,199,961
    10        00000010T100000000   D8668ECC
     ...
     3        0T1000000000000000   B425ED0A
     2        T10000000000000000   1C71C71F       477,218,591
     1        100000000000000000   5555555D     1,431,655,773
     0        000000000000000000   00000019                25
```

For ten steps it looks like noise, and then there is 25. The start 48222F99 is the only number that, tripled eleven times, has just lost what was too much. In 32 bits there is always such a number, because 3 has an inverse modulo 2³². With ten fingers it is the same: 7 is the number that undoes a multiplication by 3, since 3 × 7 = 21 ends in 1.

## And back

*Twice what you have, and the next bit.* Here the ternary adder works: N + N + bit, 32 times. The last steps of 25, which is 11001:

```text
 bit   N
  1    1         1
  1    10        3
  0    1T0       6
  0    110      12
  1    10T1     25
```

The highest bit of a number with a sign counts -2³¹. So in the first step a 1 is taken away, and balanced digits take that without a word.

Going in costs 18 steps and coming back 32: one for each digit that is *read*. Three digits say more than two, which is why a word has 18 trits and not 29 bits.

## A product and a quotient

Both are what children do on paper, and the multiplier of the processor does the same with trits ([datapath.md](datapath.md)).

- **A product:** is the lowest bit of A a 1? Then B is added to UPPER. All 64 bits move down by one. 32 times.
- **A quotient:** all 64 bits move up by one. Does B fit into UPPER? Then it is taken off, and A gets a 1. 32 times.

| | Binary, 32 bits | Ternary, 18 trits |
|---|---|---|
| Range | 4.3 thousand million | 387 million |
| Steps | 32 | 18 |
| What a digit says | add B or not | add B, take B off, or neither |
| Negative numbers | one more rule | no rule |
| Flip-flops for the three registers | 96 | 54 |

## The checksum

CRC-32 is the rest of a division, in an arithmetic where nobody carries. One step moves the sum down by a bit, and if a 1 falls out, 13 of the bits turn round: 13 gates. The chip has four of these steps in a row, so four bits go through in one cycle, and two bytes in four.

## Who uses it

A program may not use ports. In TernDOS there are two ways:

- **`INT 35`** for one calculation. C holds the order, A and B the halves of the first number, D and E those of the second. With 27 added to the order, A and B are two whole numbers, and the result comes back in A as a whole number. In C: `u32_order` and `int_order` in `binary.h`.
- **`bin_crc32`** in `binary.h` gives whole blocks to the kernel, which feeds the chip. `HASH`, `CONVERT` and `COPY /T` go this way without knowing it. While the chip works on two bytes, the processor looks whether the next two are bytes at all. So both are busy, and nobody waits long.

Measured on 2027-01-01 with two wait states, in clock cycles, with the call:

| | Software | With the chip | |
|---|---|---|---|
| CRC-32, for each byte | 41 | 15.5 | 2.6 times as fast |
| `u32_mul` | 860 | 525 | 1.6 |
| `u32_xor` | 402 | 328 | 1.2 |
| `int_xor` | 272 | 242 | 1.1 |
| `u32_rol` | 312 | 430 | **slower** |

The exclusive or itself takes the chip *two* cycles. The other 326 are the way: the call, the trap, four halves that become binary and two that come back. So the library keeps the short ones in software, and only multiplying, dividing and checksums go to the chip. **A helper is worth the way only if the work is longer than the way.** A checksum is: 1,400 bytes go in, and one number comes back.

The same program on the bare machine, where the ports are open, pays much less:

```asm
        MOV   A, 1000
        OUT   136, A            ; A = 1000
        CALL  wait
        MOV   A, 24
        OUT   137, A            ; B = 24
        CALL  wait
        MOV   A, 8
        OUT   135, A            ; 1000 / 24
        CALL  wait
        MOV   A, -2
        OUT   135, A            ; back to a ternary number
        CALL  wait
        IN    A, 136            ; 41
        HLT
wait:   IN    C, 135
        TST   C
        JGT   wait
        RET
```

## What is not in it

- **SHA-256.** It would need a thousand flip-flops more, 18 % of the whole board, for one command. [FUTURE.md](../FUTURE.md) has the numbers.
- **Binary floating point.** The [math chip](math-chip.md) has the ternary kind.

## Look at it

- **Explorer, U27.** Open `sum/low`: the row called `place` makes the trits of the carries, and the four rows below put them together.
- Open `number/double_and_add` beside it. It adds 18 trits, one place after the other.
- Stop the machine in `HASH`, choose the gate engine and step cycle by cycle. `sequencer/phase` goes from begin to step, join and sum.

## Try it

A whole lab about it: [One sum, two worlds](../courses/computer-architecture/labs/15-two-worlds.md).

1. Write 25 to port 136 on the bare machine and read LOW. Which bits are there? Now write -1. Why are all of them 1?
2. Work out by hand: three trits, counted one too much each, give 1 + 3 + 9 = 13 too much. Which start value makes up for it in a register of four bits? It has to be a number s with 27 · s + 13 = 0 modulo 16. (Answer: 9, because 27 · 9 + 13 = 256.)
3. `u32_rol` is slower with the chip. How many rotations in a row, without bringing the number back, would make it worth the way?
