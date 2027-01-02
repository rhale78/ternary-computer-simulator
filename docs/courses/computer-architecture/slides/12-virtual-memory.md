# Lesson 12: protection and virtual memory

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Several programs share one memory, and none may read or write the others'. A program may want more memory than the machine has. One mechanism, the page table (here the **page guard**), serves both. This lesson runs a program in the ordinary mode, watches the guard refuse it, and counts what demand paging costs.

> **Notes.** Reading: [virtual memory](../../../hardware/virtual-memory.md) and [Part 4, chapter 7](../../../book/4-machine/07-hazards-caches-guard-traps.md), "The page guard". Lab: [Lab 12](../labs/12-the-page-guard.md).

## Try it first

```text
tern run --bare os/bare/PAGES.ASM
```

The program writes 72 numbers into eight pages. There are only three frames of memory. What do you see on the screen part of the output?

> **Notes.** The screen is three rows of letters, the pages in the order they came in (the example is on slide 6). Output: 55,461 instructions and 125,447 cycles.

## Three modes, one guard

| Mode M | Name | May use | Loads and stores |
|---|---|---|---|
| − | kernel | everything | not checked |
| 0 | trusted | everything, including `IN` and `OUT` | checked |
| + | ordinary | no `MTS`, `IN`, `OUT`, `HLT`, `EI`, `DI`, `RETI` (trap −3) | checked |

The guard checks only when the GUARD switch (CFG trit 5, value 243) is on. A reset turns it off, so the kernel runs unchecked until it sets up the guard.

Every trap sets M to −: that is how an ordinary program reaches the kernel, and the only way. An ordinary program cannot change M, CFG or the guard: all those instructions trap.

> **Notes.** Source: the table "Modes" in [instruction-set](../../../hardware/instruction-set.md). The same mechanism is the subject of the security lesson (14).

## The guard

| Item | Value |
|---|---|
| Page | 729 trytes; the page number is the upper twelve trits of the address |
| Entries | 27: nine sets of three |
| Entry | a right (+ read and write, 0 read only, − empty) and a 10-trit tag |
| Set | chosen by the lowest two trits of the page number |
| Who writes it | the kernel: `MTS CAUSE, r` with r = 729 × page + right |
| Refusal | trap −4 (no entry) or −5 (store to a read-only page); the refused instruction changes **nothing** |

It is a small **TLB** (translation cache) whose entries the **software** fills, like on some real processors. When the guard has no entry, the kernel is asked, looks the page up in its own table, writes an entry with `MTS CAUSE`, and `RETI` repeats the instruction.

> **Notes.** The "refused changes nothing" matters: the retry must find the same state. A `PUSH` that traps leaves SP unchanged (lesson 14, exercise 4 of the book chapter).

## Measured: a program that cycles through pages

`guard-pages.asm` runs in mode +, 10 rounds of loads from pages 41, 50, 59 and 68. The handler grants any page it is asked for. The four pages all fall in **one** set of three entries (their numbers differ by 9).

| Pages used | Traps | Instructions | Cycles |
|---|---|---|---|
| 4 pages (41, 50, 59, 68) | 40 | 342 | 717 |
| 3 pages (41, 50, 59) | 3 | 73 | 204 |
| guard off (CFG 121) | 0 | 62 | 191 |

- Three pages fit the set: **three traps** in all, then no more.
- The fourth page makes every load a trap: the new entry replaces the one the program needs next. 40 traps for 40 loads.
- The cost of a trap here: (717 − 204) / 37 more traps = about 14 cycles each. The handler is tiny, a real kernel's is not.

> **Careful.** This is the worst case for an 3-way set: the loop goes round all four in the order that the oldest entry is replaced first. Another order of access would do better. The book's chapter 9 (part 6) shows a program class for which the old layout was better.

> **Notes.** The program is in the code folder. The trap handler writes the entry that its own `MTS CAUSE` asks for; which of the three places it takes is the hardware's turn (one common turn trit for the whole guard).

## Demand paging: more virtual than real

`PAGES.ASM` gives a program eight pages although only three frames exist. Pages not in a frame sit in the upper RAM, which stands for a disk. The kernel, on each trap, brings the page in and, if needed, writes the old one back.

```text
A  D  G  B  E  H
 B  E  H  C  F
  C  F  A  D  G
```

*Figure 1: one row per frame, one letter for each page that comes in. D takes the place of A, and so on; in the second round all pages are needed again, because the next one is always the one that has just left.*

| Counted by the book | |
|---|---|
| pages brought in | 16 |
| pages written back | 8 (only the first round changed them) |
| traps | 41 |
| instructions of the program itself | 678 in 4,635 cycles |
| all instructions | 55,461 in 125,447 cycles |

The program's own work is 4 % of the time. The rest is the kernel moving pages. This is why a program that touches more pages than there are frames **thrashes**.

> **Careful.** Do not generalise: first-in-first-out with a loop that is a little too long is the textbook worst case. Change `.equ FRAMES` in `PAGES.ASM` and count the letters: with 1 to 7 frames the program always brings in 16 pages, and only with 8 frames 8. [virtual-memory.md](../../../hardware/virtual-memory.md) has the cycles.

> **Notes.** The numbers are from [virtual-memory](../../../hardware/virtual-memory.md), "The sample PAGES.ASM", and we reproduced the totals with the command on slide 1.

## What mapping costs

With the MAP switch on, a program uses **virtual addresses**: the guard translates every address and the processor can run only one instruction at a time. The documentation measures CPI 6.83 with MAP against 1.82 without: **a mapped program is nearly four times as slow here**.

Real processors keep the pipeline and ask a translation cache (TLB) in parallel with the data cache, so translation costs no extra cycle on a hit.

The caches here hold **physical** addresses. Two virtual pages may show the same frame (shared memory), and both see every store, with no cache flush when the guard changes.

> **Notes.** The measured CPI comes from the documentation; we did not repeat it. Ask students: what must the kernel do when it switches from one program to another? (Answer: empty the guard; the entries do not carry the program's name.)

## Compared with binary machines

| | T18 | x86-64 | RISC-V (Sv39) |
|---|---|---|---|
| Page | 729 trytes | 4,096 bytes | 4,096 bytes |
| Who fills the translation cache | the kernel, after a trap | the hardware, from tables in memory | mostly the hardware |
| Rights | one trit: none, read, read and write | several bits, including "do not run this" | R, W, X, U |
| Notes a page was used or changed | no | yes | yes, or by a trap |
| Remembers whose page | no: empty the guard at a switch | yes (PCID) | yes (ASID) |

What ternary gives: one trit holds the three rights; the page number falls out by rounding. What it does not: all questions of a kernel are the same as in binary.

> **Notes.** Table from [virtual-memory](../../../hardware/virtual-memory.md); read the full page for the reasoning. The x86-64 and RISC-V columns are the page's statements; we did not check them against the manuals.

## Summary

- Three modes; a guard of 27 entries that the kernel fills; refusals are traps that change nothing.
- Four pages in one set thrash: 40 traps against 3.
- Demand paging: 3 frames for 8 pages cost about 30 times the program's own work.
- MAP slows the processor to one instruction at a time on this board.
- A switch of program means emptying the guard.

> **Notes.** Hand out Lab 12. Next week: floating point and counters.

## Exercises

1. Which page contains the address 100,000, and what is the entry value to grant it with read and write?
2. Pages 40, 49, 58, 67: why can a program not use all four at once?
3. A program stores to a page that has right 0 (read only). Which vector?
4. Why is the refused instruction required to change no register?
5. (Harder) A kernel keeps a table of which program owns which page. When the guard has no entry, what must the handler check before it grants?
6. (Harder) With 3 frames and 8 pages in a loop, name a replacement rule that needs fewer than 16 page-ins (hint: the page that came last).

## Answers

1. Page = round(100,000 / 729) = round(137.17) = 137 (it covers 99,509 to 100,237: 729 × 137 = 99,873, and 364 to each side). Entry value: 729 × 137 + 1 = 99,874.
2. Their numbers differ by 9, so they use the same set of three entries (lesson, slide 5): the fourth page replaces one the program still needs.
3. −5.
4. The kernel repeats the instruction after granting the page; the repeat must find the same state, otherwise `PUSH` would push twice or a pointer would have moved.
5. That the page belongs to the program (and the access is allowed). Only then write the entry; otherwise end the program.
6. "Throw out the page that came last" (the most recent): in a loop that is a little too long, it keeps the early pages and loses only the last ones. This is the hint of the book's exercise; try it as the project.
