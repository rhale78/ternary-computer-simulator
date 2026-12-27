# 1. The scale

**Level:** Start (age 8 to 11). The box at the end is for College.
**You need:** counting, and [Part 1](README.md).
**You will learn:**

- to weigh with three weights
- to write a number with three signs

## Three places

A weight lies on the left, on the shelf or on the right. That is one trit. Another trit is not explained again.

![A scale with an apple of 2 grams on the left and a weight of 3 grams on the right](scale.svg)

*Figure 1: An apple of 2 grams and the weight of **1** gram balance the weight of 3 grams.*

> **In words.** On the left pan are the apple and the weight 1. On the right pan is the weight 3. The beam is level.

> **Try it.** Cut four cards and write 1, 3, 9 and 27 on them.

> **Compare with binary.** With the weights 1, 2, 4 and 8, all on one side, you reach 15. With 1, 3, 9 and 27 you reach 40.

> **Careful.** `1T` is one number and not two: 3 − 1 = 2.

> **For teachers.** Real weights make this chapter last a whole lesson.

> **Stop here if you like.** You know the whole idea.

> **For the curious (College).** There are 3ⁿ ways to lay n weights, and each gives another number.

## On the machine

This program says what an apple weighs:

```tercet file=APPLE.TCT
let apple = 3 - 1   // the scale of this chapter
say "The apple weighs {apple} grams."
```

```text
H:\>TCT /R APPLE.TCT
The apple weighs 2 grams.
```

The same in BASIC is in [APPLE.BAS](code/APPLE.BAS), and the library in [the system](../../../os/lib/scale.c).

```mermaid
flowchart LR
    A[apple] --> S{balanced?}
    S -- yes --> W[write it down]
    S -- no --> A
```

## Exercises

1. What number is `1T0`?
2. (School) Which numbers can two weights weigh?
3. (Research) Is there a better set of weights?

## Answers

1. `1T0` = 9 − 3 = 6.
2. From −4 to 4: nine numbers.

   Each of them has one way only.

Next: [the glossary](../2-look/glossary.md#balanced-ternary).
