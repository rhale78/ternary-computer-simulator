# Unit 5: From gates to an adder

**Level:** School (14 to 18).
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 units 2, 3 and 5; `ADDER`.
**You will have:** a student who derives the half adder and full adder from the gates, counts the gates and the delay of an *n*-trit adder, and sees why the ripple is the slow part.

```mermaid
flowchart LR
    a0[trit 0] --> FA0[full adder] --> s0[sum 0]
    b0[trit 0] --> FA0
    FA0 -- carry --> FA1[full adder] --> s1[sum 1]
    FA1 -- carry --> FA2[full adder] --> s2[sum 2]
```

*Figure 1: A ripple adder. Each carry waits for the one before it.*

## The aim

The adder is the first thing a computer has to do right. This unit asks: how many gates, how many steps, and can it be faster?

## What to say and do

**1.** **Half adder.** Two trits `a` and `b`. The sum trit is `a SUM b` (add, then wrap into −1..1). The carry is `a CONS b`: if `a` and `b` are equal it is that value, else 0. Check: `1 + 1` gives sum `T` (−1) and carry `1`, as 3 − 1 = 2. Look at the machine's own table for 25 + 38:

```text
C:\>ADDER 25 38
    25 =      10T1
    38 =      111T

place    a  b  carry in    half  c1    sum  carry out
    1    1  T      0       0     0     0    0
    3    T  1      0       0     0     0    0
    9    0  1      0       1     0     1    0
   27    1  1      0       T     1     T    1
   81    0  0      1       0     0     1    0
  243    0  0      0       0     0     0    0
  729    0  0      0       0     0     0    0
 2187    0  0      0       0     0     0    0
 6561    0  0      0       0     0     0    0

The gates say 63, the processor says 63.
```

2. **Full adder.** Two half adders and one more gate, `ANY`, to join the carries (at most one of the two carries is non-zero). Draw it with 5 gates, as in the lesson *An adder from five gates*.
3. **Count.** An *n*-trit ripple adder has *n* full adders: 5*n* gates; for 18 trits, 90 gates. Each carry passes through two gates, so the longest path is about 2*n* gate delays.
4. **The slow part.** With `n = 18`, the answer of the top trit waits for 17 carries. A designer can look ahead at several trits at once to guess carries, and pay for it with more gates. [Carry-free addition and adder depth](../../../book/6-deep/05-carry-free-addition.md) shows what that does.
5. Ask: "How would you check an adder?" With a table of cases on paper, then with the machine. The `ADDER` program does the whole sum for you, and its last line compares two ways: *The gates say 63, the processor says 63.* The design page [timing](../../../hardware/timing.md) shows how the speed of the adders enters the clock of the machine.

> **Compare with binary.** A binary full adder has the same structure, with XOR and AND gates, and each carry waits in the same way. A ternary adder has fewer places for the same range (13 against 20 for a million), so a shorter ripple, but each step is slower and bigger. Which wins depends on the technology, and no argument on paper decides it.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Count of gates differs from the book | Different gate sets | State your set: 2 SUM, 2 CONS, 1 ANY per full adder |
| Carry confused with sum | They look alike | Run `ADDER` and read the columns |
| "Faster is always better" | Gates cost area and power | Ask what the price is |

## How to see that it was understood

Ask: "If you add 2 three-trit numbers, how many carries can ripple?" At most two between the three places, and the third carry leaves the number.

**Next:** [worksheet 5](05-from-gates-to-adder-worksheet.md), then [unit 6](06-memory-clock-and-alu.md).
