# Final exam: operating systems

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

You may use the book chapters and your lab sheets. No machine.

1. Put the start chain in order and say, for each link, one thing it knows and one thing it does not: kernel, reset, shell, BIOS, `SYSTEM`, boot sector. (6 points)

   ______

2. Name the five states of a process and draw the arrows that connect them (a diagram in words or a picture). Mark the arrow of a process that waits for a key. (6 points)

   ______

3. A slice is 9 ticks of 10 ms. A context switch costs about 1,168 cycles on a 5 MHz machine. (8 points)
   - a) How many cycles are in one slice? ______
   - b) What part of a slice does one switch cost? ______
   - c) The slice becomes 1 tick. The same part? ______

4. The kernel is not preempted. Give one advantage and one disadvantage. (6 points)

   ______

5. A program calls `INT 33` with `A` = 4. Describe in six or seven steps what happens until the program runs again with the answer. (8 points)

   ______

6. Why does the kernel check the pointers that a program gives it? Give an example of what could go wrong without the check. (6 points)

   ______

7. A page is 729 trytes. A program is 10,288 trytes. How many pages does it cover at least? What does the guard do when the program reaches for a page that has no entry, and what does the kernel do next? (8 points)

   ______

8. The sample `PAGES.ASM` has three frames. With 3 pages it needs 7,371 instructions, with 4 pages 27,746. (8 points)
   - a) Explain the jump. ______
   - b) What is thrashing? ______
   - c) Name one rule that would do better for this loop, and one loop for which it would be worse. ______

9. Two threads each add 1 to one counter 500,000 times. The result is 748,792. (8 points)
   - a) Explain, with the three steps of the addition, how additions are lost. ______
   - b) Say why `SWP` makes a lock possible, and write the loop that takes the lock. ______
   - c) Say when you would take a spin lock and when a mutex. ______

10. Five philosophers, five forks, everyone takes the left fork first. What happens? Give one rule that prevents it and say why it works. (6 points)

    ______

11. A file system writes the FAT, the content, the directories and then frees chains, in that order. (10 points)
    - a) Give what a power cut leaves after each of the first three writes. ______
    - b) Why are chains freed last? ______

12. Three ways to move 100,000 trytes from the disk to the disk: a program loop, DMA through memory, and the disk's own copy command. Order them by cost in processor time from most to least, and say which one the shell's `COPY` uses. (6 points)

    ______

13. You must add a system call to a kernel. List the files you change and what you change in each. How do you test it, and what do you do when the machine does not start? (8 points)

    ______

14. Binary comparison. (6 points)
    - a) Give two things in this course that are the same in a binary machine. ______
    - b) Give one thing that is different on TERN-1, and say if it helps or hurts. ______
