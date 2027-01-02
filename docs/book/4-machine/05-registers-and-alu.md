# 5. The registers and the ALU

**Level:** School (12 to 17) for the picture, College for the details.
**You need:** chapters 2 to 4 of this part and Part 1, chapter 3 (arithmetic by hand).
**You will have:** a map of the circuits that *compute*: the register file, the ALU with its four units and the flags, the shifter, the multiplier and divider. Every operation of the next chapters ends in one of these.

## The simple story

A processor is a very fast clerk with a few **drawers** (registers) and one **calculator** (the ALU). A step is: take two numbers out of drawers, put them into the calculator, say which button to press, put the answer into a drawer. Everything else in a computer is how to do that millions of times a second in the right order.

The T18 has **nine drawers** that hold 18 trits each. They have names:

| Field | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| Register | SP | FP | Y | X | A | B | C | D | E |

Two trits name nine registers exactly: no number of a drawer is wasted. (A binary machine names 8 with three bits, or 16 with four.) SP is the **stack pointer** and FP the frame pointer, which programs use to call functions (Part 3). A, B, C, D, E, X, Y are for you.

## The register file

The register file is nine copies of the register of chapter 4, plus the circuits to read and write them.

| Part | What it does |
|---|---|
| write decoder | splits each address trit into "is −", "is 0", "is +", ANDs them with the enable, and picks one of nine load lines |
| two write ports | one result and one stepped address can be written in the same cycle; if both name the same register, **port 1 wins** |
| two read ports | each is two levels of three-way selectors (MUX3): the first trit picks a group, the second a register |
| bypass | if a value is being written this cycle, the read port takes it straight from the write port instead of waiting a cycle |

Measured: 447 gates, 162 flip-flops, 14,560<!--=u1/core/registers.transistors--> transistors, depth 4, longest path 16.03 ns ([datapath.md](../../hardware/datapath.md)).

## The ALU

ALU stands for arithmetic and logic unit. This one has four units working side by side, and one trit, *unit*, chooses which result passes with a single row of MUX3:

![The ALU, block level (generated)](schematics/block-alu.svg)

| `unit` trit | Unit | Operations |
|---|---|---|
| − | shifter | SHL, SHR, ROL |
| 0 | adder | MOV, NEG, ADD, ADC, SUB, SBB, CMP |
| + | logic unit | NTI, SGN, PTI, AND, CNS, OR, MSK, XOR, ABS |
| + | decimal unit | DAA, DAS (shares the place with the logic unit; the one at rest gives 0) |

The operations not wanted are **switched off by forcing their inputs to 0** (GATE0 gates), so their gates do not switch and use no current.

### One decoder, a few control trits

A decoder turns the four trits of OP (the operation number, chapter 8) into control trits for the units:

| Operation | USE_A | FACTOR (B into adder) | USE_CARRY | Result |
|---|---|---|---|---|
| MOV | off | + | off | 0 + B |
| NEG | off | − | off | 0 − B |
| ADD | on | + | off | A + B |
| ADC | on | + | on | A + B + carry |
| SUB, CMP | on | − | off | A − B |
| SBB | on | − | on | A − B + carry |

FACTOR is a **full trit** that goes to a MUL gate at every trit of B: +1 passes B, −1 turns every trit around, 0 switches B off. So MOV, NEG, ADD and SUB are all the same adder with different control trits. In binary the same job needs an extra "add 1" for the negative.

Try it. This is the program `arith.asm` that you can run yourself; the output is the literal result of `tern run --bare --trace`:

```
_start:  MOV A, 5
         MOV B, 7
         ADD A, B
         SUB B, A
         CMP A, 12
         SETEQ C
         MOV D, -42
         ABS E, D
         SGN X, D
         MUL A, B
         HLT
```

```
    1000  _start        MOV A, 5                 A 0 to 5
    1002  _start+2      MOV B, 7                 B 0 to 7
    1004  _start+4      ADD A, B                 A 5 to 12, S 0 to +
    1005  _start+5      SUB B, A                 B 7 to -5, S + to -
    1006  _start+6      CMP A, 12                S - to 0
    1008  _start+8      SETEQ C                  C 0 to 1
    1009  _start+9      MOV D, -42               D 0 to -42
    1011  _start+11     ABS E, D                 E 0 to 42, S 0 to +
    1012  _start+12     SGN X, D                 X 0 to -1, S + to -
    1013  _start+13     MUL A, B                 A 12 to -60
    1014  _start+14     HLT
The program has ended after 11 instructions and 52 cycles.
```

Look at `CMP A, 12`: S goes from − to 0 and no register changes, because CMP computes A − 12 only for the flags. `SETEQ C` then makes C = 1 because S = 0 means equal.

### The logic unit

Nine functions, chosen by a two-trit code FN. All nine are computed at once and two rows of MUX3 pick the answer:

| Operation | Function on each trit | Gate |
|---|---|---|
| AND | the lower of A, B | MIN |
| OR | the higher | MAX |
| XOR | sum modulo 3, no carry | SUM |
| MSK | product (mask: keep, clear, negate) | MUL |
| CNS | common trit, else 0 | CONS |
| NTI, PTI | per trit, only B | NTI, PTI |
| SGN | the sign of B as a word | LEAD tree |
| ABS | B times its own sign | MUL |

**Example** (run on the machine): A = 21 = `01T10`, B = 34 = `011T1`.

| Operation | Trit by trit | Result |
|---|---|---|
| AND | MIN: 0,1,T,T,0 | `01TT0` = 27 − 9 − 3 = **15** |
| OR | MAX: 0,1,1,1,1 | `01111` = 27 + 9 + 3 + 1 = **40** |
| XOR | SUM: 0, T, 0, 0, 1 | `0T001` = −27 + 1 = **−26** |

The pairs of trits, left to right, are (0,0), (1,1), (T,1), (1,T), (0,1). SUM gives 0, T, 0, 0, 1 for XOR. The machine printed `E 21 to -26` for `XOR E, B`. For CNS the pairs give 0, 1, 0, 0, 0 = `01000` = **27**, and the machine printed `Y 21 to 27`. MSK is the trit product, 0, 1, T, T, 0 = 15, and the machine printed 15 for it too. (Program and trace: `tern run --bare --trace` on the instructions MOV, AND, OR, XOR, MSK, CNS with A = 0t1T10 and B = 0t11T1.)

### The flags

Two trits of the result are saved after an arithmetic operation:

* **C**, the **carry**, is the carry out of the adder (−, 0 or +).
* **S**, the **sign**, is the sign of the *exact* result, before wrapping: S = C if C is not 0, otherwise the sign of the 18 trits.

That second rule is special to this machine. S comes from `LEAD(COUT, sign of result)`: carry first, sign second. So `CMP` is right even when the subtraction does not fit in 18 trits. There is no separate "overflow" flag: in balanced ternary a carry and an overflow are the same event.

> **And in binary?** A binary processor keeps several flags for the same job: zero (Z), carry (C), sign (S or N) and overflow (V), because for two's complement numbers a carry out and an overflow are different events, and a comparison of signed numbers needs `S xor V`. The T18 gets the same answers from two trits: the sign S (−, 0, +) is already a three-way result, and the carry C. Where ternary is worse: a trit is more than a bit to store and to route, and a compare-and-branch that gets all of this from two trits is no faster than the binary one in cycles. It is smaller and simpler to explain, nothing more.

### The shifter

A shift left multiplies by 3 and a shift right divides by 3 and **rounds to the nearest**, because the trit that falls off is worth at most a third. The machine confirms it: `SHR Y, X, 1` with X = 14 gives 5 (14 / 3 = 4.67). The shifter does the whole count (−13 to +13) in one pass with three rows of MUX3: rows that rotate by 1, 3 and 9 places, and the three trits of the count (each −1, 0, +1) pick direction and amount. After the rows a mask clears the places a shift must leave empty; ROL keeps them.

Measured: 101 gates, depth 8, 33.55 ns.

## The multiplier and divider

Multiplying 18 trits by 18 trits is slow if done in one go, so the machine does it **one trit per cycle** with a single adder and three registers. In every cycle:

1. look at the lowest trit of the multiplier;
2. add B, nothing or −B to the high half (the MUL gate: pass, clear or flip);
3. shift the pair of registers down by one place.

After 18 cycles the product is in the two words. There are no partial products to prepare and no sign rules, because the trits are already signed. MUL, MULH, DIV and MOD each take **20 cycles** in the Execute stage (18 plus two). A division by zero is found in the second cycle and raises a trap.

On the machine (literal output of `tern run --bare --trace`):

```
    1005  _start+5      DIV C, B                 C 100 to 14, S 0 to +
    1007  _start+7      MOD D, B                 D 100 to 2
    1011  _start+11     DIV X, B                 X -100 to -14, S + to -
    1013  _start+13     MOD Y, B                 Y -100 to -2
    1018  _start+18     MUL A, B                 A 100000000 to -32104772, S - to +, C 0 to +
```

Division truncates toward zero and the remainder has the sign of the dividend: −100 / 7 = −14 and −100 mod 7 = −2. The last line multiplies 100,000,000 by itself: the true product, 10¹⁶, does not fit in 18 trits (the largest word is 193,710,244), so MUL leaves the low word −32,104,772 and sets C = +, "the high word is not zero". MULH would give the high word, 25,811,748.

> **Exactly (Advanced).** The divider picks *nearest* quotient trits (each −1, 0 or +1), so the remainder stays close to zero, even negative for a positive dividend. A last cycle repairs the sign. The multiplier/divider has 346 gates, 58 flip-flops, and a longest path of 167.01 ns in the ripple version, longer than the adder alone. Details and full cycle traces: [datapath.md](../../hardware/datapath.md).

## Exercises

1. Which register has the register-field value −2? Which holds the stack pointer?
2. Compute by hand: A = 21, B = 34. What are `AND`, `OR` for A = `01T10`, B = `011T1`? (Use MIN and MAX; the answers are in this chapter.) Then compute `NTI` of A trit by trit.
3. Write 9841 and −9841 in trits. What is S after `CMP A, B` with A = 9841 and B = −9841?
4. SHR by 1 of −14: what do you get? Check that it is the nearest integer to −14 / 3.
5. (College) The multiplier takes 20 cycles. How long (in nanoseconds at 5 MHz) does MUL A, B take compared with ADD A, B (1 cycle)? What is the best way to compute A × 3 on this machine?
6. (College) Explain why `S` is `LEAD(COUT, sign)` and not just "the sign of the 18-trit result". Give an example pair with A − B that does not fit in 18 trits.

## Answers

1. −2 is Y (the third register of the table); SP is −4.
2. AND: MIN trit by trit gives `01TT0` = 15. OR: MAX gives `01111` = 40. NTI turns every trit into − except a − trit, which becomes +. On the whole 18-trit word of 21 all the upper trits (0) become −, so the result is `TTT…T` with a single + at the place of the 9s: −193,710,244 + 2 × 9 = −193,710,226. The machine printed exactly that for `NTI C, A`.
3. 9841 = `111111111` (nine plus trits) and −9841 = `TTTTTTTTT`. `CMP A, B` computes A − B = 19,682 > 0, so S = +.
4. −14 / 3 = −4.67 and the nearest integer is −5, so the shift gives −5 (the table of [ternary.md](../../hardware/ternary.md) lists −14 → −5). Dropping the lowest trit is already rounding.
5. 20 cycles at 200 ns per cycle = 4 µs against 0.2 µs. A × 3 is best done with `SHL A, A, 1` (one cycle, shift left by one trit).
6. Suppose A = 193,710,244 (the largest word) and B = −193,710,244. A − B = 387,420,488, which does not fit. The adder gives a carry C = + and a wrapped result whose sign could be anything; S = C = + is correct because the exact result is positive. With only the sign of the wrapped result the comparison A > B could come out wrong.
