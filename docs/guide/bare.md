# Running your own machine code, without TernDOS

On the bare machine one program has the whole computer to itself. There is no kernel that switches to something else while you step, and nothing in memory that you did not put there.

## In the page

Open it with the processor button beside Reset, with `Your own, without TernDOS` in the program list of the Code view, or from the help (F1). Then write a program, take one of the four examples, or choose a file from drive H, drive C or your computer, and press Load. The Code view opens with the marker on the first instruction, and nothing runs until you step or press Run.

| What you give | What it is |
|---|---|
| assembly (`.ASM`, `.TXT` or typed) | the language of [the assembler](../toolchain/README.md), in one file, without the C library. The Code view shows it the way you wrote it |
| numbers | the trytes themselves, separated by blanks or new lines: `42`, `0t1T0`, `0t+-0`, `0z01M`. `2000:` says where the next ones go, `;` starts a comment. The Code view shows the instructions that they are |
| `.EXE` | a translated program. With its `.SYM` beside it on the drive you also get names and source lines; a program that came with TernDOS has them without it. A program written for TernDOS stops at its first system call, because nobody answers it |

**Load address** is where the first tryte goes, 1000 if you leave it empty; a `.org` at the beginning of the source comes first. **Start** is a label or an address; without one it is `_start`, and without that label the first tryte.

**Starts from** says where your program is when the computer is switched on.

| Starts from | What happens |
|---|---|
| Memory | It is in RAM already, and the processor stands before its first instruction. No real computer can do that, but it is the quickest way to your own code |
| Disk | The way TernDOS starts. The processor stands before the first instruction of the BIOS; the BIOS tries the memory and loads the boot sector, and the boot sector loads your program (at most 243 sectors, about 177,000 trytes). To skip the way there, set a breakpoint in your program and press Run |
| ROM | Your program takes the place of the BIOS. A few instructions at the reset address copy it to RAM and start it (at most about 9,800 trytes) |

From a disk or a ROM the screen still shows what was there before, because nobody clears it for you. Your own disk is never written: the boot disk exists only while the bare machine is on. To keep one, use [`tern bootable`](../simulator/command-line.md#tern-bootable).

With Memory, at the start the machine is like this: RAM and video memory all 0, every register 0 except SP, which stands at the load address so that the stack grows down from there, mode - (everything is allowed), interrupts held off, page guard off, `IVEC` 0, caches empty, the drive taken out.

Stepping, stepping back, breakpoints, watches, the instruction card, the circuits and the Processor view work as with TernDOS. The bar above the panes shows that the bare machine is on:

- **Load again** (Reset does the same with the text you loaded) empties everything and stands before the first instruction once more. A file on a drive is read again.
- **Change program** opens the dialog with your text still in it.
- **Back to TernDOS** puts back the memory, the processor, the screen and the drive as they were, and TernDOS goes on if it was running. Breakpoints in its programs sleep meanwhile.

Saved moments are for TernDOS only and are refused while the bare machine is on. Your text is kept while the page is open; save longer programs on drive H.

## Things that are different without a system

- **The program ends with `HLT`.** With interrupts held off nothing can wake the processor, so the simulator stops and says so. A program that runs past its end finds 0, which is no instruction.
- **A mistake is not caught by a kernel.** A division by 0 or a tryte that is no instruction sends the processor to a vector near address 0, where nothing stands. The simulator stops there and names the instruction that caused it. With handlers of your own (`MTS IVEC`) it does not interfere.
- **Printing is writing into video memory.** The upper left place is address 1,594,323; each place is the character and then its colours. The screen is grey at first, because colour 0 is grey.
- **Pins** need their direction first: port 1 says which are outputs, port 0 sets them.

## The examples

| File | Shows |
|---|---|
| `ADD.ASM` | two numbers from memory, a sum back into memory |
| `SUM.ASM` | a table, a pointer that moves on by itself, a loop |
| `HELLO.ASM` | a greeting written into video memory |
| `DMA.ASM` | orders for the block mover U19: a window drawn as rectangles, a copy of it, and a search that finds it again |
| `BLINK.ASM` | a timer, a table of vectors, a handler, and pin 0 that changes with every tick |
| `PAGES.ASM` | a tiny kernel and a program with virtual addresses: eight pages in three frames, explained in [virtual-memory.md](../hardware/virtual-memory.md) |

The lesson **A program without a system** goes through the first three, and **Moving blocks without the processor** through `DMA.ASM`.

They are in `os/bare` of the repository. Without a browser, `tern run --bare` runs the same files and can print every instruction, see [command-line.md](../simulator/command-line.md#a-program-without-terndos).
