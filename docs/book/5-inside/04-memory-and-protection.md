# 4. Memory and protection

**Level:** Advanced.
**You need:** [Chapter 3](03-traps-and-system-calls.md). The idea of an address from [Part 3, Tern C](../3-programming/c-2-ternary-c.md) (pointers are numbers).

In TernDOS **all programs live in one memory**. A pointer is only a number, so a program can name any address in the machine. There is no address translation: address 400,000 means the same cell to every program. Two questions follow. How is memory shared out? And what stops a program from reading or writing memory that is not its own? The first is the job of the kernel's allocator. The second is shared between the kernel and a small circuit in the processor, the **page guard**.

## 1. The simple story

A hotel has one big floor of rooms with no walls. The manager gives each guest a number of rooms in a row and writes the guest's name on a list. A guard stands at the door of every room. When a guest enters a room, the guard looks at his small card: "rooms I know are this guest's". If the room is on the card, the guest goes in. If not, the guard does not decide. He calls the manager, who looks at the big list. If the room is the guest's, the manager adds it to the card, and the guest tries again. If the room is not his, the guest is thrown out.

The page guard is the guard with the small card: it knows **27 pages** at a time. The manager is the kernel, `page_missing`, with the big list `page_owner`.

## 2. The map

| Area | Addresses | Note |
|---|---|---|
| ROM | -1,594,323 ± 9,841 | the BIOS ([chapter 1](01-power-on.md)); the reset address is its centre |
| kernel | from -729,360 (the load address) upwards | vector table first, then code and data; the kernel heap lies above its image, up to -2 |
| page 0 | -364 to 364 | belongs to nobody; a pointer to it is a null pointer |
| user arena | 365 to 797,161 | programs and `dos_alloc`, in whole pages of 729 trytes; pages 1 to 1,093 |
| video memory | 1,594,323 ± 88,573 | text pages, the picture, fine graphics; pages 2066 to 2308 |
| upper RAM | 2,391,485 to 7,174,453 | a second user arena for what does not fit into the first; pages 3281 to 9841 |

The same table, with the ports, is in [chapter 15](15-index.md#addresses).

A real run of the `MEM` command, after start:

```text
C:\>MEM
Memory for programs, in trytes
  all of it                5579766  ███████████████████████████
  in use                    192456  █░░░░░░░░░░░░░░░░░░░░░░░░░░
  free                     5387310  ███████████████████████████
  free in the RAM           604341  ███░░░░░░░░░░░░░░░░░░░░░░░░
  free in the upper RAM    4782969  ████████████████████████░░░
  largest free block       4782961  ████████████████████████░░░
  the kernel uses           274728

  Pid  Name              Address      Size
    2  COMMAND            741766     54756
    3  COMMAND            686362     54751
    4  COMMAND            630958     54751
    5  MEM                618565     11807

Map of the memory: digits are the last digit of the pid, dots are free or data
······························································55444443333322222
The upper RAM, where programs are slower
···············································································
```

All of it is 5,579,766 trytes: 796,797 in the RAM (1,093 pages of 729) and 4,782,969 in the upper RAM (6,561 pages). 192,456 are in use: three shells and the program that is running. The map has the **high end on the right**: shell 2 first, then 3, then 4, then `MEM` (pid 5), each below the last. The second map is empty: nothing has needed the upper RAM. "The kernel uses 274,728" is outside both, in the kernel heap.

## 3. The three arenas

`os/kernel/mem.c` manages three **arenas**, regions from which blocks are handed out:

| Arena | Range | Handed out as |
|---|---|---|
| `kernel_heap` | just above the kernel image to -2 | `kalloc`: blocks for kernel stacks, the disk cache, tables and pipe buffers. It panics if it cannot get memory |
| `user_heap` | 365 to 797,161 | programs and their data, in **whole pages of 729 trytes** |
| `upper_heap` | 2,391,485 to 7,174,453 | the same, when a block does not fit into `user_heap`. Empty on a computer without the upper RAM |

The order matters. The small caches of the processor do not keep the upper RAM, so with them a program is 1.5 to 3 times slower there (the compiler `CC` 1.5 times, loops that only compute 2.8 to 3 times; measured on 2026-12-26). With the large caches ([part 4, chapter 7](../4-machine/07-hazards-caches-guard-traps.md#small-and-large-caches)) it makes no difference, but the kernel cannot know which ones are built in. Whatever fits goes into the RAM. A block is never split between the two, because there are 1.6 million addresses without memory in between.

Why whole pages? Because 729 trytes is what the page guard can tell apart. If two programs shared a page, the guard could not keep them apart. The cost is waste: a program that asks for 100 trytes gets 729. In return the guard needs no knowledge of blocks at all.

The bookkeeping is the interesting part. A common allocator keeps a **header in front of every block**, with the size and a link. A program that writes a little past the end of its buffer then destroys the header of the next block, and the allocator crashes later, somewhere else. TernDOS keeps the blocks of all arenas in a **table of 2,916 entries inside the kernel**. The upper RAM has more pages than that, so a program that takes page after page would use up the table. Half of the entries are therefore kept for the kernel: for programs the memory is "full" when 1,458 are left. Each entry has address, size, owner pid, and links to its neighbours. Nothing the program does can reach it. A program can damage itself, but not the allocator.

There is also a four-word **label** in front of each block. It is used only by debuggers. When a process ends, `mem_repair` checks its labels, and if one was overwritten it prints `NAME wrote outside the memory it was given.` The reference page ([kernel.md](../../os/kernel.md#the-arenas)) shows a run in which a program writes 109 trytes into a 100-tryte block, and gets no complaint: the block fills a whole page, and the next 620 trytes are the program's own page anyway. The label catches only a write that goes through the page boundary into the label of the next block. This is a good example of a limit of the design, and it is stated plainly on the page.

Three more rules:

- **Programs are placed at the high end** of the user heap (`mem_alloc_high`): the first near 797,161, the next below it; in the upper RAM the first near 7,174,453. `dos_alloc` takes from the **low** end, first fit, and **does not clear** the memory it gives. So the two kinds of block grow toward each other.
- A block has an **owner**. When a process ends, everything it owns is freed (`mem_free_owner`), including memory it forgot to free.
- `dos_free` refuses (`E_DENIED`) while another thread of the program is in the middle of a system call that reads or writes any part of the block. A freed block may go to another program at once, and the other thread would write into someone else's memory. `bad_source` and `bad_buffer` note every address that a call was given, so that the refusal can be made.

## 4. The loader

A program on disk is an **`.EXE` file**. The command `tern dis` shows its header. This is a real run on `os/samples/HELLO.C` compiled by `tern cc`:

```text
$ tern cc os/samples/HELLO.C -o HELLO.EXE
HELLO.EXE: 3344 trytes, text 2901, data 252, bss 206
$ tern dis HELLO.EXE
; HELLO.EXE: entry 0, text 2901, data 252, bss 206, stack 6561, relocations 82
_start:
; lib/crt0.asm:8
      0  N35          PUSH B
; lib/crt0.asm:9
      1  N3W          PUSH A
; lib/crt0.asm:10
      2  Z90 3ZA      CALL __libc_start
```

The numbers in the second column are in base 27 (`N35` is a tryte shown as three base-27 digits). The file has a 27-tryte header, then the image (the code and the initialised data), then the relocation table. Total 3,344 = 27 + 2,901 + 252 + 2 × 82: each of the 82 relocations is a word of two trytes. The layout of the header, offset by offset, is in [chapter 10](10-assembler-and-formats.md#4-the-exe-file-byte-by-byte).

A program is linked as if it began at address 0. It will not be there. So the file records the places that **hold an address** (82 of them in HELLO), and the loader adds the real base to each. This is **relocation**. The six steps of `spawn_locked` in `os/kernel/exec.c`:

1. **Read and check the header.** Wrong magic (`TX`), wrong version, negative sizes, an entry outside the image, more relocations than image trytes: `E_FORMAT`.
2. **Compute the block size**: image + bss + stack + the space for the arguments (at most 19,683 trytes). The stack is 6,561 trytes unless the program says otherwise.
3. **Allocate the block at the high end, read the image into it, and apply the relocations** in chunks of 351 words. A relocation that points outside the image is `E_FORMAT`.
4. **Flush the caches** (`flush_caches`): the instruction cache may hold old contents of this memory from a program that ran before.
5. **Copy the arguments to the top of the block**: the pointer array, then the strings. `SP` starts just below them. The stack grows down toward `stackfloor`, the end of the image and bss.
6. **Take a process slot**, set up the three standard handles, and start the process.

```text
 base                                                           base + size
  |  image (code+data)  |  bss  |  stack (grows down  <---------)  | args |
  |                     |       ^ stackfloor                  ^ SP at start  |
```

The first instructions of `HELLO.EXE` in the listing above are the answer to "who calls `main`": `_start` in `os/lib/crt0.asm` pushes `B` (the `argv` that step 5 set up) and `A` (`argc`), and calls `__libc_start`, which splits the arguments and calls `main`. `A` and `B` hold `argc` and `argv` because the first stack of a new process is written with exactly those values ([chapter 2](02-processes-and-scheduling.md#3-starting-a-process)).

## 5. The page guard

The guard is a circuit inside the processor, `u1/core/guard` (570 gates and 634 flip-flops, 47,034 transistors, says `docs/hardware/processor.md`). It checks **loads and stores**, nothing else. These are its rules, from the same page:

| Rule | Value |
|---|---|
| page | 729 trytes. The page number is trits 6 to 17 of an address |
| entries | 27, as nine sets of three. An entry is a right (trit 0) and a 10-trit tag |
| right | `+` read and write, `0` read only, `-` empty |
| which entry | the low two trits of the page number pick a set; the upper ten are compared with the tags of its three entries |
| a new entry | goes into the group whose turn it is; the turn is one trit for the whole guard, and every new entry moves it on |
| on | only when `GUARD` (trit 5 of `CFG`, value 243) is `+` **and** the mode is not -1 (kernel) |
| checked | loads and stores. **Instruction fetches are not checked**, and neither are port instructions |
| refusal | trap to vector -4 (no entry), or -5 (store to a read-only page) |

Three things in this table deserve a longer look.

**The set is chosen by the page number modulo 9**, like in a cache with three ways. Pages with the same low two trits (6,561 trytes apart, or a multiple of that) compete for the same three entries. A program that goes round four such pages in a loop, or round more than 27 pages of any kind, can make the guard refuse again and again, because each new entry replaces one that is needed soon. Each refusal costs a trap, and that is why a program may see its speed change when its memory use changes, and not at all because of a bug. Until 2026-12-26 each page had one place only, and two pages were enough for this: the browser WEB needed 360 ms to scroll by a screen. Now it needs 260.

**Fetches are not checked.** A program may jump to any address, and the guard does not complain. What stops it is `trap()`: it checks that `epc` is not negative at every trap ("jump out of its memory"), and a jump to data that is not code ends in an illegal instruction, if the bits happen to mean nothing. A program that jumps into the data of another program will run it (and be charged for it). The protection is for **data**, and it stops mistakes, not attacks.

**It is off in kernel mode.** The kernel can touch any address. This is why every system call has to check the buffers it is given: the guard does not look at what the kernel does for a program. `has_pages` in `syscall.c` refuses (`E_INVALID`) a buffer the program may not use itself, and `bad_name` the same for a file name.

### How the kernel fills it: `page_missing`

The guard knows 27 pages and nothing about who owns them. The kernel knows the owners, in the table `page_owner`: one tryte for each page of the RAM, pages 0 to 1,093, and behind them one for each page of the upper RAM, pages 3,281 to 9,841. The value is the pid of the owner, 0 for a free page, 1 for a page everybody may use. When the guard has no entry, it traps to vector -4 and leaves the page number in `CAUSE`. Slot -4 of the table does not go through `trap_entry`: it goes directly to `page_missing` in `trap.asm`, in a few instructions, using only `A` and `B`:

```asm
page_missing:
        MTS   SCR0, A
        MTS   SCR1, B
        MFS   A, CAUSE
        SHR   A, 6                  ; the number of the page
        TST   A
        JLE   .system
        CMP   A, 1093
        JGT   .high
        LDT   A, [A+page_owner]
.owner: CMP   A, 1
        JEQ   .write
        LD    B, [running_pid]
        CMP   A, B
        JNE   .trusted
.write: MFS   A, CAUSE
        ADD   A, 5
.enter: MTS   CAUSE, A
        MFS   A, SCR0
        MFS   B, SCR1
        RETI
.high:  SUB   A, VIDEO_LOW
        JLT   .trusted
        CMP   A, VIDEO_COUNT
        JLT   .write
        SUB   A, UPPER_PAGE - VIDEO_LOW
        JLT   .trusted
        CMP   A, UPPER_COUNT
        JGE   .trusted
        LDT   A, [A+page_owner+1094]
        JMP   .owner
```

The pages of the RAM take the short way. A page of the upper RAM costs nine instructions more.

Read it as a flowchart:

```mermaid
flowchart TD
    A[page from CAUSE] --> B{page <= 0?}
    B -- yes --> S[system memory]
    B -- no --> C{page > 1093?}
    C -- yes --> H{video page?}
    H -- yes --> W
    H -- no --> U{page 3281 to 9841, upper RAM?}
    U -- yes --> D
    U -- no --> T
    C -- no --> D{page_owner = 1 or = my pid?}
    D -- yes --> W[MTS CAUSE: enter the page, read and write; RETI, try again]
    D -- no --> T{trusted? mode 0}
    T -- yes --> W
    T -- no --> R[refuse: jump to trap_entry, the program ends]
    S --> S2{trusted?}
    S2 -- yes --> W
    S2 -- no --> Z{page 0?}
    Z -- yes --> R
    Z -- no --> RO[enter the page read-only]
    RO --> W2[RETI]
```

The trick is in `MTS CAUSE, A`. The guard has no instruction of its own for loading an entry: the kernel **writes the entry through the register `CAUSE`**. The value is `729 × page + right`, which is why the code adds 5 or 4 to `CAUSE` (that has the page in it already, and -4 below, the vector): adding 5 turns the -4 into a `+` right (read and write), adding 4 into a `0` right (read only). One instruction, and the guard has the entry. `RETI` returns to the instruction that was refused, and it runs again. **The program notices nothing but the time.** (A write to `CAUSE` with a right of `-` empties all 27 entries: `guard_clear`, used at every context switch and every time a block of the user arena is freed.)

What `page_missing` allows:

| Page | Ordinary program (mode +) | Trusted program (mode 0) |
|---|---|---|
| its own (`page_owner` is its pid), shared (owner 1), video memory | read and write | read and write |
| system (negative addresses) | read only | read and write |
| page 0 (up to address 364) | trap: `null pointer` | read and write |
| any other page | trap: `memory that is not its own` | read and write |

**A trusted program** is one whose `.EXE` header says so (`.equ __trusted, 1`, see [Part 3](../3-programming/c-4-hardware.md)). Nobody checks the claim. A program that wants to do damage writes the line and does it. The protection is against mistakes, not against attacks, and `docs/os/kernel.md` says so in these words. The mode of a trusted program is 0, and the guard is on for it, but `page_missing` gives it every page.

The real run once more, now that you can read it:

```text
C:\>OUTSIDE
My own variable, at 630408: 42
And now one at 400000 ...
OUTSIDE was stopped: memory that is not its own at offset 198
```

`mine` lies at 630,408, on the stack of the program: a page whose owner is the program, so the first access to it is refused by the guard, looked up, entered, and tried again, without anything showing. Address 400,000 lies on page 549, `(400000 + 364) div 729`. `page_owner[549]` is 0 or another pid, `running_pid` does not match, mode is +: `.refuse`, jump to `trap_entry`, `trap()` sees vector -4 and page 549, `fault()` says `memory that is not its own`, `end_program` prints the message and the **offset**, 198, of the instruction that did it inside `OUTSIDE.EXE`. `fflush(stdout)` was in the program, so the line before the crash is printed before the program is stopped. The comment at the top of the sample says: switch the guard off in the panel "Hardware" of the web page and run it again, and the write goes through. That was not run for this book.

### Virtual memory: the same guard, but it changes the address

TernDOS puts every program at the place where it is, and the guard only says yes or no. The hardware can do more. When CFG trit 6, **MAP** (value 729), is `+` and the mode is not −, the guard also holds a **frame** for each of its 27 entries, and the processor replaces the page number of an address by that frame on the way to memory. The program never learns which frame it got. The kernel, the block mover and every other chip use real addresses. With MAP off, everything is as it was, cycle for cycle.

What the kernel must do for this is small: four instructions enter a page (`MTS CYC, B` sets the frame, then `MTS CAUSE, A` writes page, right and frame into the guard). Three traps tell it what to do:

| Trap | The program | The kernel |
|---|---|---|
| −4 | loads or stores in a page the guard does not know | finds or fetches the page, enters it |
| −5 | stores to a page that may only be read | notes that the page has changed, enters it with `+` |
| −6 | runs into a page the guard does not know | as for −4 (a mapped program has its instruction fetches checked, too) |

Nothing has happened yet when a trap comes: no register and no memory has changed. `RETI` runs the instruction again, and now it works.

You can watch it. `os/bare/PAGES.ASM` is a tiny kernel without TernDOS that gives a program eight pages of virtual memory, but only three frames. The upper RAM plays the part of the disk. Run it with `tern run --bare os/bare/PAGES.ASM` (a real run):

```text
The program has ended after 55,461 instructions and 141,453 cycles.
...
Screen:
A  D  G  B  E  H
 B  E  H  C  F
  C  F  A  D  G
```

Read it column by column. A, B and C find empty frames, D takes the place of A, and so on. In the second round all eight pages are needed again, and the page that is needed next is always the one that has just left. That is the known weakness of "first in, first out" with a loop a little too long. The program itself needs 678 instructions; the other 54,783 are the kernel bringing pages: 16 pages in, 8 written back, 41 traps.

**Why TernDOS does not use it.** A mapped program runs one instruction at a time (the pipeline would have two users of the table at once), and a loop that needs 1.82 cycles per instruction without MAP needs 6.83 with it: nearly four times slower. The hardware page [virtual-memory.md](../../hardware/virtual-memory.md) gives the reasons and the circuit. TernDOS keeps the pipeline and uses the guard without frames. Programs can therefore not have the same addresses, and a program cannot be larger than the room around it.

> **And in binary?** All processors you can buy have this, and nobody can do without it. Page size 4 KiB is usual (here 729 trytes), and a page table of several levels lives in memory, so the processor needs a cache for it, the **TLB**, with some tens to some thousands of entries (here the guard has 27 and no table in memory: the kernel keeps its own table in any form it likes). The big difference is speed. A real processor looks up the frame in parallel with its cache and loses nothing, and it has no mode in which a mapped program runs one instruction at a time. This simple form is chosen because nothing else fits the crystal's 200 ns; it teaches the idea and is not how a fast machine does it. Nothing in the idea depends on base three, but one thing is neat: a balanced offset from −364 to +364 is symmetric around the middle of the page.

## 6. When a program crashes

`end_program()` in `irq.c` does four things, in this order:

1. `proc_ending`: the **other threads** of the program are told to stop first, so the message is not mixed with their output.
2. `win_manager_ends`: if the program was a window manager, the screen is restored first.
3. `con_rescue`: default colours, an interrupted escape sequence forgotten, the cursor visible again. A program stopped half way may have left white on white. (This is skipped for background programs.) Then a newline if the cursor is not in column 0.
4. The message `NAME was stopped: why at offset N`, and `proc_exit(E_FAILED)`: the exit code is -1. All the usual cleanup runs: handles closed, memory freed, labels checked.

The stack check deserves a note. `trap()` tests that `SP` lies inside the block at **every** trap from a program, and a trap occurs at least every 10 ms (the timer). So a runaway recursion is caught within one tick, not at the first byte over the limit. Between going below `stackfloor` and the next trap, the program may have written over its own variables: the message is reliable, the damage is possible. The offset in the message is `epc` at the moment the trap was found, not necessarily the call that went too deep. For threads, `mem_stack` leaves a page **below** each stack that belongs to nobody, and the compilers touch every page of a large frame on the way down, so a thread's overflow is caught by the guard itself at once. (Programs compiled before 2026-12-25 16:00, and assembly programs, can still jump over the page; the check at the next trap then finds it.)

## Exercises

1. A program needs 100 trytes with `dos_alloc`. How many does the kernel reserve, and why?
2. In the `MEM` listing above, which of the four programs was started last, and how can you tell without the pids?
3. A program goes round four pages with the page numbers 100, 109, 118 and 127. Why can these four be a problem together for the guard?
4. A program contains `asm("OUT 100, A")`. What happens, in which vector, and what does the kernel print?
5. Why is the allocator's table inside the kernel, and not in headers beside the blocks, as in most C libraries?

**Answers**

1. One whole page: 729 trytes (the size is rounded up so that the 100 and the label fit, and the unit is a page). The rest of the page cannot be given to another program, because the guard cannot tell the two apart.
2. `MEM` itself: it has the **lowest** address (618,565), and programs are placed from the high end downwards, each below the last. In the map it is the leftmost digit group of the four.
3. Each differs from the next by 9, so their two lowest trits are the same and all four belong to the **same set**, which has room for three. A loop that goes round all four can be refused again and again, each refusal a trap. Two or three such pages do no harm.
4. `OUT` is a forbidden instruction in mode +: vector -3. `use_port` decodes the instruction, finds that port 100 is not on the list of harmless writes (only the palette ports 43 and 44), and returns 0. `fault()` ends the program: `NAME was stopped: forbidden instruction at offset N`, and a second line that the source needs `asm(".equ __trusted, 1");`.
5. A header beside the block can be overwritten by a program that writes a little past the end of its buffer. The allocator then fails later, in another place, and the damage is hard to trace. A table inside the kernel, in memory a program cannot write, can only be changed by the kernel.

Next: [5. Threads and locks](05-threads-and-locks.md).
