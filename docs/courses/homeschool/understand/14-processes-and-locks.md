# Unit 14: Processes, sharing, and locks

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** Stage 2 unit 13 (`PS`), unit 10.
**You will have:** a student who explains what a process is, how a computer with one processor runs many, and why two processes that share a number can lose counts without a lock.

```mermaid
sequenceDiagram
    participant P as Process 1
    participant Q as Process 2
    participant M as the shared number
    P->>M: read 100
    Q->>M: read 100
    P->>M: write 101
    Q->>M: write 101
    Note over M: two additions, but the number grew by one
```

*Figure 1: How an addition is lost. Both read the old value, both write the same new one.*

## The aim

One processor does one thing at a time, and a system still seems to run many programs. The student sees how, and meets the oldest trap of shared memory.

## What to say and do

**1.** Run `PS` again:

```text
C:\>PS
  Pid Parent Screen State      Address     Size   CPU time  Name
    0      0      1 ready            0        0       0.05  IDLE
    1      0      1 sleeping         0        0       0.30  SYSTEM
    2      1      1 waiting     741766    54756       0.14  COMMAND
    3      1      2 sleeping    686362    54751       0.00  COMMAND
    4      1      3 sleeping    630958    54751       0.01  COMMAND
    5      2      1 running     618565    12355       0.03  PS
C:\>
```

Each line is a **process**: a program that is running, waiting or sleeping, with its own memory (the column *Size*). The system gives each in turn a short time on the processor. Which one is `running` right now? The `PS` itself.
2. Ask: "How can one processor run `PS` and three `COMMAND` programs?" It does not, at the same time. The clock **interrupt** every so often stops the program; the system chooses another. The change is so quick that nobody sees it. Book: [Processes and the scheduler](../../../book/5-inside/02-processes-and-scheduling.md).
**3.** Now the trap. Run `LOCKS`:

```text
C:\>LOCKS
Two processes count to 18000 together.

without a lock    11973  6027 additions are lost
interrupts off    18000  correct
Peterson's lock   18000  correct

The kernel has the same problem and the same cure: see System in the web page.
C:\>
```

Two processes count to 18,000 **together**, by adding to one number. Without a lock, in this run, 6,027 additions were lost. The numbers differ from run to run, because the interrupt strikes at different places. With the interrupts turned off while adding, or with **Peterson's lock**, the answer is right.
4. Explain Figure 1 with two students' hands, one pencil and one slip of paper with a number.
5. Compare the cures:

   | Cure | How it works | Price |
   |---|---|---|
   | Interrupts off | nobody can stop the addition | only the system may do it; a long wait blocks everything |
   | Peterson's lock | the two processes agree by flags who goes first | busy waiting; works for two processes only |

   [Threads and locks](../../../book/5-inside/05-threads-and-locks.md) shows more.

> **Compare with binary.** Nothing in this unit is ternary. A race is a race on any computer. This is the point to be stressed: the hard problems of a system are the same, whatever the digits.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "Both ran at the same time" | There is one processor | Draw who has the processor when |
| The numbers of `LOCKS` change | The interrupt comes at a different moment | That is the point: the bug is not repeatable |
| A lock thought of as a door | It is an agreement | Show that nothing forces a process to obey |

## How to see that it was understood

Ask: "Why does the bug appear only sometimes?" It needs the interrupt at one particular instant.

**Next:** [worksheet 14](14-processes-and-locks-worksheet.md), then [unit 15](15-protection.md).
