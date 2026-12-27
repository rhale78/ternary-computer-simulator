# Unit 7: Be the computer

**Level:** Start (8 to 11).
**Time:** about 45 minutes, then 15 minutes for the worksheet.
**You need:** paper, a pencil, an eraser, and four sticky notes or small cards.
**You will have:** a child who has played every part of a computer on paper, and can name them: input, memory, processor, output.

```mermaid
flowchart LR
    I[Input: keys] --> P[Processor: does one step]
    P <--> M[Memory: numbered boxes]
    P --> O[Output: screen]
```

*Figure 1: The four parts of every computer, also of this one.*

## The aim

Your child sees that a computer is not magic. It is a **very fast, very careful person with a list of orders**, a row of numbered boxes to remember things in, and a window to show answers. The machine of this course does exactly this, only with numbers in three signs.

## Prepare

Draw a row of eight boxes on paper and number them 1 to 8. This is the **memory**. Put a sticky note called PROCESSOR next to it, with a place for one number: the **hand** (the number it is holding right now).

## The paper machine

The paper machine understands four orders. Each order has a number of a box.

| Order | Meaning |
|---|---|
| `LOAD 3` | take the number out of box 3 and hold it in your hand |
| `ADD 4` | add the number in box 4 to what is in your hand |
| `STORE 5` | write what is in your hand into box 5 |
| `SHOW 5` | say aloud what is in box 5 |

The real machine of this course works in the same way, with different names (`LD`, `ADD`, `ST`); you meet them in the later stages.

## What to say and do

**1.** Write 4 in box 1 and 3 in box 2. Write the **program** on a separate sheet, a list of orders:
```text
LOAD 1
ADD 2
STORE 3
SHOW 3
```
2. You are the **boss**: you read one order at a time and say it. Your child is the **processor**: it does what the order says, and nothing else. After each order it says what is in its hand.
3. At the end box 3 holds 7. Your child shows it. Ask: "Say it with the three signs." Answer `1T1`.
4. Swap roles. Now your child writes a program: "double the number in box 1" (LOAD 1, ADD 1, STORE 2, SHOW 2) and you do it.
5. Ask: "Where was the program? Where were the numbers?" On the paper machine both are on paper. In the real machine **both are in memory**, as numbers. That is a surprise and a great idea.

> **Compare with binary.** A computer that counts in twos has the same four parts. What changes is only the numbers inside, and the parts that make them. Nobody sees the difference on the outside. Ternary is not "faster" for a user. It is a different way to build the same idea. The honest part: a ternary part costs more to build today, and the whole industry is made for binary.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The child "does extra" such as adding without being told | People are clever. Computers are not | Make a rule: the processor only does what the order says |
| Mixing up the box number and the number in the box | Both are numbers | Draw the box number small outside the box, the content big inside |
| Confusion about "hand" and "memory" | The hand is one number only | Put a real small card on the table for the hand |

## How to see that it was understood

Ask for a program that adds the numbers in boxes 1 and 2 and puts the answer in box 3, without looking at the sheet. Four orders, in this order: `LOAD 1`, `ADD 2`, `STORE 3`, `SHOW 3`.

**A little history.** Computers that count in threes are real. A machine called Setun was developed at Moscow State University in 1958, and about fifty were built after it ([sources: a paper of the HAL archive](https://hal.archives-ouvertes.fr/hal-01568401) and the [article Setun](https://en.wikipedia.org/wiki/Setun)). TERN-1 is a new design in the same number system, not a copy of it.

**Next:** [worksheet 7](07-be-the-computer-worksheet.md), then [unit 8, the second review](08-review-2.md).
