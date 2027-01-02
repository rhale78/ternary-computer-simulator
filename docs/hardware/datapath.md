# Datapath: adders, ALU, shifter, multiplier, divider, conditions, registers

The datapath is the set of circuits that compute with words. They live in `src/TernarySim.Hardware/Datapath` (`Adders.cs`, `Words.cs`, `Shifter.cs`, `Alu.cs`, `MulDiv.cs`, `Conditions.cs`, `RegisterFile.cs`, `Logic.cs`). The processor (`processor.md`) wires them into the pipeline. All numbers on this page come from a throwaway program that elaborates each module and runs the counters and the timing analysis of `src/TernarySim.Circuits`; the traces are copied from the program's output; columns that carry nothing (S, C, ZERODIV) are removed and skipped cycles are marked with `...`.

## Measured sizes

Module = the C# builder, gates = gate cells, flops = flip-flop cells, transistors = sum over the cells (`gates.md`), depth = longest chain of gates (`Design.Depth`, counted from a register output or input to a register input or output), time = the longest path in nanoseconds by `TimingAnalysis` with the timing model of `timing.md`. For modules that have no register the time is from input to output.

| Module | Gates | Flops | Transistors | Depth | Longest path ns |
|---|---|---|---|---|---|
| `FullAdder` | 5 | 0 | 128 | 3 | 7.50 |
| `Ripple(3)` | 15 | 0 | 384 | 7 | 16.16 |
| `Ripple(9)` | 45 | 0 | 1,152 | 19 | 42.52 |
| `Ripple(18)` | 90 | 0 | 2,304 | 37 | 82.08 |
| `Select(9)` | 113 | 0 | 2,816 | 11 | 28.00 |
| `Select(18)` | 258 | 0 | 6,432 | 14 | 45.41 |
| `Words.Sign(18)` | 17 | 0 | 306 | 5 | 8.12 |
| `Words.IsZero(18)` | 18 | 0 | 312 | 6 | 9.39 |
| `Words.SumSign(18)` | 35 | 0 | 738 | 6 | 10.82 |
| `Shifter.Barrel()` | 101 | 0 | 1,321 | 8 | 33.55 |
| `Conditions.Build()` | 6 | 0 | 70 | 4 | 4.77 |
| `Alu` (ripple adder) | 835 | 0 | 14,178 | 46 | 109.26 |
| `Alu` (carry-select adder) | 1,003 | 0 | 18,306 | 31 | 92.66 |
| `DecimalAdjust` | 187 | 0 | 4,000 | 21 | 76.71 |
| `MulDiv` (ripple) | 346 | 58 | 9,831 | 56 | 167.01 |
| `MulDiv` (carry-select) | 514 | 58 | 13,959 | 36 | 143.85 |
| `RegisterFile` | 438 | 162 | 14,488 | 4 | 16.03 |
| ALU/control decoder `ControlTable` (processor) | 204 | 0 | 2,938 | 7 | 14.31 |

## Adders

### The full adder

Adding trits works like adding digits. The sum of two trits and a carry in lies between −3 and +3, which two trits can hold (−4 to +4). `Adders.FullAdder` has five gates:

| Gate | Inputs | Output |
|---|---|---|
| `half_sum` (SUM) | A, B | the sum of A and B, modulo 3 |
| `half_carry` (CONS) | A, B | the carry of that sum |
| `sum` (SUM) | half_sum, CIN | the result trit S |
| `second_carry` (CONS) | half_sum, CIN | a second carry |
| `carry` (ANY) | half_carry, second_carry | COUT |

A carry only appears when both inputs agree and are not zero (1 + 1 = 2 = 3 − 1, or −1 − 1 = −2 = −3 + 1), which is exactly what CONS computes. The two carries can never both be +1 or both be −1, so ANY (the sign of their sum) joins them. A carry of −1 is normal, which is why the adder also subtracts (below). Depth 3; 128 transistors.

Worked example, 5 + 7 = 12. In trits 5 = `1TT`, 7 = `1T1`, from the lowest trit up:

| Trit | A | B | Carry in | Sum | Digit | Carry out |
|---|---|---|---|---|---|---|
| 0 | T | 1 | 0 | 0 | 0 | 0 |
| 1 | T | T | 0 | −2 | 1 | −1 |
| 2 | 1 | 1 | −1 | 1 | 1 | 0 |

The result is `110` = 9 + 3 = 12. The carry out of trit 1 is −1, a negative carry, and the next trit takes it.

### Ripple adder

`Adders.Ripple(width)` chains one full adder per trit (`fa0` ... `fa17`; path `u1/core/execute/alu/adder/fa3`). The carry runs through two gates per stage (CONS, then ANY), so the depth is 2 × width + 1: 7 for 3 trits, 19 for 9, 37 for 18 (measured). Gate count is 5 × width. It is the smallest adder, and the 18-trit one takes 82.08 ns in the timing model.

A binary adder with the same range would need ⌈18 × log₂ 3⌉ = 29 bit stages (`Adders.cs` says so in its documentation text); the ternary adder needs 18 stages but a much more complex stage.

### Carry-select adder

`Adders.Select(width)` (name `SelectAdder18`) splits the word into blocks of 3, 4, 5, 6, ... trits (each block one trit longer than the one before). The first block is a plain ripple adder. Every later block is a `CarrySelectBlock` that does not wait for its carry. It contains three ripple adders, one for each carry in the block can receive (−1, 0, +1; modules `if_minus`, `if_zero`, `if_plus`), and a row of three-way selectors (`MUX3`) that picks the right sum when the carry arrives. One `MUX3` per sum trit and one for the block's carry out.

For 18 trits the blocks are 3, 4, 5, 6 trits. The gate count is 15 + (60 + 5) + (75 + 6) + (90 + 7) = 258, which matches the measurement. The carry passes each later block in one selector (one MUX3 delay) instead of in 2 × block gates, so the depth is 14 instead of 37, and the longest path is 45.41 ns instead of 82.08 ns. The price is 2.9 times as many gates (258 against 90) and 2.8 times the transistors.

In the processor the choice is `CpuOptions.FastAdder`: the board `TERN1` uses the ripple adders, `TERN1Fast` the carry-select adders (`processor.md`, `board.md`). The web server starts with `TERN1Fast`; the switch **Carry-select adder** in Hardware changes to the other. A path into the adder such as `alu/adder/fa3` exists only in `TERN1`; in `TERN1Fast` the lowest full adder is `alu/adder/block0/fa0`.

## Words: sign, zero test, and sign of a sum

| Module | Function | Gates / depth |
|---|---|---|
| `Words.Sign(18)` | The sign of a word: the highest trit that is not 0. | 17 / 5 |
| `Words.IsZero(18)` | + when every trit is 0. It is the sign tree followed by one ISZ gate. | 18 / 6 |
| `Words.SumSign(18)` | The sign of A + B without a carry. | 35 / 6 |

In balanced ternary the lower trits together can never outweigh the leading non-zero trit (the sum of all lower trits is at most (3^*k* − 1) / 2 < 3^*k*, the weight of the trit above), so the sign of a word is that of its leading non-zero trit. A tree of `LEAD` gates (`LEAD(HI, LO)` = HI unless HI is 0, then LO) finds it in ⌈log₂ 18⌉ = 5 levels for 18 trits. One tree answers "negative", "zero" and "positive" at once.

`SumSign` uses the same dictionary-order argument: the sign of A + B equals the sign of the leading non-zero trit of the tritwise sign of (A_i + B_i), with an ANY gate per trit pair, so no carry travels. It takes 6 gate levels where a ripple add takes 37. The divider uses it to compare a remainder with a divisor.

## The ALU

`Alu.Build(new AluOptions(FastAdder))` computes one result and two flags from two words. Ports: OP (4 trits, the operation number of the instruction set, role Control), A, B (18 trits), CIN (1 trit), SIN (the S flag, 1 trit) → Y (18 trits), S, C, and SUM_S, the sign of A + B for `DJNZ`. It handles the operations numbered 5 to 22 and 28 to 30 (`MOV` to `PTI`, `CNS`, `DAA` and `DAS`). Multiply, divide and the memory and jump operations are not here.

Four units work side by side. The decimal unit shares its place with the logic unit: whichever is not wanted gives 0, and an ANY gate per trit joins the two. One trit named **unit** chooses the result with one row of `MUX3`:

| unit | Value of the trit | Unit | Operations |
|---|---|---|---|
| − | −1 | shifter | SHL, SHR, ROL |
| 0 | 0 | adder | MOV, NEG, ADD, ADC, SUB, SBB, CMP |
| + | +1 | logic unit | NTI, SGN, PTI, AND, CNS, OR, MSK, XOR, ABS |
| + | +1 | decimal unit | DAA, DAS |

A decoder (`AluDecoder`, synthesised from a table, see `Logic.Synthesize` below) turns OP into control trits. The inputs of the units that are not wanted are forced to 0 with GATE0 so their gates do not switch:

| Operation | unit | USE_A (adder A) | FACTOR (B into adder) | USE_CARRY | Others |
|---|---|---|---|---|---|
| MOV | 0 | off | + (B) | off | result = 0 + B |
| NEG | 0 | off | − (−B) | off | result = 0 − B |
| ADD | 0 | on | + | off | A + B |
| ADC | 0 | on | + | on | A + B + CIN |
| SUB, CMP | 0 | on | − | off | A − B |
| SBB | 0 | on | − | on | A − B + CIN |
| SHL, SHR, ROL | − | | | | SHIFT on; RIGHT for SHR; ROT for ROL |
| logic operations | + | off | 0 (B off) | off | LOGIC on; FN selects the function |

`FACTOR` is a full trit that goes to a `MUL` gate (trit product) on every trit of B: +1 passes B, −1 flips every trit of it and 0 switches the adder's B input off. Subtraction needs no extra step: flipping every trit of B already gives −B. (Binary must also add 1 for two's complement.) MOV and NEG use the adder too, as 0 + B and 0 − B.

**Logic unit.** `LogicUnit` has nine functions chosen by a two-trit code FN. The high trit picks a group of three, the low trit one of them; all nine are computed at once and two levels of `MUX3` select. The unary functions use only B.

| FN value | High, low trit | Operation | Gate |
|---|---|---|---|
| −4 | −, − | NTI | NTI on every trit of B |
| −3 | −, 0 | SGN | the sign of B (`Words.Sign`), as a word with the sign in trit 0 |
| −2 | −, + | PTI | PTI on every trit of B |
| −1 | 0, − | AND | MIN(A, B) |
| 0 | 0, 0 | CNS | CONS(A, B) |
| 1 | 0, + | OR | MAX(A, B) |
| 2 | +, − | MSK | MUL(A, B) |
| 3 | +, 0 | XOR | SUM(A, B) |
| 4 | +, + | ABS | MUL(B, sign of B): multiplying every trit by the sign of the word gives the absolute value |

There are 3^9 = 19,683 possible functions of two trits (binary has 16), so an instruction set can only offer the useful few.

**Decimal unit.** `DecimalAdjust` works on six digits of three trits. It first multiplies the word by SIN, so that all digits are to be positive. Each digit then says one trit about itself: + generates a carry (or borrow) in any case, 0 passes on the one from below, − stops it. The carry into a digit is therefore the first of these trits below it that is not 0, which is what a LEAD gate finds, and the chain of LEAD gates gives all six in a few levels. A small adder per digit takes 10 off or puts 10 on, and at the end the word gets its sign back. The sign must come from the S flag: finding it in the word again would put a second long way behind the first one. That mattered; the first version, with selectors as the carry chain, held the whole board down to 4.08 MHz, and this one allows as much as before.

**Flags.** C is the carry out of the adder (`COUT`), or the seventh digit from the decimal unit. S, the sign flag, is `LEAD(COUT, sign of result)`: the carry first, then the result sign when the carry is 0. This makes comparisons correct even when the result does not fit in a word. CMP computes A − B like SUB; it does not write its result to a register (`instruction-set.md`).

Size: with ripple adders the ALU is 835 gates, 14,178 transistors, depth 46, 109.26 ns longest path. With carry-select adders it is 1,003 gates, 18,306 transistors, depth 31, 92.66 ns (counted 2026-12-25). The adder is not all of the path: the result select and the sign tree follow it.

## Shifter

`Shifter.Barrel()` moves all 18 trits by a count of −13 to +13 in one pass (101 gates, depth 8, 33.55 ns). The count is the low three trits of the second operand (`T3.ShiftCount`). Each count trit controls one row of `MUX3`, which rotates the word by 1, 3 or 9 places: down, stay, or up, and the three weights 1, 3, 9 (with trits −1, 0, +1) cover every distance from −13 to +13. Binary needs five rows and a way to turn around.

The rows only **rotate**. The reason is that balanced counts mix directions: the count 2 is 3 − 1, so a plain shift would first move the word down one place and lose a trit there. After the last row a mask (made by a decoder on the count) clears the places that a shift must leave empty; ROL keeps them all. Shifting right drops trits, and in balanced ternary that rounds to the nearest number (`ternary.md`). Ports: A, N (count), RIGHT, ROT.

**DOT** uses the MSK row. The 18 products leave the ALU as its result, and `Words.SumOfTrits`, a tree of full adders in the Memory stage, adds them up. In the ALU the tree would have to finish before the sign flag, and the clock would have fallen from 6.7 to 5.5 MHz.

## Multiplier and divider

`MulDiv.Build(fastAdder)` does MUL, MULH, DIV, MOD, MULW and DIVM one trit per cycle with one adder, three registers (`high`, `low`, `operand`) and a small state counter. It takes `MulDiv.Cycles` = 18 + 2 = **20 cycles** from the first cycle with START to the cycle with DONE (both included); a division by zero finishes after 2 cycles and raises ZERODIV. A and B are taken in the first cycle; START and OP must stay until DONE; dropping START abandons the work.

**Multiplying.** The high and low words form a 36-trit register. Initially `high` is 0 and `low` is A. In every cycle:
1. look at the lowest trit of `low`;
2. add B, nothing or −B to `high`, as that trit is +1, 0 or −1 (a trit times a word is pass, clear or flip: the MUL gate);
3. shift the pair (`high`, `low`) down one place.

After 18 cycles `low` holds the low word of the product and `high` the high word. There are no partial products to prepare and no sign rules, because the digits are already signed. MUL gives `low`, MULH gives `high`. The three-trit state register `count` is −13 (`TTT`, all minus) while idle, which is also its reset value. A start loads −5 (`T11`), and it then counts up by one each cycle to +13 (`111`, all plus), where DONE is raised; one more step wraps back to −13. That is 19 values after idle; the first cycle with START only loads A and B.

**Dividing** works the other way. It moves the dividend up into `high` one trit per cycle and tries to take the divisor away: each quotient trit may be −1, 0 or +1, so the remainder stays as close to zero as possible. That gives the *nearest* quotient, not the truncated one. The last cycle **repairs** it: if the remainder has the wrong sign (it must have the sign of the dividend), the same adder moves the remainder by one divisor or the quotient by one. The result equals `a / b` truncated toward zero and `a % b` with the sign of the dividend (`Semantics.Alu`).

**Both halves at once.** When MULH is ready, the product's low word stands in `low`, and when MOD is ready, `low` holds the quotient, which may still be wrong by one. The adder is busy with the remainder in that cycle. So a chain of 18 half adders (`MulDivStep`) adds the missing 1 or −1 to `low` and gives it out as OTHER. MULW and DIVM keep both. OTHER leaves Execute on the wires for a value to store, which these two do not need, and the Memory stage passes it on as if it had been loaded.

**Real trace**, multiplying 7 × 6 on the ripple version (`MulDiv.Build(false)`, gate simulator). `step` is the state register in trits (low trit last printed), `low` is the register that shifts down while the product arrives at the top:

```
cycle  1: step=TTT high=     0 low=        0 operand=   0 DONE=-
cycle  2: step=T11 high=     0 low=        7 operand=   6 DONE=-
cycle  3: step=0TT high=     2 low=        2 operand=   6 DONE=-
cycle  4: step=0T0 high=    -1 low=-129140162 operand=   6 DONE=-
cycle  5: step=0T1 high=     2 low=-172186884 operand=   6 DONE=-
cycle  6: step=00T high=     1 low=-186535791 operand=   6 DONE=-
cycle  7: step=000 high=     0 low=  66961566 operand=   6 DONE=-
   ... (cycles 8 to 19: high stays 0, low is divided by 3 each cycle)
cycle 19: step=110 high=     0 low=       126 operand=   6 DONE=-
cycle 20: step=111 high=     0 low=        42 operand=   6 DONE=+ Y=42
   result Y=42 after 20 cycles (expected 42)
```

Each cycle adds B times the lowest trit of `low` to `high`, then the pair shifts down one place: the lowest trit of the new `high` falls into the top of `low`, and the trit of A that was just used falls off the bottom. So while it runs `low` is part A and part product (A = 7 is `1T1`, trits +1, −1, +1, then zeros; the step with trit −1 adds −6 and `high` goes negative: −1 in cycle 4). From cycle 8 on the remaining trits of A are 0, so the register only shifts; at DONE `low` holds the product 42.

Division 100 ÷ 7 on the same module:

```
cycle  1: step=TTT high=     0 low=        0 operand=   0 DONE=-
cycle  2: step=T11 high=     0 low=      100 operand=   7 DONE=-
   ... (cycles 3 to 14: the dividend moves up into the high word, high stays 0)
cycle 15: step=10T high=     0 low= 159432300 operand=   7 DONE=- Y=-6
cycle 16: step=100 high=     1 low=  90876411 operand=   7 DONE=- Y=-3
cycle 17: step=101 high=    -3 low=-114791255 operand=   7 DONE=- Y=-3
cycle 18: step=11T high=    -3 low=  43046723 operand=   7 DONE=- Y=-2
cycle 19: step=110 high=    -2 low=129140168 operand=   7 DONE=- Y=2
cycle 20: step=111 high=     2 low=        14 operand=   7 DONE=+ Y=14
   result Y=14 after 20 cycles (expected 14)
```

In cycle 20 `low` is the quotient 14 and `high` the remainder 2. In cycles 17 to 19 the remainder in `high` is negative (−3, −3, −2) although the dividend is positive, because the digits chosen so far were nearest, not truncating; the repair at the end gives the remainder the sign of the dividend. Other results from the same program, all after 20 cycles and equal to `Semantics.Alu`:

| Operation | A | B | Result |
|---|---|---|---|
| MOD | 100 | 7 | 2 |
| DIV | −100 | 7 | −14 |
| MOD | −100 | 7 | −2 |
| MUL | 100,000,000 | 100,000,000 | −32,104,772 (low word), C = + (the high word is not 0) |
| MULH | 100,000,000 | 100,000,000 | 25,811,748 |
| DIV | 5 | 0 | DONE and ZERODIV in cycle 2, result 0 |

The size: ripple version 346 gates, 58 flip-flops (`high` 18, `low` 18, `operand` 18, state 3, dividend sign 1), 9,831 transistors, 56 gate levels, 167.01 ns minimum period. With carry-select adders 514 gates, 13,959 transistors, 36 gate levels, 143.85 ns. (Buffers on the PHASE and TIMES wires are part of it; see `timing.md`.)

## Condition check

`Conditions.Build()` (module `ConditionCheck`) turns the flags S (sign) and C (carry) and a two-trit condition code CC into one binary answer YES (6 gates, depth 4). The code was laid out so that this circuit stays small:

- one equality gate (`SAME`) of the sign against the low code trit covers LT (sign −), EQ (0) and GT (+);
- a high trit of − inverts that, which gives GE, NE and LE;
- a high trit of 0 leaves room for "carry clear", "always" and "carry set" (the low trit −, 0, +).

| Condition | Code value | High trit | Low trit | YES when |
|---|---|---|---|---|
| GE | −4 | − | − | S ≠ − |
| NE | −3 | − | 0 | S ≠ 0 |
| LE | −2 | − | + | S ≠ + |
| CC | −1 | 0 | − | C = 0 |
| AL | 0 | 0 | 0 | always |
| CS | +1 | 0 | + | C ≠ 0 |
| LT | +2 | + | − | S = − |
| EQ | +3 | + | 0 | S = 0 |
| GT | +4 | + | + | S = + |

(The code values are those of `Cond` in `src/TernarySim.Isa`: GE −4, NE −3, LE −2, CC −1, AL 0, CS 1, LT 2, EQ 3, GT 4.) A tritwise word in the code value is read as the pair (low, high): code = low + 3 × high.

## Register file

`RegisterFile.Build()` holds the nine registers of the T18 in this order of the two-trit register field (−4 to +4): `sp`, `fp`, `y`, `x`, `a`, `b`, `c`, `d`, `e`. Two trits name exactly nine registers, so no address is wasted (binary needs 3 bits for 8 or 4 bits for 9). Ports: two read addresses RA1, RA2, two write ports each with enable WE, address WA and data WD (18 trits) → RD1, RD2.

- **Write decoder.** Each address trit is split into three yes/no signals (is −, is 0, is +); an AND of one signal per trit and the enable picks one of nine load lines. Line 0 is SP (−4), line 8 is E (+4).
- **Read ports.** Each is a two-level tree of three-way selectors.
- **Bypass.** A register only changes at the clock edge, so a value being written this cycle would be read one cycle late. Each read port compares its address with both write addresses and passes the new value directly.
- **Priority.** If both write ports name the same register, port 1 wins, in the register and in the bypass alike.

Size: 438 gates, 162 flip-flops (9 × 18), 14,488 transistors, depth 4, 16.03 ns. Each register is an instance named by its register (`u1/core/registers/a`) with an output Q, so `ReadRegister` and `WriteRegister` accept the paths (`describing-circuits.md`).

## `Logic.Synthesize`: control tables become gates

Decoders such as `AluDecoder`, `MulDivDecoder` and the `ControlTable` of the processor are not written gate by gate. `Logic.Synthesize(name, inputs, outputs, function, title, summary, doc)` takes a C# function from input values to output values and builds a **shared ternary decision diagram**: every node asks about one input trit and selects (with `MUX3`) between three smaller answers; equal answers are built once; and a node that amounts to a simple gate becomes that gate. At most eight input trits are allowed (`Logic.MaxInputTrits`). The function may return `null` for a value that does not matter (a **don't-care**: for example OP numbers that never reach the ALU, or a binary input at 0), which lets the gates be shared more freely. `StructureTests` keeps the generated modules to at most 40 parts.

Example: the ALU decoder asks about the four trits of OP in some order, and its selectors are named after the question, `by_OP2_5` for trit 2 (see `Alu.cs`).

## Exercises

1. Compute 40 + 40 by hand in balanced ternary (`1111` + `1111`) and list the carry of each trit. Then check with `Adders.Ripple(5)` in a program like the counter of `describing-circuits.md`.
2. The depth of `Ripple(w)` is 2w + 1. For which width does `Select(w)` first have a smaller depth? (Measure it with `Design.Depth`; `Select(9)` is 11 and `Ripple(9)` is 19.)
3. Which ALU operations use the adder with FACTOR − (B flipped), and how do they differ in the decoder table?
4. Divide −100 by 7 by hand with nearest-quotient digits and the repair step. Compare with the real trace above.
