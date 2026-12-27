# 5. What a computer is

**Level:** Start (age 8 to 11) for the first sections; School (12 to 17) for the last two.
**You need:** chapter 1 (writing numbers with three signs) and, for the last part, chapter 3.
**You will have:** a picture of a computer as a clerk with a notebook and a list of orders, a **paper computer** that you can play with a friend, and the first look at the real TERN-1.

## A clerk, a list and a notebook

Imagine a clerk in a small room.

* On the wall is a long **list of orders**. Each order is a short sentence: "Put 5 in drawer A", "Add drawer A to drawer B", "Go back to order 3".
* There are a few **drawers**, each with a number in it.
* The clerk has a finger on the list. They read the order under the finger, do it, and move the finger to the next order.

That is all a computer is, if you are honest. The clerk is the **processor**. The list of orders is the **program**. The drawers are the **registers**. The clerk doesn't understand anything. They never get tired and they are extremely fast: the TERN-1's clock beats five million times a second, and the clerk does one small step in about two beats (Part 4, chapter 6).

| In the story | In the computer |
|---|---|
| clerk | processor |
| list of orders | program, in the memory |
| drawers the clerk uses all the time | registers |
| finger on the list | program counter |
| a big wall of shelves, each with a number | memory |

![A list of four orders on a wall, a clerk, and three drawers A, B and C. An arrow points from the clerk to the second order.](clerk.svg)

*Figure 1: The clerk, the list and the drawers.*

## Memory: a long row of boxes

![A row of six boxes with the numbers 5, 0, 12, minus 3, 487 and 42. Under them are the addresses 1000 to 1005.](memory-row.svg)

*Figure 2: Memory is a row of boxes. The address says which box.*

Memory is a very long row of boxes. Each box holds a small number and has an **address** (a number that tells which box). The TERN-1's box is a **tryte**: nine trits. A tryte holds 3⁹ = 19,683 different values, from −9,841 to +9,841.

| Name | Size | Different values | Range |
|---|---|---|---|
| trit | 1 sign | 3 | −1 to +1 |
| tryte | 9 trits | 19,683 | −9,841 to +9,841 |
| word | 18 trits (2 trytes) | 387,420,489 | −193,710,244 to +193,710,244 |

The drawers of the processor are **words**. The TERN-1 has 1,594,323 trytes of working memory (RAM), 4,782,969 more in a second block (the upper RAM) and 19,683 trytes of memory that cannot be changed (ROM), where the first orders are kept.

> **Stop here if you like.** A computer is a clerk, a list and a notebook of numbers. Everything else is detail.

## Orders are numbers too

A thing to wonder at: the orders of the list are also **kept as numbers** in the memory. The order `ADD A, B, 42` ("put into A the sum of B and 42") is stored as the two numbers `487` and `42`. The clerk looks the number up in a table and finds out what it means. In Part 4, chapter 6, you decode `487` by hand.

So a program is just a row of numbers in memory, and the processor reads them one after the other. That means a program can be *stored*, *copied* and *changed*, like any other data.

## A paper computer

Let's play a computer on paper. You need a pencil, a paper, and a friend who plays the clerk.

**The drawers.** Write three drawers on the paper: **A**, **B**, **C**. All hold 0.

**The orders** (the clerk understands only these five):

| Order | What the clerk does |
|---|---|
| `MOV A, 5` | put the number 5 in drawer A |
| `ADD B, A` | add the number in A to the number in B, leaving the result in B |
| `SUB A, 1` | take 1 from the number in A |
| `JNZ A, n` | if A is **not zero**, go to order number n; else go on to the next |
| `STOP` | stop |

**The program** (the list):

```
1:  MOV A, 5
2:  MOV B, 0
3:  ADD B, A
4:  SUB A, 1
5:  JNZ A, 3
6:  STOP
```

(`MOV B, 0` puts 0 in drawer B.) Play it. After each order, write down the drawers. Here is what you should get. Check yours:

| Step | Order | A | B |
|---|---|---|---|
| 1 | `MOV A, 5` | 5 | 0 |
| 2 | `MOV B, 0` | 5 | 0 |
| 3 | `ADD B, A` | 5 | 5 |
| 4 | `SUB A, 1` | 4 | 5 |
| 5 | `JNZ A, 3` (A is 4, go to 3) | 4 | 5 |
| 6 | `ADD B, A` | 4 | 9 |
| 7 | `SUB A, 1` | 3 | 9 |
| 8 | `JNZ A, 3` | 3 | 9 |
| ... | | | |

At the end drawer B holds 5 + 4 + 3 + 2 + 1 = **15**. The program has added the numbers 1 to 5 using a **loop** (going back to order 3). That is what makes computers strong: the clerk goes round and round the same orders very fast.

## The same program on the real TERN-1

The real machine has an order called `DJNZ` ("decrement and jump if not zero") that does steps 4 and 5 at once. Here is the same program for the TERN-1, written in its **assembler** (the plain-text form of the orders):

```
_start:  MOV A, 5
         MOV B, 0
loop:    ADD B, A
         DJNZ A, loop
         HLT
```

You can run it with the command `tern run --bare sum5.asm --trace`. This is what the computer printed (literally):

```
    1000  _start        MOV A, 5                 A 0 to 5
    1002  _start+2      MOV B, 0
    1004  loop          ADD B, A                 B 0 to 5, S 0 to +
    1005  loop+1        DJNZ A, loop             A 5 to 4
    1004  loop          ADD B, A                 B 5 to 9
    1005  loop+1        DJNZ A, loop             A 4 to 3
    1004  loop          ADD B, A                 B 9 to 12
    1005  loop+1        DJNZ A, loop             A 3 to 2
    1004  loop          ADD B, A                 B 12 to 14
    1005  loop+1        DJNZ A, loop             A 2 to 1
    1004  loop          ADD B, A                 B 14 to 15
    1005  loop+1        DJNZ A, loop             A 1 to 0
    1007  loop+3        HLT
The program has ended after 13 instructions and 31 cycles.
```

Read the columns: the number on the left is the **address** in memory where the order is (1000, 1002, 1004, ...). `B 0 to 5` means "drawer B changed from 0 to 5". After 13 orders and 31 clock beats the program ends, and drawer B holds 15.

Notice the addresses. `MOV A, 5` is at 1000 and `MOV B, 0` at 1002: each takes **two trytes** (the order, and the number 5 or 0). `ADD B, A` is at 1004 and takes one tryte, so `DJNZ` is at 1005. `DJNZ` takes two trytes (the order, and where to jump to), so `HLT` is at 1007.

## What happens inside (School)

The clerk's day is the same for every order: **fetch** the order from memory, **decode** it (look up what it means), **execute** it (do it), perhaps use **memory**, and **write back** the result in the drawer. These are the five stages of the T18 processor of Part 4. A processor like this one does the five stages for *five different orders at the same time*, like five cooks on an assembly line, and that is why the TERN-1 does a step in 2.0 clock beats on average in the loop of Part 4, chapter 6.

## Bits and trits: what is different

A bit has two values and a trit has three. A trit holds 1.58 bits (log₂ 3 = 1.585). Nothing that a three-valued computer can do is something that a two-valued one can't. It is a different *way* of doing the same things, with some real differences:

| Difference | Binary | TERN-1 |
|---|---|---|
| negative numbers | needs a trick (two's complement) | turn every sign around |
| rounding when you shorten | a rule that you have to apply | cutting signs off rounds to the nearest |
| "less, equal, more" | two steps | one sign |
| price | simpler, cheaper switches | a switch with three positions is bigger and harder to build |

The last row is the honest one. Part 6, chapter 1 asks "is three really the best number to count with?" and answers with numbers.

## Exercises

1. In the paper computer, what is in A and B after step 12? (Keep playing.)
2. Change the program so that it adds 1 + 2 + 3 instead of 1 to 5. What is in B at the end?
3. A tryte holds 19,683 values. How many does a word hold? (Hint: a word is two trytes.)
4. Write a program for the paper computer that adds 3 to drawer A four times with a loop, starting with A = 0. (Use drawer C for the 3 and drawer B as the counter.) What does A hold at the end?
5. (School) What is the memory of the TERN-1 in trits, if RAM has 1,594,323 trytes and the upper RAM 4,782,969? How many bits would that be (about)?
6. (School) The real run needs 13 orders for the loop of five rounds. How many orders does the same program need for n rounds? (Count: 2 before the loop, 2 per round, 1 at the end.)

## Answers

1. After step 12: steps 9, 10, 11, 12 are `ADD B, A` (A = 3: B = 12), `SUB A, 1` (A = 2), `JNZ A, 3` (go to 3), `ADD B, A` (A = 2: B = 14). So A = 2 and B = 14 after step 12.
2. For three rounds with `MOV A, 3`: B = 3 + 2 + 1 = 6.
3. 19,683 × 19,683 = 387,420,489 values (3¹⁸). The range is −193,710,244 to +193,710,244.
4. For example: 1: `MOV C, 3`, 2: `MOV B, 4`, 3: `ADD A, C`, 4: `SUB B, 1`, 5: `JNZ B, 3`, 6: `STOP`. A holds 12 at the end (3 + 3 + 3 + 3).
5. (1,594,323 + 4,782,969) × 9 = 6,377,292 × 9 = 57,395,628 trits. In bits that is about 57,395,628 × 1.585 = 91 million bits.
6. 2 + 2n + 1 = 2n + 3. For n = 5 that is 13 ✓.
