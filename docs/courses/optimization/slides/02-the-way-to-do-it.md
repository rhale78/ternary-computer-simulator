# Week 2: The way to do it first

**Kind:** Slides
**Level:** School and College.
**Time:** 90 minutes

You can spend a week making a slow method a little faster. Or you can ask whether there is a better method. Ask that first.

> **Notes.** Lab: [Lab 2](../labs/02-the-way-to-do-it.md). Quiz 1 is this week.

## Try it first

You have a list of 500 words. You want to find 100 words in it. How would you do it? How many comparisons does your way need for one word?

> **Notes.** Take answers before showing the program. Usually someone says "sort it", sometimes someone says "a dictionary". Ask what a dictionary does inside.

## Way 1: one after the other

Look at the first word, then the second, and so on until you find it.

```c
for (int i = 0; i < WORDS; i++) {
    if (strcmp(text[i], text[k * 5]) == 0) {
        found++;
        break;
    }
}
```

It is short and it is right. On average it looks at about half of the list.

## Way 2: sorted, always in the middle

Sort the list once. Then look in the middle. Is your word before it or after it? Throw away the other half. Repeat.

```mermaid
flowchart LR
    A[500 words] --> B[250] --> C[125] --> D[63] --> E[...] --> F[1]
```

About nine looks are enough for 500 words. This is called **binary search**. The word "binary" means "in two halves" here. It works the same on a ternary computer.

## Way 3: a table, the place worked out

Make a table with 1,459 places. From the letters of a word, calculate a number. That number is the place where the word lives. Is the place taken? Take the next free one.

To find a word, calculate the same number and look there. This is a **hash table**.

## The measurement

Cycles for each word found:

| Way | `tern cc` | `CC` in TernDOS |
|---|---|---|
| one after the other | 12,732.2 | 14,794.4 |
| sorted, binary search | 776.9 | 905.4 |
| hash table, 1,459 places | 238.8 | 273.1 |

With `tern cc -O2` the numbers are 12,735.3, 790.1 and 240.2. Nothing worth mentioning changes.

Compare the columns with the rows. The better compiler gives a little. The better way gives very much.

> **Notes.** -O2 is even slightly slower for the second way. Small differences like this go both ways. Do not read meaning into them.

## What it costs

A better way is not free.

| Way | Before you can search | Memory | When the list changes |
|---|---|---|---|
| one after the other | nothing | the words | add at the end |
| sorted | sort once | the words and an order | keep it sorted |
| hash table | fill the table | a table larger than the list | put it in its place |

For ten words and one search, way 1 is the right choice.

> **Stop here if you like.** The main point is made: choose the method before you tune the code. What follows is a second way to use the same idea.

## The fastest work is the work you do not do

The screen is full and a new line comes. The old way: copy every line one place up.

On the TERN-1 the text screen does not copy at all any more. The display chip is told to **show another part of the memory**. The page slides, and nothing moves.

## And when you must copy

In the graphics mode a whole picture must move when it scrolls. There a chip called the **block mover** copies, and the processor does not.

| Scrolling a graphics picture | cycles |
|---|---|
| before | 162,000 |
| with the block mover | 94,000 |

The first idea removed the work. The second gave it to someone who does it faster. Ask for the first before the second.

> **Notes.** Advanced part: ask what else changes with a sliding page. Every program that writes to the screen must now ask where the visible part begins. A removed cost often comes back as a rule that others must follow.

## The checksum, a look ahead

Our checksum also has a better way. The textbook works bit by bit. One can instead work out 256 answers once and look them up for each byte. That is a change of method, and next week you will see it. Before it comes a change that keeps the method and alters only how a number is stored.

| Level | cycles for each byte (`tern cc`) |
|---|---|
| 1 textbook, a library for 32 bits | 3717.5 |

## What you can do now

- compare three ways to search and say what each costs
- say when the simple way is the right one
- ask of any slow part: can I skip this work?

Next week: the same steps on data in a better form.
