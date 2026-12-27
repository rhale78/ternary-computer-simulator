# Quiz 2: weeks 4 to 6

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. In a system call by `INT 33`, where does the program put the number of the call? (1 point)
   - a) in `A`
   - b) on the stack
   - c) in `CAUSE`
   - d) in `FP`
2. A call returns -13. What does that mean? (1 point)
   - a) the call worked and the answer is -13
   - b) `E_INVALID`: the kernel refused the call or an argument
   - c) the file is not found
   - d) the process was killed
3. Why does a system call cost many times more than an ordinary call? (1 point)
   - a) the kernel has to save registers, change the stack, check, look up the call, and come back
   - b) the processor is slower in kernel mode
   - c) a system call always waits for the timer
   - d) the program has to be compiled again
4. A page of the guard is how big? (1 point)
   - a) 27 trytes
   - b) 243 trytes
   - c) 729 trytes
   - d) 19,683 trytes
5. A program writes through a pointer that is 0. What does TernDOS do? (1 point)
   - a) writes into address 0 without a message
   - b) stops the program with a message ("null pointer") and goes on
   - c) restarts the machine
   - d) asks the user
6. Which protects a TernDOS program from a bad program? (1 point)
   - a) the page guard, but a program that says it is trusted may use everything
   - b) a password
   - c) the file system
   - d) the compiler alone
7. In `PAGES.ASM` with three frames, the cost jumps most between... (1 point)
   - a) 2 and 3 pages
   - b) 3 and 4 pages
   - c) 7 and 8 pages
   - d) it never jumps
8. Which does **not** apply to TernDOS? (1 point)
   - a) programs get blocks of memory
   - b) the guard stops a stray write
   - c) demand paging gives programs more memory than there is
   - d) the kernel checks the pointers that a program gives
