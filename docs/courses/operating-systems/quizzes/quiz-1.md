# Quiz 1: weeks 1 to 3

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. Which link of the start chain first knows what a file is? (1 point)
   - a) the BIOS
   - b) the boot sector
   - c) the kernel
   - d) the processor's reset
2. In `PS`, which process is `IDLE`? (1 point)
   - a) pid 0, the one that runs when nothing else wants to
   - b) pid 1, the first shell
   - c) the process that mounts drive C
   - d) the one that waits for the keyboard
3. How many states has a process in TernDOS? (1 point)
   - a) 2
   - b) 3
   - c) 5
   - d) 27
4. A process in the state `sleeping` becomes `ready` when... (1 point)
   - a) its slice is used up
   - b) the event it waited for comes
   - c) its parent ends
   - d) the user types `PS`
5. The slice is 9 ticks and a tick is 10 ms. How long may a program run before the next gets a turn? (1 point)
   - a) 9 ms
   - b) 90 ms
   - c) 900 ms
   - d) 9 s
6. Which is true of the TernDOS kernel? (1 point)
   - a) a timer interrupt stops it at any instruction
   - b) it is not preempted: it goes on until it returns to a program or sleeps
   - c) it has no timer
   - d) it runs only when the shell is idle
7. Three programs that only compute run together on one processor. Alone each takes 600 ms. About how long does each take together? (1 point)
   - a) 600 ms
   - b) 900 ms
   - c) a little less than 1,800 ms
   - d) a little more than 1,800 ms
8. A finished process stays in the table until... (1 point)
   - a) the next tick
   - b) its parent has read the exit code (or its place is needed)
   - c) the machine is restarted
   - d) it is killed a second time
