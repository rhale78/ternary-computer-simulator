# Quiz 4: weeks 9 and 10

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. A device is reached through... (1 point)
   - a) ports (`IN`, `OUT`) and a line that raises an interrupt
   - b) files only
   - c) the compiler
   - d) the BIOS only
2. In which way does the data not pass through the processor? (1 point)
   - a) a loop of `IN` and `ST`
   - b) DMA (the device moves it by itself)
   - c) `fread` and `fwrite`
   - d) `printf`
3. `COPY` was about 8.5 times cheaper than a program that read and wrote blocks. The main reason is... (1 point)
   - a) the disk controller copies sector to sector without the data coming to the processor
   - b) `COPY` is written in assembly
   - c) the program had to be compiled
   - d) `COPY` skips the checks
4. Polling compared with interrupt-driven: (1 point)
   - a) polling uses processor time while it waits
   - b) polling is always better
   - c) interrupts cannot wake a process
   - d) there is no difference
5. To add a system call to a copy of the kernel you do **not** need to... (1 point)
   - a) give it a number in `sys.h`
   - b) write the function and put it in the table in `syscall.c`
   - c) change the limit in `syscall()`
   - d) change the BIOS
6. A program gets -13 for call 109 on the original kernel. Why? (1 point)
   - a) the original has no call 109
   - b) the program is wrong
   - c) the disk is full
   - d) the time slice is too short
7. You change `SLICE` from 9 to 3. What do you expect? (1 point)
   - a) more switches; a small cost for the same work; a quicker answer for the user
   - b) the machine goes three times faster
   - c) nothing changes
   - d) the kernel does not start
8. A new kernel does not start. First you... (1 point)
   - a) go back to the last build that worked and redo one change
   - b) change three more things
   - c) buy a new disk
   - d) delete `os/`
