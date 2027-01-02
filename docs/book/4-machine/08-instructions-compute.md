# 8. The instructions that compute

**Level:** School (12 to 17) to College.
**You need:** chapters 5 and 6.
**You will have:** a clear picture of what every arithmetic, logic, shift, multiply, divide and set instruction does, which flags it touches, how many cycles it takes, and one working example each.

The instructions that move data, jump, and talk to the outside are in chapter 9. The reference table is [instruction-set.md](../../hardware/instruction-set.md); this chapter explains it.

## How to read an instruction

Every instruction has a **name**, up to two **registers** and sometimes a **constant**:

```
ADD A, B        A = A + B                 (form R: registers only, 1 tryte)
ADD A, B, 42    A = B + 42                (form I: constant of 9 trits, 2 trytes)
ADD A, B, 100000 A = B + 100000           (form L: constant of 18 trits, 3 trytes)
```

The assembler picks the shortest form that fits. The rule to remember: **form R reads "rd = rd op rs"**, forms I and L read "rd = rs op constant" (three operands).

Flags: **S** (sign of the exact result) and **C** (carry), described in chapter 5. "Flags: S C" means both change; "S, C = 0" means S is set from the result and C is cleared; "none" means the flags stay.

**Cycles** means cycles in the Execute stage in the best case. The pipeline adds bubbles for jumps and loads (chapter 7); they are not counted here.

## Arithmetic

| Instruction | What it does | Why you want it | Flags | Cycles |
|---|---|---|---|---|
| `MOV rd, src` | rd = src (register or constant) | load a constant, copy a register | none | 1 |
| `ADD rd, src` | rd = a + src | add | S C | 1 |
| `SUB rd, src` | rd = a − src | subtract | S C | 1 |
| `ADC rd, src` | rd = a + src + C | add numbers longer than 18 trits: add the low words with ADD, the next words with ADC | S C | 1 |
| `SBB rd, src` | rd = a − src + C | the same for subtraction (a borrow is a carry of −1) | S C | 1 |
| `CMP a, src` | flags of a − src; **no register changes** | compare, then jump or SET | S C | 1 |
| `NEG rd, rs` | rd = −rs | negation: every trit turned around | S, C = 0 | 1 |
| `ABS rd, rs` | rd = \|rs\| | absolute value | S, C = 0 | 1 |
| `SGN rd, rs` | rd = −1, 0 or +1 (the sign of rs) | a three-way answer, in one register | S, C = 0 | 1 |

(`a` is rd in form R and rs in forms I and L.)

**A real run** (`tern run --bare --trace`; the program is in chapter 5):

```
    1002  _start+2      MOV B, 7                 B 0 to 7
    1004  _start+4      ADD A, B                 A 5 to 12, S 0 to +
    1005  _start+5      SUB B, A                 B 7 to -5, S + to -
    1006  _start+6      CMP A, 12                S - to 0
    1011  _start+11     ABS E, D                 E 0 to 42, S 0 to +
    1012  _start+12     SGN X, D                 X 0 to -1, S + to -
```

Things to notice:

* `ADD A, B` changes S from 0 to +: the result 12 is positive.
* `SUB B, A` computes 7 − 12 = −5 and S becomes −.
* `CMP A, 12` computes 12 − 12 = 0: S becomes 0 and **no register changes**.
* `SGN X, D` with D = −42 gives −1. In binary you need a compare and a jump for this; here it is one instruction, and it is the "yes, maybe, no" of Part 1 in one register.

**Why NEG is free.** In balanced ternary −x is x with every trit turned around, one STI gate per trit. The adder does it with its FACTOR trit (chapter 5): MOV, NEG, ADD, SUB are one circuit with different settings.

## Logic: one trit at a time

These work on every trit separately, like AND and OR of binary, but with three values.

| Instruction | Trit by trit | Gate | Flags |
|---|---|---|---|
| `AND` | the lower of the two (minimum) | MIN | S, C = 0 |
| `OR` | the higher (maximum) | MAX | S, C = 0 |
| `XOR` | sum modulo 3, no carry | SUM | S, C = 0 |
| `MSK` | the product: +1 keeps, 0 clears, −1 negates | MUL | S, C = 0 |
| `CNS` | the trit where both agree, else 0 (consensus) | CONS | S, C = 0 |
| `DOT` | the sum of the 18 products, trit by trit: −18 to 18 | MUL, full adders | none |
| `NTI` | + where the trit is −, otherwise − | NTI | S, C = 0 |
| `PTI` | − where the trit is +, otherwise + | PTI | S, C = 0 |

All take one cycle. `AND`, `OR`, `XOR`, `MSK`, `CNS` and `DOT` have forms R, I and L; `NTI` and `PTI` have form R (one input). With a constant as the last operand, the assembler asks for **two** registers plus a constant; for three registers write `MOV` first (the assembler says so if you try `AND C, A, B`).

A real run, A = 21 = `01T10` and B = 34 = `011T1`:

```
    1005  _start+5      AND C, B                 C 21 to 15, S 0 to +
    1007  _start+7      OR D, B                  D 21 to 40
    1009  _start+9      XOR E, B                 E 21 to -26, S + to -
    1011  _start+11     MSK X, B                 X 21 to 15, S - to +
    1013  _start+13     CNS Y, B                 Y 21 to 27
    1014  _start+14     NTI C, A                 C 15 to -193710226, S + to -
    1015  _start+15     PTI D, A                 D 40 to 193710184, S - to +
```

`DOT` answers a question that comes up wherever something is judged by many small signs: 18 of them stand in one word, each −1, 0 or 1, and 18 weights in another. Each sign is added, left out or subtracted, as its weight says. A binary processor counts equal bits for that, which takes two instructions, and it has no weight for "does not matter".

You checked AND, OR, XOR, MSK and CNS by hand in chapter 5. Two notes:

* `NTI` and `PTI` work on all **18 trits**. The zeros above the 5 trits of A turn into − (for NTI) or + (for PTI). That is why the results are large.
* The gate `MSK` is the way to switch trits off: B = `0 1 1 0 0 ...` as a mask keeps only the trits where B is +1.

### Decimal adjust: DAA and DAS

A coded-decimal number (six digits of three trits, each digit 0 to 9, all with the sign of the number) is added with ADD, but ADD does not know about decimals: 7 + 5 gives 12 in one place. `DAA` (after an addition) and `DAS` (after a subtraction, or an addition of numbers with different signs) put it right. They read the flag S of the instruction **just before**, which must be the exact sign of the raw sum; nothing that changes S may stand between. The rule is in [spec 01-isa.md](../../spec/01-isa.md), "Decimal adjust". Flags: S, C = the seventh digit; 1 cycle. DAA follows `ADD` or `ADC`, as in `ADD A, 0` then `DAA A`. (A test on a raw 1000, which is not a packed decimal number, printed `A 1000 to 1459`; the packed format is in [09-packed-text.md](../../spec/09-packed-text.md).)

## Shifts and rotations

| Instruction | What it does | Flags | Cycles |
|---|---|---|---|
| `SHL rd, rs, n` | rd = rs shifted left by n places = rs × 3ⁿ | S, C = 0 | 1 |
| `SHR rd, rs, n` | rd = rs shifted right by n places, **rounded to the nearest** | S, C = 0 | 1 |
| `ROL rd, rs, n` | rd = rs rotated left by n places; trits that leave at the top enter at the bottom | S, C = 0 | 1 |

The count n is the low 3 trits of the second operand (−13 to +13); a negative count goes the other way. Forms R and I. A real run:

```
    1016  _start+16     MOV A, 5                 A 21 to 5
    1018  _start+18     SHL B, A, 2              B 34 to 45
    1020  _start+20     SHR C, B, 1              C -193710226 to 15
    1022  _start+22     MOV X, 14                X 15 to 14
    1024  _start+24     SHR Y, X, 1              Y 27 to 5
    1026  _start+26     MOV A, 1                 A 5 to 1
    1028  _start+28     ROL D, A, -1             D 193710184 to 129140163
```

* `SHL B, A, 2`: 5 × 3² = 45. 
* `SHR C, B, 1`: 45 / 3 = 15.
* `SHR Y, X, 1`: 14 / 3 = 4.67, which rounds to **5** (not 4). Dropping a trit in balanced ternary rounds to the nearest number, because the dropped trit is worth at most ⅓ of the unit left (proof in Part 6, chapter 2).
* `ROL D, A, −1`: 1 rotated one place the other way: the + trit at the bottom moves to the top (place 17): 3¹⁷ = 129,140,163.

## Multiply, divide, set

| Instruction | What it does | Flags | Cycles |
|---|---|---|---|
| `MUL rd, src` | low word of a × src | S; C = sign of the high word | 20 |
| `MULH rd, src` | high word of a × src | S, C = 0 | 20 |
| `DIV rd, src` | a / src, truncated toward zero | S, C = 0 | 20; by zero: 2, then trap −2 |
| `MOD rd, src` | remainder, with the sign of the dividend | S, C = 0 | 20; by zero: as DIV |
| `MULW rd, rs` | rs × rd: the low word goes to rd, the high word to rs | S of the high word, C = 0 | 20 |
| `DIVM rd, rs` | rs / rd: the quotient goes to rd, the remainder to rs | S of the remainder, C = 0 | 20; by zero: as DIV |
| `SETcc rd` | rd = 1 if the condition cc holds, else 0 | none | 1 |

`MULW` and `DIVM` have two results. Whoever takes a number apart into digits needs the quotient and the remainder at every step, and with `DIV` and `MOD` the same division runs twice, 40 cycles for one digit:

```
        MOV   B, 10
        DIVM  B, A          ; A was 1234: now B is 123, and A is 4
```

The number to divide stands in the **second** register here. The next instruction waits one cycle if it needs the first register, whose value comes as late as a loaded word.

While a multiplication runs, everything behind it in the pipeline waits (one MUL costs 20 cycles for the instruction, 26 cycles for `MOV A,7; MOV B,6; MUL A,B; ADD A,1; HLT`, CPI 6.50). To multiply by 3, use SHL (1 cycle).

The **condition codes** are the same for SET, JMP, CALL and RET:

| Name | GE | NE | LE | CC | AL | CS | LT | EQ | GT |
|---|---|---|---|---|---|---|---|---|---|
| Code | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
| True when | S ≠ − | S ≠ 0 | S ≠ + | C = 0 | always | C ≠ 0 | S = − | S = 0 | S = + |

`SETEQ C` after `CMP A, 12` with A = 12 gave `C 0 to 1` in the run of chapter 5.

## Exercises

1. Which instruction would you use to (a) copy B into A, (b) turn the sign of A, (c) get −1, 0 or +1 from A, (d) see whether A is bigger than B without changing a register?
2. Compute 14 / 3, 13 / 3 and 12 / 3 with SHR 1 (nearest) and with DIV (truncated). Write both results.
3. A = `1T1` and B = `T11`. Work out `AND`, `OR` and `MSK` trit by trit, give the trits and the decimal value.
4. (College) `ADD A, B` where both are 193,710,244 (the largest word). What do S and C become, and what does A hold? Why is there no overflow flag?
5. (College) Why does MUL set C = "sign of the high word"? What does C = 0 tell the program that follows?
6. (College) A program adds two 36-trit numbers (A1:A0 and B1:B0, low words first). Write the two instructions.

## Answers

1. (a) `MOV A, B`; (b) `NEG A, A`; (c) `SGN B, A`; (d) `CMP A, B` and then `SETGT` or a jump on the flags.
2. SHR 1: 14 → 5 (4.67 rounds up), 13 → 4 (4.33), 12 → 4. DIV: 4, 4, 4. They differ when the remainder is 2 (14 = 3 × 4 + 2): the shift rounds, DIV truncates.
3. Pairs from the left: (1,T), (T,1), (1,1). AND (minimum) gives T, T, 1 = `TT1` = −9 − 3 + 1 = −11. OR (maximum) gives 1, 1, 1 = `111` = 13. MSK (product) gives T, T, 1 = `TT1` = −11 (here the same as AND, because no pair has two −1 trits).
4. The exact sum is 387,420,488 = 3¹⁸ − 1, which is one less than the number of values of 18 trits, so it does not fit. The machine gives (run with `tern run --bare --trace`): `ADD A, B` with A = B = 193,710,244 gives `A 193710244 to -1, S 0 to +, C 0 to +`. A holds −1 (the sum minus 3¹⁸), C = + says that the true result is one carry above, and S = + gives the sign of the exact sum. The number of values that A can hold is 3¹⁸; a carry out of the top trit *is* "too big" in either direction, so one flag serves.
5. The product of two 18-trit numbers has up to 36 trits. MUL gives the low 18; C = + or − tells the program that the high word is not zero (the result did not fit), and C = 0 that the low word alone is the product.
6. `ADD A0, B0` then `ADC A1, B1`: ADC adds the carry of the low words into the high words.
