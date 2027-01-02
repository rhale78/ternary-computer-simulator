# 9. The memory guard: a security argument

**Level:** Advanced.
**You need:** Part 4, chapter 7 (modes, page guard, traps); chapter 8 of this part (the address and its low trits).
**You will have:** a statement of what the guard promises, an argument for each part of the promise, a list of what it does not promise, and one hole that I found and measured.

## The simple idea

A lock is useful only if you can say what it keeps out and what it does not. The TERN-1 has three rings of trust (the mode trit M: − kernel, 0 trusted, + ordinary) and a guard that holds the list of pages an ordinary program may touch. The guard is small: 27 entries. The question of this chapter: **what exactly does an ordinary program not get to do, and why?**

## What the hardware says

From [docs/hardware/processor.md](../../hardware/processor.md), "Page guard and modes", and [docs/hardware/instruction-set.md](../../hardware/instruction-set.md), "Modes":

| Fact | Detail |
|---|---|
| Modes | M = − kernel (everything allowed, nothing checked), 0 trusted (everything allowed, loads and stores checked), + ordinary (privileged instructions trap, loads and stores checked) |
| Privileged instructions | HLT, RETI, EI, DI, MTS, IN, OUT. In mode + they trap to vector −3 |
| Mode changes | every trap sets M to −; RETI and `MTS FLAGS` set it; an ordinary program can do neither |
| Page | 729 trytes. The page number is the upper twelve trits (6 to 17) of the address; page p covers the addresses from 729 p − 364 to 729 p + 364 |
| Guard | 27 entries, nine sets of three (and, if CFG trit 6, MAP, is on, a frame beside each, see Part 5, chapter 4): a right (+ read and write, 0 read only, − empty) and a 10-trit tag |
| Set chosen by | the lowest two trits of the page number; the other ten trits are compared with the tags of its three entries |
| Place of a new entry | the group whose turn it is. One trit, NEXT, is the turn for the whole guard; each entry written moves it on |
| Allowed if | at least one of the three is in use, has the same tag, and its right suffices (store needs +, load needs 0 or +) |
| Checked | loads and stores, when GUARD (CFG trit 5) is + and M is not −. **Not** checked: instruction fetches, port instructions. A word that lies in two pages needs both |
| Filled by | `MTS CAUSE, r` with r = 729 × page + right, a privileged instruction |
| A refusal | trap −4 (no entry), −5 (store to a read-only page); the refused instruction changes no register, not even a pointer; it costs one cycle in the Memory stage and never reaches a cache or the bus |
| After a reset | GUARD is 0: nothing is checked until the kernel's `_start` turns it on (`kernel.md`) |

## The promise, stated as a theorem

Call a program **ordinary** when it runs with M = + and GUARD on. Call a page **granted** when the kernel has put an entry for it in the guard (and no later entry has taken its place).

> **Claim.** An ordinary program cannot (1) change the mode, the CFG switches, the interrupt vector or the guard; (2) use a port; (3) read a tryte through a load, or write a tryte through a store, except in a granted page (with the right needed).

### Argument for (1) and (2)

The only instructions that write the M and I trits of FLAGS, or CFG, IVEC, CAUSE (the guard) or any other special register are `MTS`, `RETI`, `EI` and `DI`; ports are reached only by `IN` and `OUT`. All of them are in the privileged set. In mode + each of them is replaced by a trap to vector −3 and has no other effect (the test `OnlyAnOrdinaryProgramIsKeptFromTheHardware` in `tests/TernarySim.Machine.Tests/GuardTests.cs` runs each of the six in the three modes and checks that mode + gives cause −3 and 0 and − give none). The mode is changed on a trap, but to −, and the program counter then comes from the vector table, whose address is in IVEC, which only `MTS` can change. So **an ordinary program has no instruction that raises its mode.** The step that the argument leans on, "this list is the complete list of instructions with these effects", is checked by reading the instruction table, not by a proof from the circuit. (The S and C trits of FLAGS are ordinary results of arithmetic and harmless here.)

### Argument for (3)

Every load and store has its address computed in Execute and its access in Memory. The guard checks in Memory, while the data cache looks the data up, so the check costs no cycle when it passes. By the table, the access happens only if one of the three entries matches. Three things could still let a wrong access through, and each is covered:

| Possible leak | Why it does not happen |
|---|---|
| A younger instruction in Execute runs on while an older load is refused | The refusal empties Execute, so the younger instruction never reaches Memory (`PageFaultTests` in `TernarySim.Hardware.Tests` check "a refusal wins over whatever is in Execute" in every setting of CFG and wait states) |
| Wrong-path loads after a mispredicted jump | A jump is settled in Execute. A load acts in Memory, two stages later. The instructions behind a jump are in Fetch and Decode, so none of them can reach Memory before the jump is settled. **This pipeline has no speculative loads**; this is an argument from the stage structure, not a test |
| A word reaches from a granted page into the next one | The guard is asked for both pages before the word goes out. This was a real hole until 2026-12-31, see [below](#the-hole-that-was-measured-and-closed) |
| A refused access fills a cache | The documentation says a refused access never reaches a cache or the bus |

### Why a collision of entries is not a security problem

Pages whose numbers have the same low two trits (page numbers differing by a multiple of 9, which is 6,561 trytes of address) share a set of three entries. At most three of them can be granted at a time; an access to a fourth traps into the kernel's `page_missing`, which writes an entry over one of the others. This costs time but never allows an access: each comparator compares the whole tag, and set and tag together are the whole page number, so an entry for page 40 does not open page 49.

Three ways bring one new question: what if a page stands in two of them with different rights? Then the wider right counts. So software that wants to take a right away must not write a second, narrower entry; it has to empty the guard. TernDOS does: `guard_clear` runs when a block is freed and at every context switch, and `page_missing` runs only for a page that is in none of the three places.

### How many ways: a small study

Until 2026-12-26 the lowest **three** trits chose the entry, and each page had one place. That is safe, but two busy pages with the same low trits push each other out at every turn. To see how much it matters, the loads and stores of three programs were recorded, and the recording was played through models of three guards. The table shows how many of 1,000 accesses were refused because the page was missing:

| Layout | WEB scrolls a page | `cc` compiles `life.c` | `tct` compiles `jar.tct` |
|---|---|---|---|
| 27 sets of 1 (before) | 112 | 56 | 86 |
| 81 sets of 1 | 16 | 9 | 21 |
| 9 sets of 3, one common turn (now) | 7 | 7 | 12 |

Three times as many entries help less here than three places for the same 27. The tidy way to replace would be a turn for each set, nine trits; for these three programs one trit for all of them does well enough.

On the machine itself, WEB scrolled by a screen in 360 ms before and in 260 ms now (`WebTests`; the test fails above 340). The circuit grew by 2,574 transistors and became 2.3 ns faster ([timing.md](../../hardware/timing.md)).

What this does **not** show: these are three programs and one recording of each, not a proof. For some patterns the old layout is better. It had room for any 27 neighbouring pages. With the common turn, which has a period of three, page p and page p + 9 can fall into the same group. In a small model of the guard (not on the machine), a loop that touches 18, 24 or 27 neighbouring pages in order, and nothing else, is refused at **every** page, and with 12 pages at every second one; 14, 16, 20 or 26 pages all find room. A turn for each set does not have this fault in the model. On the machine a loop in C over 9 to 28 pages, one tryte from each, did not run into it: the best of eight passes took 9 to 15 cycles for each access, where a refusal alone costs some 35. The program uses its stack as well, and one more new page is enough to break the rhythm. Whether real programs meet the pattern often is open.

## What the guard does not promise

1. **Instruction fetches are not checked.** An ordinary program can jump to any address. It cannot read what is there (a fetch does not give the program the bytes; it executes them, and every load or store the fetched code makes is checked), but there is no "no execute" right. A program may run its own data as code, and may run another process's code or data in its own mode. Its loads and stores stay checked, its privileged instructions still trap.
2. **Caches and timing.** The caches are shared state (chapter 8). Whether the kernel empties them at a context switch is not something the pages I read say; if it does not, the cache fill pattern is a timing channel between programs. I did not test this.
3. **Mode 0 is trusted**: it may use every instruction, including `IN` and `OUT`, and a port can start a block transfer (DMA, Part 4, chapter 11) that writes any memory and bypasses the guard, which sits inside the processor. A trusted program owns the machine. So do two other chips that were taught to take the bus after this chapter was first written: the disk controller U12 and the network controller U16 write memory by themselves, too, and the guard does not look at them. A program cannot start them without `OUT`, and an ordinary program has none, so the rule is the same.
4. **The guard is off after a reset.** Until `_start` sets the GUARD trit, nothing is checked; only the kernel runs then.
5. **The kernel is the policy.** The hardware only enforces the entries; whether an entry is right depends on the kernel's page table. The kernel also checks buffers that programs pass in system calls (`has_pages` in `syscall.c`) because the guard does not look at what the kernel itself does.

> **And in binary?** All of this exists in every processor, and it is much richer. Modern page tables have a bit **NX** (no execute) for each page, which closes the first point above: a program cannot run what it can write. They have separate tables for each program, so there is no "granted pages" list of 27 entries for the whole machine. Operating systems add address randomisation and canaries on the stack against the mistakes that the guard cannot see (the sample `OVERRUN` in Part 3 shows one). Where the T18 is simpler, it is also easier to prove something about, and that is what this chapter did. With MAP on, the T18 does check fetches (trap −6), as a page table would.

## The hole that was measured and closed

The first version of this chapter had one more entry in the list above. The guard took a word for part of the page of its **first** tryte. A word at the last tryte of a granted page therefore reached one tryte into the next page, and nobody asked whether that page was granted.

The program `examples/guard-overhang.asm` was written to show it. It puts the marker 777 into the first tryte of page 41, grants only page 40 (28,796 to 29,524) and switches to mode +. Then it loads and stores a word at 29,524, the last tryte of page 40. This is what it printed until 2026-12-31:

```
C        15,293,691  00+ 0+- -+0 000 000 000  12U000
D            29,885  000 000 0+- --- 000 0--  002M0W
E                 1  000 000 000 000 000 00+  000001
```

C is 777 × 3⁹. The ordinary program had read the marker of a page it did not own. E is what the kernel found in that place afterwards: 1, the high tryte of 20,000, so it had written there as well.

And this is what it prints now (`tern run --bare docs/book/6-deep/examples/guard-overhang.asm`):

```
C                 0  000 000 000 000 000 000  000000
D            29,885  000 000 0+- --- 000 0--  002M0W
E               777  000 000 000 00+ 0+- -+0  00012U
```

The load never happened. D is 729 × 41 − 4: vector −4, and the page that is missing is 41, not 40. The marker is untouched. The gate-level engine (`--engine gates`) gives the same three numbers.

**How it was repaired.** Checking both pages at once would need a second set of selectors and comparators. But the processor could already ask for two pages one after the other, because programs with virtual addresses need that. So a word on the border now waits: in the first cycle the guard is asked for the first page and nothing goes out, in the second cycle it is asked for the next page, and if the answer is yes the word goes to memory in that same cycle. It is a small part, `both_pages`, in the unit for address translation.

**What it costs.** Only words on the border pay. A loop that loads a word 1,000 times from address 29,522 takes 3,084 cycles in all, and from 29,524, with both pages granted, 5,084. That is two cycles for each load: one because the word goes past the data cache, one for the second question. A program that walks through a long table of words meets such a place at most once in 729 trytes.

**How we know that it is right.** The rule was first written into the two reference processors of the tests. Random programs that crowd around the ends of pages then ran on the circuit and on the fast engine, with every setting of the switches, and both had to agree in every register, every trap and every cycle. To see that these tests would notice a mistake, the extra cycle was left out on purpose; they failed at once.

**Other ways** would have been to leave something worthless at the beginning of every block, which TernDOS does (its *label*, see [kernel.md](../../os/kernel.md), was the reason why the hole did no harm there), or to leave a page without an entry above every granted block. Both leave the rule to the kernel, and every other kernel would have to know it.

## Exercises

1. (Advanced) Find the page of address 1,000, and the set of the guard (balanced residue of the page number mod 9) and the tag it would use.
2. (Advanced) A program is granted pages 40, 49, 58 and 67. Why can it not use all four at once? What happens when it goes round them in a loop?
3. (Advanced) List every address in page 40 at which a word load needs a second page. What does CAUSE hold when that page is missing?
4. (Advanced) Why does `PUSH` with a refused address leave SP unchanged, and why does the hardware design insist on that?
5. (Research-flavoured) Fetches are not checked. Describe an attack that this would allow if loads and stores were unchecked, and why the checking of loads and stores covers it.
6. (Research-flavoured) No word would need a second question if pages were cut so that no word crosses them. Suggest a way, and say what it would break.

## Answers

1. Page p = nearest integer to 1,000 / 729 = 1.37, so p = 1 (it covers 365 to 1,093). The low two trits of p give the set: 1 mod 9 = 1; the remaining trits are 0, so the tag is 0. (Page 40 gives set 4 and tag 4; page 41 gives set −4 and tag 5.)
2. The differences are multiples of 9, so the low two trits are the same (set 4 for all of them), and a set has three entries. When the program goes round and uses no other new page, every new entry takes the place of the one that was written three refusals ago, and that is the page needed next. So every step traps into the kernel: correct but slow. With three of the four pages there are three refusals at the start and then none.
3. Only the last address of the page, 29,524 = 729 × 40 + 364. A word at 29,524 uses trytes 29,524 and 29,525. When page 41 is missing, CAUSE is 729 × 41 − 4 = 29,885.
4. A trap must leave a state from which the instruction can be run again: the kernel writes the entry and `RETI` retries the instruction. If SP had changed, the retry would push to the wrong place. That is why EPC points to the instruction itself and the refused instruction has no effect.
5. If fetches were the only unchecked access, a program may execute from memory it does not own, but whatever that code does with data goes through checked loads and stores, so it cannot read or write another program's pages. Without the checks on loads and stores, executing someone else's code would let it run (`LD`) on their data in your mode.
6. For example: make a page 728 trytes and let words use only the first 727 starting addresses. That would make the page size not 729 = 3⁶, and the low-six-trit decoding of the addresses (and of the cache) would no longer give the page by dropping trits. The simple wiring of the guard would be lost.
