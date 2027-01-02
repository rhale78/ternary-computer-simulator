# Virtual memory

A program writes to address 510,000. On this machine there may be nothing at that address, or something that belongs to somebody else. With **virtual memory** that does not matter: the processor replaces the address by another one on the way to memory, and the program never learns which.

The contract is in [01-isa.md](../spec/01-isa.md), section "Virtual memory", and the exact cycles are in [05-circuits.md](../spec/05-circuits.md). The sources are `Translation.cs` and `PageGuard.cs` in `src/TernarySim.Hardware/Cpu` (the circuit) and `src/TernarySim.Machine/Engine/Map.cs` (the fast engine). TernDOS does not use virtual memory. The sample `PAGES.ASM` does.

## The story: a desk and a shelf

You work with a thick folder of eight numbered sheets, but your desk has room for three. The rest is on a shelf. You ask for sheet 5. An assistant looks at the desk; if sheet 5 is not there, the assistant carries one of the three back to the shelf and puts sheet 5 in its place. You notice nothing except that it takes a moment.

| In the story | In the machine |
|---|---|
| the folder | the addresses of the program, the **virtual** ones |
| a sheet | a **page**: 729 trytes |
| a place on the desk | a **frame**: 729 trytes of real memory |
| the shelf | a disk. In the sample the upper RAM plays its part |
| the note "sheet 5 lies on the left" | an entry in the page guard |
| the assistant | the kernel, called by a trap |

Getting a page only when it is asked for is called **demand paging**. It gives three things:

- **More room than there is.** The pages that are not needed now can wait elsewhere.
- **Every program can have the same addresses.** Two programs may both use page 500; the kernel gives them different frames.
- **Protection.** A program can only reach frames that the kernel has written into the guard. There is no address for the others.

## One address, step by step

An address has 18 trits. The upper twelve are the number of the page, the lower six say where in the page: the offset, -364 to 364.

```mermaid
flowchart LR
    V["virtual address<br/>page 700, offset 12"] --> P["page 700"]
    V --> O["offset 12"]
    P --> G["page guard<br/>27 entries"]
    G -->|"frame 31"| A["physical address<br/>729 * 31 + 12"]
    O --> A
    G -->|"no entry"| T["trap: the kernel<br/>brings the page"]
```

Nothing is added in this picture. The frame takes the place of the page, twelve wires for twelve wires, and the offset passes unchanged.

A program is **mapped** when CFG trit 6 (MAP, value 729) is + and the mode is not -. The kernel always uses physical addresses, and so do the block mover and all other chips. With MAP off everything is as it was before, cycle for cycle.

## What the kernel does

The hardware knows 27 pages and no more. Which page belongs where is written in a table of the kernel, in whatever form it likes. Four instructions are all it needs:

```
        MTS   CYC, B            ; FRAME: the frame for the next entry
        SHL   A, 6              ; 729 * page
        ADD   A, C              ; + 1: read and write, + 0: only read
        MTS   CAUSE, A          ; writes page, right and FRAME into the guard
```

(CYC is the cycle counter when it is read. Writing it had no meaning until now, so it became the way to FRAME.)

| Trap | The program | The kernel |
|---|---|---|
| -4 | loads or stores in a page that the guard does not know | finds or fetches the page, enters it |
| -5 | stores to a page that may only be read | notes that the page has changed, enters it with + |
| -6 | runs into a page that the guard does not know | as for -4 |

In all three cases nothing has happened yet: no register and no memory has changed. EPC is the instruction, CAUSE names the page. RETI runs the instruction once more, and now it works. The program cannot tell the difference.

`MTS CAUSE` with a - in the lowest trit empties the guard. A kernel does that when it gives a frame to another page or changes to another program.

## The sample PAGES.ASM

Load it on the page **Bare machine**, or run `tern run --bare os/bare/PAGES.ASM`. A program writes 72 numbers into eight pages and adds them up. There are three frames. The kernel gives them away in turn. The screen gets one row for each frame and one letter for each page that comes in:

```
A  D  G  B  E  H
 B  E  H  C  F
  C  F  A  D  G
```

Read it column by column: A, B and C find empty frames, D takes the place of A, and so on. The second round needs all eight pages again, because the next one is always the one that has just left. That is a known weakness of "first in, first out" with a loop that is a little too long.

| Counted | |
|---|---|
| pages brought in | 16 |
| pages written back | 8: only the first round changed them |
| traps | 41: 16 for data, 17 for code, 8 for the first store to a page |
| instructions of the program itself | 678, in 4,635 cycles |
| all instructions | 55,461, in 125,447 cycles |

Change `.equ FRAMES, 3` and run it again. One would expect that every new frame helps:

| Frames | Pages brought in | All cycles |
|---|---|---|
| 1 | 16 | 123,465 |
| 3 | 16 | 125,447 |
| 5 | 16 | 126,189 |
| 7 | 16 | 126,501 |
| 8 | 8 | 47,175 |

Up to seven frames nothing is won, and searching the longer table even costs a little. With eight every page stays where it is, and the program needs less than half the time.

17 traps for one page of code: whenever the kernel empties the guard, it throws out the page of the code as well, and has to enter it again. Two cheaper ways are left to you as exercises.

1. **Do not empty the guard.** Each set has three places, and they are taken in turn. Which three entries drive out one old page for certain, and what must their frame be so that they do no harm?
2. **Take another page.** Which rule would need fewer than 16 pages for this program? (Hint: throw out the page that came last.)

Trap -5 does a second job in this sample. A page comes in with the right "read only", even if the program may write to it. The first store is refused, the kernel notes "changed", and only such pages are written back later. Real kernels use this trick on processors that do not note changes themselves.

## Two pages at once

A word has two trytes, and an instruction up to three. They can lie across the end of a page, and the next page may be in quite another frame.

- **Data.** The unit first asks for both pages. Only when both are there and allow the access, it reads or writes the first tryte and then the second. So a store is never refused half done.
- **Instructions.** The length is in the first tryte. The unit reads up to the end of the page, and asks for the next page only when the instruction goes on there.

One instruction can therefore need four pages: two for itself and two for its data. Two neighbours never share a set in the guard, so there is always room for them.

## The circuit

| Part | What it does |
|---|---|
| `guard/frames_minus`, `_zero`, `_plus` | 27 frame numbers of 12 trits, beside the 27 entries that were there already |
| `guard/frame` | FRAME, which the next entry takes |
| `translation/steps` | two flip-flops: ask or access, first or second page |
| `translation/other` | the second page, and then its frame. Between two instructions it holds the page of the PC |
| `translation/join` | puts an instruction together that came in two pieces |

There is one table for instructions and data, and it is asked **one cycle before** the access:

| Cycle | Load |
|---|---|
| 1 | the guard compares the page; the frame goes into the address register between Execute and Memory |
| 2 | the data cache or the bus gets the physical address, as always |

Both users of the table cannot come at the same time, because **a mapped program runs one instruction at a time**, as with PIPE off. The kernel keeps its pipeline.

**Why so simple?** Looking up a frame and using it in the same cycle would put the table in front of the cache, on the longest path of the processor. There is no room for that: the crystal gives 200 ns, and the processor needs 183.8 of them. Even with a cycle of its own the first version needed 224 ns, because the choice "page of the data or page of the PC?" stood in front of the guard and waited for the whole of Execute. Now only flip-flops decide it. The price is time in every mapped instruction. A loop over a table, nearly everything in the caches:

| | Cycles per instruction |
|---|---|
| without MAP | 1.82 |
| without MAP, PIPE off | 5.42 |
| with MAP | 6.83 |

So a mapped program is nearly four times as slow here. **This is the place where the machine is simplest and real ones are not:** they keep the pipeline and have one table for instructions and one for data, each asked in parallel with its cache.

**The caches hold physical addresses.** Two pages may show the same frame, for two programs that share memory. Both see every store at once, and the caches need not be emptied when the guard changes. A cache that keeps virtual addresses would be asked earlier, but it could hold one tryte twice under two names, and one of them would become wrong.

## Compared with a binary machine

| | T18 | x86-64 | RISC-V (Sv39) |
|---|---|---|---|
| Page | 729 trytes | 4,096 bytes | 4,096 bytes |
| Page number | 12 trits: 531,441 pages | 36 bits | 27 bits |
| Table of the hardware (TLB) | 27 entries, 3 ways (81 with the [large page guard](processor.md#usual-and-large-page-guard)) | some 10 to 100 at the first level, thousands at the second | up to the maker |
| Who fills it | the kernel, after a trap | the hardware, from tables in memory with 4 (or 5) levels | mostly the hardware, from 3 levels |
| Form of the big table | whatever the kernel likes | given | given |
| Rights | one trit: no entry, read, read and write | several bits, among them "do not run this" | R, W, X and U |
| Notes that a page was used or changed | no, see trap -5 above | yes | yes, or by a trap |
| Remembers whose page it is | no: empty the guard when the program changes | yes (PCID) | yes (ASID) |

Filling by software is not a ternary idea either: MIPS processors do it like this. It keeps the hardware small and each miss slow, because a piece of the kernel has to run for it.

**What ternary gives here**

- *One trit for the right.* Empty, read, read and write are three states, and a trit has three. Two bits have a fourth that means nothing.
- *The page falls out by rounding.* The offset goes from -364 to 364, so `SHR A, 6` finds the page of every address, and CAUSE can carry page and trap number in one word: a small negative number added to 729 * page does not change the page.
- *Page 0 lies around address 0.* Without an entry for it, a null pointer is caught with a small offset in both directions.
- *A comparison of page numbers is short.* Ten trits do the work of sixteen bits.

**What it does not give**

- The idea, the traps, the table and all the questions of a kernel are the same as in binary. Nothing here gets simpler because of the third digit.
- A gate that compares two trits costs more transistors than one that compares two bits, so the short comparison is not a cheap one.
- Pages of 3⁶ = 729 are no better than 4,096; they are only what the digits offer. Small pages waste less room and need more entries: 27 of them cover 19,683 trytes.

## What is simplified

- One instruction at a time while mapped, see above.
- No right for "run this": any page that may be read may be run.
- No mark of the owner, and no way to remove one single entry.
- The debugger shows memory by physical addresses, also while a mapped program is stopped.
- The "disk" of the sample is other RAM. With the real disk the kernel would start another program while it waits.

## How it is tested

| Tests | What they compare |
|---|---|
| `VirtualMemoryTests` (`TernarySim.Machine.Tests`) | the fast engine with the rules in words, one by one |
| `VirtualMemoryBoardTests` (`TernarySim.Hardware.Tests`) | the circuit with the fast engine: random programs with a small kernel, compared after every instruction and cycle for cycle; tables that make no sense; leaving the circuit in the middle of a word in two pages |
| `CpuChaosTests` | the processor alone with a third, separate description of the rules |
| `BareProgramTests` | `PAGES.ASM` on both engines |

With MAP on and no right entry there is a trap and never an access, whatever GUARD says; `MapAloneDoesNotFailOpen` checks this in both engines.
