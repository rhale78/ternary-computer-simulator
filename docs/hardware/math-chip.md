# The math chip (U25)

The processor calculates with whole numbers. A number with a point, a `float`, needs a small program for every `+`. U25 does it in gates. Home computers of the eighties had an empty socket for such a chip, called a **coprocessor**: whoever needed it bought it later. Here the switch **Math chip** on the Hardware page takes it out of its socket and puts it back.

The contract is in [02-machine.md](../spec/02-machine.md), section k=16. The sources are `src/TernarySim.Hardware/Board/MathChip.cs` (the circuit) and `src/TernarySim.Machine/Devices/MathDevice.cs` (the same for the fast engine).

## Summary

| | U25 |
|---|---|
| Port base | 144, ports 144 to 148 |
| Can do | add, subtract, compare, multiply, divide; whole number to float; float to whole number, cut or rounded |
| Numbers | 18 trits, as in [Tern C](../toolchain/tern-c.md#floating-point): 14 trits mantissa, 4 trits exponent |
| Results | trit by trit those of `os/lib/float.c` |
| Interrupt | line 11, a pulse at the end, only when the order asks for it |
| Gates / flip-flops / transistors | 949 / 108 / 19,625<!--=u25.transistors--> |
| Clock cycles | sum 4, product 16, quotient 34 |

Counted on 2026-12-27. The 18 bus drivers are not in the number of gates.

## Registers

| Port | Name | |
|---|---|---|
| 144 | COMMAND, STATUS | write an order, read how far it is |
| 145, 146 | A, B | the two numbers. They stay until something else is written |
| 147 | RESULT | read only |
| 148 | | always 14, the trits of a mantissa. An empty socket gives 0, so a program can ask whether there is a chip |

| COMMAND | Order | Cycles |
|---|---|---|
| 1 | RESULT = A + B | 4 |
| -1 | RESULT = A - B | 4 |
| 2 | compare: RESULT = -1, 0 or 1 | 4 |
| 3 | RESULT = A × B | 16 |
| -3 | RESULT = A / B | 34 |
| 4 | A is a whole number, RESULT a float | 2 |
| -4 | A is a float, RESULT a whole number without the part behind the point | 6 |
| -2 | the same, rounded to the nearest | 6 |

Add 9 to an order, and the chip pulses interrupt line 11 when it has finished.

| Trit of STATUS | - | 0 | + |
|---|---|---|---|
| 0 | the result is negative | it is 0 | it is positive |
| 1 | it was too small and became 0 | it fits | it was too large and became the largest number |
| 2 | | | divided by 0 |
| 3 | finished | no order since the reset | at work |

So STATUS is above 0 while the chip works and below 0 when the result is there. While it works, it ignores everything that is written.

## One adder, used again and again

There is one adder and one shifter. A sequencer says in each cycle what goes in, and where the answer is kept.

```mermaid
flowchart LR
    B["data bus"] --> R["A, B"]
    R --> T["take apart<br/>mantissas"]
    R --> E["exponents"]
    T --> X["X, Y"]
    X --> S["adder"]
    S --> X
    X --> H["first trit<br/>and shifter"]
    E --> H
    H --> X
    H --> P["packer"]
    E --> P
    P --> Q["RESULT"]
    Q --> B
```

**A sum: 100 + 0.5.** This is what stands in the registers. T is the digit -1. Row 0 is the first cycle after the order.

```text
     step    X                   Y                   exponent  apart
 0   load    000000000000000000  000000000000000000
 1   align   011T01000000000000  01TTTTTTTTTTTTT000         4      4
 2   sum     011T01000000000000  000001TTTTTTTTTTTT         4      4
 3   pack    011T1TTTTTTTTTTTTT  000001TTTTTTTTTTTT         4      4
     RESULT  001111T1TTTTTTTTTT                                      exponent 0011 = 4, mantissa 11T1TTTTTTTTTT
```

1. *Load* takes both words apart. The number with the larger exponent goes to X. The mantissas stand three trits to the left, so that the shifter has room at the end.
2. *Align* moves Y to the right by the difference of the exponents, here 4. What is moved beyond the last mantissa trit stays in the three trits of room, and only what falls out behind them is lost.
3. *Sum* adds.
4. *Pack* finds the first trit that is not 0, moves it to its place and changes the exponent by the same distance.

One half has no end in base 3 (0.1111...), so this result is not exactly 100.5. The software gives the same word.

**No rounding.** What falls out at the lower end of a balanced number is always less than half of the last trit that stays. So cutting *is* rounding to the nearest. A binary chip needs extra bits, a second addition and a rule for halves at this place. See [ternary.md](ternary.md).

**A product** needs one cycle for each trit of A: X moves one trit to the right, and B is added, subtracted or left out. A trit is 1, -1 or 0, so there is nothing to multiply.

**A quotient** needs two cycles for each of its 16 digits. *Work* makes three times the rest and takes the divisor off, or adds it when their signs differ. *Back* looks which of the two is nearer to 0, with the divisor or without it, and keeps that one. The digit is 1, -1 or 0. 1 / 4 gives 1, -1, 1, -1, ...: a third less a ninth plus a 27th, and so on.

## Who uses it

A program may not use ports. In TernDOS it asks the kernel with **`INT 34`**, a trap that is made for nothing else: A and B hold the numbers, C the order. Afterwards A has the result and C the status. The handler is `math_order` in `os/kernel/trap.asm`.

The functions behind `+ - * /` in Tern C call it by themselves (`os/lib/mathchip.asm`). Measured with `FLOATS /T` on 2026-12-27, two wait states, in clock cycles, with the call:

| | with the chip | software | |
|---|---|---|---|
| `a + b` | 60 | 147 | 2.5 times as fast |
| `a - b` | 61 | 192 | 3.1 |
| `a * b` | 76 | 152 | 2.0 |
| `a / b` | 97 | 375 | 3.9 |
| 1 + 1/4 + 1/9 + ... with 1000 numbers | 304,086 | 935,081 | 3.1 |

The numbers change by a few cycles from run to run, with the caches. Most of the 60 cycles are the way to the chip: the call, the trap and at least five accesses to ports.

Comparing and changing whole numbers to floats and back stay in software. They take 14 to 58 cycles there, less than or about as much as the way to the chip.

- **Nobody sees the numbers of another.** Interrupts are off in the trap. A calculation is begun, waited for and read without a break, and neither another program nor another thread of the same one comes between. The registers need not be saved at a switch. The price is that an interrupt may wait about 60 cycles, 12 millionths of a second.
- **An order that is none gives 0.** Otherwise a program could read what the one before it has calculated.
- **An empty socket.** The chip answers 0, and the library goes on by itself, for the rest of the program. This works in the middle of a calculation, too. `math_chip(1)` in `math.h` looks again, `math_chip(0)` leaves the chip alone.
- **Older programs** contain the software and never ask. They run as before. Compile them again to make them faster.

### A program on the bare machine

In kernel mode the ports are open:

```asm
        MOV   A, 1000
        OUT   145, A
        MOV   A, 4              ; whole number to float
        OUT   144, A
.wait:  IN    A, 144
        TST   A
        JGT   .wait
        IN    A, 147            ; 1000.0
```

## The switch

SW4 on the board gives the chip its power, the pin POWER. With the switch at - the chip drives nothing, hears nothing and forgets everything, as if it were not there. A real chip would be pulled out of its socket; a wire is easier to watch.

On the Hardware page the switch is **Math chip**. It works while the computer runs. A snapshot remembers it.

## How fast is the chip itself?

Its longest path takes 141 ns. The clock of the board has to wait longer for the processor, so U25 does not slow it down. The board did not become slower with it: see [timing.md](timing.md).

## Look at it

- **Explorer, U25.** The first view shows blocks with the numbers as you write them (`-0.125`). The other view has the real gates.
- `FLOATS /T` in TernDOS compares both ways.
- Stop the machine in a program with floats, choose the gate engine and step cycle by cycle: *step* in the sequencer goes from load to pack.

## What is simplified

- There is no infinity and no "not a number". Too large becomes the largest number, 0 / 0 is 0. STATUS says so, but the library does not pass it on.
- There are no functions such as sine or root. `math.h` makes them out of the four operators.
- Real chips of this kind had registers of their own and took orders out of the instruction stream. This one is a device with ports, like the others on the board.

## Try it

1. `FLOATS /T`, then take the chip out and run it again. Which operator loses most, and why?
2. Write a loop that divides by 7 and another that multiplies by 1/7. Are the results the same? Which is faster, with the chip and without?
3. A quotient takes two cycles for a digit. What would the chip need to do it in one?
