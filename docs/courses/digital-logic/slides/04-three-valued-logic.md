# Lesson 4: logic with three values

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A switch with three positions: no, maybe, yes. What are AND, OR and NOT now? Which of last week's laws still hold? How many gates do you need to build every function? The answers are neat, and some are a surprise.

> **Notes.** Reading: [Part 1, chapter 4](../../../book/1-counting/04-yes-maybe-no.md), [Part 4, chapter 2](../../../book/4-machine/02-gates.md) and, for those who want the proofs, [Part 6, chapter 3](../../../book/6-deep/03-three-valued-logics.md). Lab: [Lab 4](../labs/04-three-valued-lab.md). Quiz 2 is this week.

## Try it first

In the Lab pull two **three-way switches** `A` and `B`, a **MIN** gate and a lamp. Fill in all nine positions. Then replace MIN with **MAX**.

Which of the two gives `-` as soon as one input is `-`? Which gives `+` as soon as one input is `+`?

> **Notes.** Let them guess the rule from the table before you name it. MIN is "the weakest link", MAX is "the strongest".

## Three gates, read as logic

Order the values: `-` < `0` < `+`. Read them as **no**, **maybe**, **yes**.

| Operation | Gate | Rule |
|---|---|---|
| NOT | STI | `-` becomes `+`, `+` becomes `-`, `0` stays `0` |
| AND | MIN | the lower of the two |
| OR | MAX | the higher of the two |

```text
MIN   A \ B   -  0  +        MAX   A \ B   -  0  +
      -       -  -  -              -       -  0  +
      0       -  0  0              0       0  0  +
      +       -  0  +              +       +  +  +
```

On the values `-` and `+` alone they are exactly NOT, AND and OR of last week.

> **Notes.** Printed by the program `tables MIN MAX STI`. The collection of these three is called **Kleene's strong three-valued logic**, after Stephen Kleene (*Introduction to Metamathematics*, 1952).

## What "maybe" does

MIN and MAX give a **definite** answer whenever the definite inputs force it:

- `MIN(-, 0) = -`: one "no" decides, whatever the rest.
- `MAX(+, 0) = +`: one "yes" decides.
- `MIN(+, 0) = 0` and `MAX(-, 0) = 0`: not enough is known.

This is why programs that compute with partial knowledge use this logic. SQL's `WHERE` clause works with true, false and unknown in exactly this way, and so does the `x` of Verilog for AND and OR.

> **Notes.** Be careful with the claims: SQL's three-valued logic and Verilog's x follow the same idea for AND and OR (Kleene), but both have details of their own. The standards are ISO/IEC 9075 (SQL) and IEEE 1364 (Verilog). Do not make them say more than "the same idea".

## Laws that survive and laws that fail

| Law | Holds? |
|---|---|
| Commutative, associative, idempotent, absorption | yes |
| Distributive | yes |
| Double negation ¬¬A = A | yes |
| De Morgan: ¬(A · B) = ¬A + ¬B | yes |
| Complement: A + ¬A = **yes** | **no**: for A = `0` it gives `0` |
| Complement: A · ¬A = **no** | **no**: for A = `0` it gives `0` |

There is **no formula** built from the three gates that is `+` for every input (when all variables are `0`, every formula is `0`). The excluded middle is not a law of this logic: the middle is a real value.

> **Careful.** "Maybe or not-maybe" is still maybe. That is not a bug of the gate; it is what the third value means.

> **Notes.** The proof is one line of induction: a variable is 0, and STI, MIN, MAX of zeros are zero. [Part 6, chapter 3](../../../book/6-deep/03-three-valued-logics.md) has it. In Lab 4 they build MAX(A, STI A) and see `+`, `0`, `+`.

## More gates

| Gate | Rule | What for |
|---|---|---|
| NTI | `+` if the input is `-`, else `-` | detector, "is it minus?" |
| PTI | `-` if the input is `+`, else `+` | detector, "is it not plus?" |
| ISZ | `+` if the input is `0`, else `-` | zero detector |
| ISP | `+` if the input is `+`, else `-` | plus detector |
| SUM | addition modulo 3, as −1, 0, +1 | sum digit of an adder |
| CONS | the common value if both agree, else `0` | carry of an adder |
| ANY | the sign of the sum | joins carries |
| MUL | product | multiplier digit, factor −1, 0, +1 |

```text
SUM   A \ B   -  0  +        CONS  A \ B   -  0  +        ANY   A \ B   -  0  +
      -       +  -  0              -       -  0  0              -       -  -  0
      0       -  0  +              0       0  0  0              0       -  0  +
      +       0  +  -              +       0  0  +              +       0  +  +
```

> **Notes.** SUM(`+`,`+`) = `-` because 1 + 1 = 2 = 3 − 1: the trit that fits. CONS(`+`,`+`) = `+` is the carry. Together they are the half adder of lesson 7.

## Which gates are enough?

Binary: NAND alone builds every function. Ternary has 3⁹ = **19,683** functions of two inputs. What do the three gates STI, MIN and MAX reach?

| Set of gates | One-input functions found (of 27) | Complete? |
|---|---|---|
| STI, MIN, MAX | 4 (and **82** of the 19,683 two-input functions) | no |
| STI, MIN, MAX and the three constants `-`, `0`, `+` | 11 | no |
| STI, NTI, PTI, MIN, MAX | 12 | no |
| the same and the three constants | 27 | **yes** |
| NTI, PTI, CONS | 27 | **yes** |
| NTI, PTI, ANY | 27 | **yes** |

A set of gates is complete if it, together with the constants, builds every one-input function (27 of them) and some two-input function that depends on both inputs. The big surprise: **the obvious gates of ternary logic are not enough** on their own. The detectors NTI and PTI are what you need.

> **Notes.** The numbers are the computed ones of [Part 6, chapter 3](../../../book/6-deep/03-three-valued-logics.md) (program `tools/book-models/clones-unary.mjs`; Słupecki's criterion of 1936). Ask: why are NTI and PTI so important? Because with them you can tell the three input values apart; the Kleene gates cannot, since they treat `0` as "no information".

## Where ternary is worse, or only different

| Point | Binary | Ternary |
|---|---|---|
| Gates in a set that is enough | 1 (NAND) | 3 or more, and the "obvious" ones are not enough |
| Law of the excluded middle | holds | fails |
| Formulas for "always true" | exist | none in Kleene's logic |
| Cost of AND / OR | 6 transistors | 16 |

Where it is **different** in a good way: you can keep a value of "I do not know yet" that never gives a wrong definite answer.

> **Notes.** Do not oversell. Ternary logic in this course is a way to build a particular computer, and it also makes you see the assumptions inside two-valued logic.

## Summary

- STI, MIN and MAX are NOT, AND and OR for the values no, maybe, yes.
- De Morgan and the usual laws hold; the excluded middle does not.
- NTI, PTI, ISZ and ISP detect a value; SUM, CONS, ANY and MUL compute.
- STI, MIN, MAX reach only 82 of 19,683 two-input functions. With NTI and PTI you reach all.

> **Notes.** Hand out Lab 4.

## Exercises

1. Evaluate `MIN(MAX(+, -), STI(0))` and `MAX(MIN(-, 0), MIN(0, +))`.
2. Show with a table of nine rows that `STI(MIN(A, B)) = MAX(STI(A), STI(B))`.
3. For which A is `MAX(A, STI(A))` equal to `+`? Where is it not?
4. Build CONS from MIN and MAX and the constant 0. (Hint: take MAX of the lower and MIN of the higher.)
5. (Harder) SUM(A, B) and CONS(A, B) together give A + B as 3 · CONS + SUM. Check all nine pairs.
6. (Harder) Explain why no formula in STI, MIN, MAX is true for every input.

## Answers

1. First: `MAX(+, -)` = `+`, `STI(0)` = `0`, `MIN(+, 0)` = `0`. Second: `MIN(-, 0)` = `-`, `MIN(0, +)` = `0`, `MAX(-, 0)` = `0`. Both are `0`.
2. A = −, B = −: MIN = −, STI = +; right: MAX(+, +) = +. And so on; in each of the nine rows both sides agree (the Lab checks them in Lab 4).
3. For A = `-` and A = `+` it is `+`; for A = `0` it is `0`, so the excluded middle fails.
4. CONS(A, B) = MAX(MIN(A, B), MIN(MAX(A, B), 0)). If A = B = `+`: MIN is `+`, the second term is `MIN(+, 0)` = 0, so MAX gives `+`. If A = B = `-`: MIN is `-`, the second term is `MIN(-, 0)` = `-`, so `-`. If A and B differ or one of them is 0, the first term is `-` or `0` and the second is `0` or lower, and the result is 0. (The Lab has this circuit as the example "Consensus from MIN and MAX".)
5. Row `+ +`: SUM = −, CONS = +; 3 · 1 + (−1) = 2 ✓. Row `+ −`: SUM = 0, CONS = 0; 0 ✓. Row `− −`: SUM = +, CONS = −; −3 + 1 = −2 ✓. The other six rows give 0 as carry and the sum itself.
6. If every variable is 0 then STI(0) = 0, MIN(0, 0) = 0 and MAX(0, 0) = 0, so every formula built from them is 0. A formula that is `+` for every input would have to be `+` there, too.
