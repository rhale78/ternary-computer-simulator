# 14. Glossary

**Level:** all. Short definitions of the words of this part, in alphabetical order. A word in *italics* has its own entry. The chapter in brackets is where the word is used in earnest.

**address**: the number of a *tryte* of memory. 18 trits, so -193,710,244 to 193,710,244 are possible; the machine has RAM at -797,161 to 797,161 and *upper RAM* at 2,391,485 to 7,174,453. ([4](04-memory-and-protection.md))

**arena**: a region of memory from which the kernel hands out blocks. TernDOS has three: the kernel heap, the user heap and the upper heap. ([4](04-memory-and-protection.md))

**assembler**: the program that turns assembly text into *trytes* and an `.EXE` file. ([10](10-assembler-and-formats.md))

**balanced ternary**: a number system with the digits -1, 0, +1 (written `T`, `0`, `1`, or `-`, `0`, `+`). Negative numbers need no sign, and negating is inverting every trit.

**BIOS**: the program in ROM that tests the machine and loads the *boot sector*. ([1](01-power-on.md))

**block mover**: the chip U19 that copies, fills and searches memory without the processor. ([6](06-consoles-windows-pins-network.md), and chapter 2 of the kernel page)

**boot sector**: sector 0 of a disk. Its first tryte is code; at offset 9 is the *parameter block*. ([1](01-power-on.md), [7](07-file-system.md))

**bss**: the part of a program's memory that starts as zero and is not in the file. ([4](04-memory-and-protection.md))

**cache**: a small fast memory that holds a copy of something slower. The processor has an instruction cache and a data cache; the file system has a cache of 81 sectors. ([7](07-file-system.md), [11](11-the-simulator.md))

**CAUSE**: the special register that holds the *vector* of the last trap, and after a page fault the page. Written, it enters a page into the *page guard*. ([3](03-traps-and-system-calls.md), [4](04-memory-and-protection.md))

**CFG**: the special register with the processor's switches. ([15](15-index.md#special-registers-and-cfg))

**cluster**: the unit of allocation of a file system. In TFS one cluster is one *sector*, 729 trytes. ([7](07-file-system.md))

**console**: a screen of text with a keyboard queue, in the kernel. There are three screens and nine window consoles. ([6](06-consoles-windows-pins-network.md))

**context switch**: changing the processor from one process to another by changing the stack pointer. ([2](02-processes-and-scheduling.md))

**damage** (in WIN): a rectangle of the screen that is no longer right and must be painted again. ([8](08-win-inside.md))

**datagram**: one message of the network layer of the kernel, with a station and a port at each end; it may be lost. ([6](06-consoles-windows-pins-network.md))

**deadlock**: a state in which each of some threads waits for something that another of them holds, so none can go on. ([5](05-threads-and-locks.md))

**DMA** (direct memory access): a chip other than the processor moves data over the bus by itself. The block mover U19, the disk U12 and the network controller U16 do it. ([6](06-consoles-windows-pins-network.md), [7](07-file-system.md))

**directory**: a file whose content is a list of 27-tryte entries. ([7](07-file-system.md))

**engine**: one of the three ways the simulator computes the machine: Fast, Gates, Transistors. ([11](11-the-simulator.md))

**EPC**, **EFL**: the registers that hold the return address and the flags that a trap saved. ([3](03-traps-and-system-calls.md))

**FAT** (file allocation table): the table that says, for each cluster, which cluster follows. ([7](07-file-system.md))

**frame** (of memory): a place of 729 trytes in real memory that the page guard gives to a page of a program when virtual memory is on. **frame** (in the network): what goes on the wire, up to 363 trytes and a check tryte. **frame** (in the web protocol): one binary message of the server with a header and a list of blocks. ([6](06-consoles-windows-pins-network.md), [12](12-server-and-web.md))

**guard**: see *page guard*.

**handle**: a small number that a program uses for an open file, pipe or mutex; an index into the table of the process. ([2](02-processes-and-scheduling.md))

**hand-over**: moving the machine from one *engine* to another. ([11](11-the-simulator.md))

**idle process**: process 0, the code that started the kernel; it runs when nobody else is ready and sleeps in `HLT`. ([1](01-power-on.md), [2](02-processes-and-scheduling.md))

**interrupt**: a trap that comes from a device, not from the program. Lines 0 to 17; the vector is -10 minus the line. ([3](03-traps-and-system-calls.md))

**kernel**: the part of the operating system that runs in mode -1 and does what programs may not do themselves. ([2](02-processes-and-scheduling.md) to [6](06-consoles-windows-pins-network.md))

**lockstep test**: a test that runs two implementations side by side and compares them after every step. ([11](11-the-simulator.md))

**loader**: the code in the kernel that reads an `.EXE` file, places it in memory and starts it. ([4](04-memory-and-protection.md))

**mode**: the trit M of the flags: -1 kernel, 0 trusted program, +1 ordinary program. ([3](03-traps-and-system-calls.md), [4](04-memory-and-protection.md))

**mutex**: a lock that only one thread can hold; one word in memory. ([5](05-threads-and-locks.md))

**non-preemptive**: of the kernel: it is not taken off the processor in the middle of what it is doing; it gives it up only by sleeping or yielding. ([2](02-processes-and-scheduling.md))

**node** (TFS): the kernel's record of an open disk file. ([7](07-file-system.md))

**optimiser**: the part of a compiler that makes the code faster without changing what it does. ([9](09-compiler.md))

**page**: 729 trytes of memory, the unit of the *page guard*. Page number = (address + 364) div 729. ([4](04-memory-and-protection.md))

**page guard**: the circuit in the processor that checks loads and stores against 27 entries, in nine sets of three. ([4](04-memory-and-protection.md))

**parameter block**: the table at offset 9 of the boot sector that says where the FAT, the root directory and the kernel are. ([1](01-power-on.md), [7](07-file-system.md))

**pipeline**: the processor's way of working on several instructions at once, in four stages: Fetch, Decode, Execute, Memory. ([11](11-the-simulator.md))

**port**: a number that addresses a device register, used with `IN` and `OUT`. ([15](15-index.md#ports))

**POST**: power-on self-test; the code written to port 100 to say how far the start got. ([1](01-power-on.md))

**preemption**: taking the processor from a program that has not finished its turn. TernDOS does it to programs, not to the kernel. ([2](02-processes-and-scheduling.md))

**process**: a running program with its memory, handles and place in the process table. ([2](02-processes-and-scheduling.md))

**race**: a bug in which the result depends on which of two threads happens to run first. ([5](05-threads-and-locks.md))

**register allocation**: choosing which of the real registers holds each value of the program; a graph colouring problem. ([9](09-compiler.md))

**relocation**: fixing the addresses in a program to the place where it was loaded. ([4](04-memory-and-protection.md), [10](10-assembler-and-formats.md))

**restartable sequence**: a short piece of code that the kernel restarts from its first instruction if the thread was interrupted in it, so that it acts as if it were indivisible. ([5](05-threads-and-locks.md))

**round robin**: taking turns in a fixed order. ([2](02-processes-and-scheduling.md))

**sector**: 729 trytes on the disk; the unit of reading and writing. ([7](07-file-system.md))

**shadow copy**: writing new data beside the old and switching in one step, so a failure leaves the old or the new. ([7](07-file-system.md))

**slice** (time slice): the 9 ticks, 90 ms, that a process may run before the next gets its turn. ([2](02-processes-and-scheduling.md))

**stack**: memory used for return addresses and local variables, growing downwards. A process has a stack of its own and a *kernel stack*. ([2](02-processes-and-scheduling.md))

**strength reduction**: replacing a costly operation (multiplying by a constant) with cheaper ones (shifts and adds). ([9](09-compiler.md))

**SWP**: the instruction that exchanges a register with a word of memory in one step, so that no interrupt and no other chip can come in between. A spin lock is made of it. ([5](05-threads-and-locks.md))

**system call**: a request from a program to the kernel, made with `INT 33`. ([3](03-traps-and-system-calls.md))

**thread**: a line of control within a program; in TernDOS an entry of the process table with a `leader`. ([5](05-threads-and-locks.md))

**tick**: 10 ms of machine time, one timer interrupt. ([2](02-processes-and-scheduling.md), [3](03-traps-and-system-calls.md))

**trap**: the processor's jump to the kernel when something happens: a system call, a fault, an interrupt. ([3](03-traps-and-system-calls.md))

**trap frame**: the registers that `trap_entry` pushes, saved state of the interrupted code. ([3](03-traps-and-system-calls.md))

**trit**: one balanced ternary digit: minus, nothing or plus. It is the smallest piece of information of this machine, a little more than one and a half bits (log₂ 3 = 1.58).

**tryte**: nine trits, -9,841 to 9,841, so 19,683 different values. It is the unit of memory: every address names one tryte, as every address of a PC names one byte.

**word**: two trytes, 18 trits, -193,710,244 to 193,710,244. A register, an `int` and a pointer are one word. A word has the address of its first tryte.

**trusted program**: a program whose `.EXE` header says it may use all instructions and pages; the claim is not checked. ([4](04-memory-and-protection.md))

**vector**: the number of the cause of a trap, from -40 to 40; slot *n* of the table is at `IVEC + 9n`. ([3](03-traps-and-system-calls.md))

**virtual memory**: addresses that the processor changes into others on the way to memory (CFG trit 6, MAP). A program can then have the same addresses as another, or more memory than there is. TernDOS does not use it; the sample `PAGES.ASM` does. ([4](04-memory-and-protection.md))

**virtual register**: a name for a value in the compiler before it is placed in a real register. ([9](09-compiler.md))

**window manager**: the program that makes window consoles and copies what they show to its own screen: WIN or DESK. ([6](06-consoles-windows-pins-network.md), [8](08-win-inside.md))

**WebSocket**: a long-lived two-way connection between the browser and the server; `/ws` carries the screen and the state. ([12](12-server-and-web.md))
