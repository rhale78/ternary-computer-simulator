# Operating systems on the TERN-1

**Level:** College.
**Time:** 10 weeks, one lesson of 90 minutes and one lab of 90 to 180 minutes each week

A first course on how an operating system works, with a small one that you can read to the last line: TernDOS, on the simulated balanced ternary computer TERN-1. You watch the machine start, measure processes and scheduling, see a race and a lock, cut the power on a file system, and at the end change the real kernel (in a copy) and run the result. Every number in the slides was printed by the machine.

> **For teachers.** Everything you need is in this folder. The answer keys are in a file that opens only with a password: [how teachers get it](../README.md#how-a-teacher-gets-the-keys). The programs of the course are in [code](code/); you can run them without the web page, with the `tern` tool.

## For whom

- computer science and engineering students in a first operating-systems course
- programmers who have used an operating system and want to see inside one

## Prerequisites

- the [assembly course](../assembly/README.md), or the same knowledge: registers, the stack, calls, traps and interrupts (week 4 of the assembly course is the minimum)
- one language, C is best; the labs read and change C and a little assembly
- a computer with a web browser; for the command-line parts also the .NET SDK to build `tern` ([the guide](../../guide/start.md)). A build of the whole system takes about 30 seconds.

## What you will be able to do (tested by the quizzes, the exam and the project)

1. name the links from power-on to the prompt, and say what each one knows
2. read the table of processes, and say what the states are and what moves a process between them
3. explain round-robin scheduling with numbers (slice, tick, cost of a switch) and measure its effect
4. follow a system call from `INT 33` to the answer, and say why it costs what it costs
5. explain memory protection with a page guard, and what it does not protect against
6. explain demand paging and thrashing, and show them on a small kernel
7. show a race condition, and build and compare a spin lock and a mutex; recognise a deadlock
8. explain how a file system keeps its promises through a power cut, by the order of its writes
9. compare programmed I/O, DMA and a copy done by the disk, with measured numbers
10. change a kernel in a copy, build it, and show that the change works

## Calendar

| Week | Topic | Slides | Lab |
|---|---|---|---|
| 1 | From power-on to the prompt | [1](slides/01-from-power-on-to-the-prompt.md) | [1](labs/01-from-power-on-to-the-prompt.md) |
| 2 | Processes | [2](slides/02-processes.md) | [2](labs/02-processes.md) |
| 3 | Scheduling | [3](slides/03-scheduling.md) | [3](labs/03-scheduling.md), quiz 1 |
| 4 | Traps and system calls | [4](slides/04-traps-and-system-calls.md) | [4](labs/04-traps-and-system-calls.md) |
| 5 | Memory and protection | [5](slides/05-memory-and-protection.md) | [5](labs/05-memory-and-protection.md) |
| 6 | Virtual memory | [6](slides/06-virtual-memory.md) | [6](labs/06-virtual-memory.md), quiz 2 |
| 7 | Threads and locks | [7](slides/07-threads-and-locks.md) | [7](labs/07-threads-and-locks.md) |
| 8 | Files and crash safety | [8](slides/08-files-and-crash-safety.md) | [8](labs/08-files-and-crash-safety.md), quiz 3, project starts |
| 9 | Devices, drivers and DMA | [9](slides/09-devices-and-dma.md) | [9](labs/09-devices-and-dma.md) |
| 10 | Changing the kernel | [10](slides/10-changing-the-kernel.md) | [10](labs/10-changing-the-kernel.md), quiz 4, project due |

The [week plan](week-plan.md) says what to read and do. The quizzes are [1](quizzes/quiz-1.md), [2](quizzes/quiz-2.md), [3](quizzes/quiz-3.md) and [4](quizzes/quiz-4.md). The [final exam](exams/final-exam.md) is in the week after week 10. The [project](project/project.md) has its own [rubric](project/rubric.md).

## Grading (a proposal, change it as you like)

| Part | Share |
|---|---|
| four quizzes | 15 % |
| labs (done or not done) | 25 % |
| project | 25 % |
| final exam | 35 % |

## What to install

For the web page, nothing. For the labs on the command line, `tern` (built as the book says) and a folder for your programs, given to the machine with `--share folder`: inside, it is drive `H:`. Week 10 needs a copy of the folder `os/` and the build, `tern build myos -o mysystem`.

## What this course does not teach

- **Users and passwords.** TernDOS has no users. The chapter on memory says what the guard protects against and what it does not.
- **More than one processor.** TERN-1 has one. The locks of week 7 are right on one processor; on several you need more.
- **Networks.** See the [networking course](../networking/README.md).
- **Speed.** TernDOS is made to be read, not to be fast. Compare numbers in the course with each other, not with a binary machine.

## Binary and ternary, side by side

Almost everything in an operating-systems course is the same on every processor. The course says where it is not.

| Part | Same as binary | Different here | Better or worse |
|---|---|---|---|
| scheduling, processes, system calls | all of it | nothing | the same |
| memory protection | pages, a table the processor looks in | a page is 729 trytes; the guard is filled by the kernel after a trap | simple to read; coarse |
| virtual memory | demand paging, page-replacement, thrashing | the sample kernel fills the table by software, as the MIPS did | the same cliff as in a binary machine |
| locks | an atomic exchange (`SWP`) | none; a third state in a word is possible but not used | the same |
| file system | a FAT, ordered writes | a cluster is one sector of 729 trytes | the same weaknesses of a FAT |
| devices, DMA | ports, lines, interrupts, DMA, bus sharing | none | the same |
| memory speed | caches | two arenas, the upper RAM is slower with the small caches (1.8 to 2.7 times) | worse |

## How it fits other curricula

The topics follow the usual order of an operating-systems course (ACM/IEEE computer science curricula list processes, scheduling, memory management, file systems and I/O under operating systems): processes, scheduling, memory, concurrency, storage, devices. Week 6 can be dropped for a shorter course; the kernel change of week 10 is the part that students remember.

## Licence

The programs are MIT, the texts CC BY-SA 4.0. Use and change them for your teaching, and keep the name of the licence.
