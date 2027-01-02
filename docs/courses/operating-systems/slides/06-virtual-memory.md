# Week 6: Virtual memory

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program uses addresses. The memory it really has is somewhere else, and may be less than it asks for. A map between the two makes both true. This lesson runs a small kernel that does demand paging, and finds the cliff where it stops working.

> **Notes.** Reading: [Virtual memory](../../../hardware/virtual-memory.md) (all of it; it is short) and [Memory and protection](../../../book/5-inside/04-memory-and-protection.md). Lab: [Lab 6](../labs/06-virtual-memory.md). TernDOS itself does **not** use virtual memory for its programs: the guard protects but does not map. The sample `PAGES.ASM` is a small kernel that does. Say this at the start.

## Try it first

You have a folder of eight numbered sheets but a desk for three. You are asked for sheets in turn: 1, 2, 3, 4, 5, 6, 7, 8, and then again from 1, and so on. Each time the sheet is not on the desk, an assistant fetches it and puts another back.

How many times does the assistant go to the shelf in two rounds? What if you only worked with sheets 1 to 3?

> **Notes.** Sixteen and three. The first number is the page-ins the sample counts; the second is "the working set fits". Ask which sheet the assistant should put back (the next lesson of the lab).

## Words

| In the story | In the machine |
|---|---|
| a sheet | a **page**: 729 trytes |
| a place on the desk | a **frame**: 729 trytes of real memory |
| the shelf | a disk (the sample uses the upper RAM) |
| the note "sheet 5 lies on the left" | an entry in the page guard |
| the assistant | the kernel, called by a trap |

**Demand paging**: a page comes into memory when the program asks for it, and not before.

## One address, step by step

1. the program uses address 510,000 (its page 700 and a bit)
2. the page guard looks page 700 up: **no entry**: trap -4
3. the kernel's handler reads `CAUSE` (the page number is in it), finds a free frame (or throws one out, writing it back to the shelf if it changed), and copies the page in
4. it enters page → frame in the guard, and does `RETI`
5. the **same instruction** runs again, and now the guard knows the page

The program never knows. It only runs slower.

> **Compare with binary.** The idea is the same on x86-64 and RISC-V. The differences are of form: here a page is 729 trytes and the kernel fills the table by software after a trap, as MIPS did; most binary processors walk a table in memory by hardware. One trit says "no entry, read, read and write". The comparison table is in the hardware page.

## The sample

`PAGES.ASM`: a tiny kernel, and a program that writes 72 numbers into pages 700 to 707 and adds them. Three frames. The screen shows one row for each frame and one letter for each page that came in.

```text
$ tern run --bare pages.asm
Screen:
A  D  G  B  E  H
 B  E  H  C  F
  C  F  A  D  G
```

16 page-ins for 8 pages, because after the first round the page needed next is always the one that was thrown out last. `A` to `H` are the pages; `D` replaced `A`, and so on.

> **Notes.** The kernel in the sample throws out the oldest page ("first in, first out"). With a loop one page longer than memory that is the worst choice. A student will propose "throw out the one that came last"; for this loop that is good; for others it is bad. The lab asks for the numbers.

## Fewer pages, and one more than there is room for

The program works on `PAGES` pages. The same code, three frames, different numbers of pages:

```text
$ tern run --bare pages.asm     (with .equ PAGES changed to 3, 4 and 8)
PAGES 3: The program has ended after 7,371 instructions and 17,609 cycles.
PAGES 4: The program has ended after 27,746 instructions and 63,105 cycles.
PAGES 8: The program has ended after 55,461 instructions and 125,447 cycles.
```

| Pages | Instructions | Page-ins |
|---|---|---|
| 3 | 7,371 | 3 |
| 4 | 27,746 | 8 |
| 8 | 55,461 | 16 |

Three pages fit the three frames. **Four pages cost nearly four times as much**, for one more page. That is **thrashing**: the machine spends its time moving pages and does little else.

> **Notes.** The counts of page-ins come from reading the letters on the screen of each run (3 letters, 3 + 3 + 2, 6 + 5 + 5); the instruction counts are printed above. The cliff is the point of the lesson. Real systems measure the **working set** and refuse to start another program when it would not fit.

## What it cost, and what it gave

| Gave | Cost |
|---|---|
| more address space than memory | a trap for each miss. In the sample, 678 instructions of the program need 4,635 cycles; all of it, with the kernel's work, needs 125,447 cycles |
| every program may use the same addresses | the guard must be emptied at every switch to another program (no mark of the owner) |
| a page that does not exist is simply not there: protection | the kernel needs a policy: which page to throw out |

## What is simplified

One instruction at a time while mapped (the cache and pipeline are stopped for mapped programs: the book says so), no right for "run", no mark of the owner. The shelf is memory, not a disk: with a real disk the kernel would run another program while the page comes.

## What you can do now

- follow one address through the guard, the trap and the handler
- say what a page, a frame and demand paging are
- measure the cliff between "fits" and "does not fit"
- say what TernDOS does *not* do (it has no virtual memory for programs)

Next week: two threads, one number, and a lost addition.
