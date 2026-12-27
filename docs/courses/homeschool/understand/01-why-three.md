# Unit 1: Why three? An honest comparison

**Level:** School (14 to 18). Boxes marked College go further.
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 (or the first parts of the book), a calculator or `CALC`, paper.
**You will have:** a student who can compute the "cost" of a number system, say why three comes out slightly best in one model, and also say why that does not make ternary computers better.

![Bars showing the cost of writing a number near a million in base 2, 3, 4, 5 and 10. Base 3 is the lowest bar, by a very little.](cost.svg)

*Figure 1: Cost = base × number of digits needed, for numbers up to a million. Base 3 wins by one unit of forty.*

## The aim

Everybody asks "is ternary better?". This unit gives the careful answer in three parts: **a model** in which three wins, **a reason** why the win is tiny, and **the facts** that decide the matter in real machines.

## What to say and do

1. Ask: "How many digits do you need to write a million in base 10? In base 2?" Six, and twenty. Do it with powers: 2¹⁹ = 524,288 is too small, 2²⁰ = 1,048,576 is enough.
2. Define a model of hardware cost. A digit with `r` values needs a wire with `r` levels, and something like `r` parts to hold it. So the **cost** of a number is `r × d`, where `d` is the number of digits.
**3.** Make the table together, for numbers up to 1,000,000:

| base `r` | digits `d` | cost `r × d` |
|---|---|---|
| 2 | 20 | 40 |
| 3 | 13 | 39 |
| 4 | 10 | 40 |
| 5 | 9 | 45 |
| 10 | 6 | 60 |

Check one on the machine: 3¹³ is 3 × 3 × ... thirteen times; 3¹² = 531,441 is too small, and 3¹³ is 1,594,323, enough.

```text
C:\>CALC 531441 * 3
  decimal  1594323
  trits    000010000 000000000     0t10000000000000
  base 27  030000                  0z30000
  trytes   high 81, low 0
```

For numbers up to a billion: base 2 costs 60, base 3 costs 57, base 4 costs 60, base 5 65, base 10 90.
4. Say: "In this model **three is the best whole base**." (The best base of all, if it could be any real number, is *e* ≈ 2.718. Three is the closest whole number.) The book proves it in [Radix economy and its honest limits](../../../book/6-deep/01-radix-economy.md).
5. Now **take the model apart.** The win is 39 against 40: 2.5 per cent. And the model is too kind to three:
   - A ternary part is bigger than a binary one. In the design of this machine, an inverter has 8 transistors (against 2 in binary), a two-input MIN or MAX has 16 (against 6 for AND or OR), a SUM gate has 36 (against 12 for XOR). The book gives the numbers in [chapter 12 of Part 6](../../../book/6-deep/12-ternary-history-and-today.md).
   - Three levels in the same voltage window have half the noise margin (Stage 2, unit 1).
   - Binary has about seventy years of factories, tools, and people.
6. Ask your student to write one honest sentence: *"Ternary is ... in ..., but ... in ... ."* They will need it at the end of the course.

> **For the curious (College).** The model says the cost of one number is `r × log_r N = (r / ln r) × ln N`. The factor `r / ln r` is smallest at `r = e`. At `r = 2` it is 2.885, at `r = 3` it is 2.731, at `r = 4` it is 2.885 again (4 and 2 tie). The three-way advantage over two is 5.4 per cent in the continuous model and below 3 per cent for a million because of the rounding of the digits.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "So ternary is better by 2.5 per cent." | The model is not the machine | Ask: "What does the model leave out?" Make the student list three things |
| Forgetting to round the number of digits up | 3¹² is too small | Always check that `r^d` is at least the biggest number |
| "Real computers use binary only because of habit." | Habit is part of it | Ask for the physical reasons too: margins, gate sizes |

## How to see that it was understood

Ask: "Base 4 costs 40, the same as base 2. Why does nobody build a base 4 computer for that reason?" Because a four-level wire has even smaller noise margins and bigger gates, and the model says it is no better.

**Next:** [worksheet 1](01-why-three-worksheet.md), then [unit 2](02-balanced-arithmetic.md).
