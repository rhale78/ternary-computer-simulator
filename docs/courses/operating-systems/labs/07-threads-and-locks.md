# Lab 7: Threads and locks

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files on the system disk: `C:\SAMPLES\RACE.C`, `SPIN.C`, `LOCKS.C`, `PHILO.C`. Copy them to your folder to compile (`cc race.c`).

## 1. See the race

Run `race` three times.

1. The counters of the first run (without a mutex): ______ ______ ______
2. How many additions should there be? ______ The loss in percent for each run: ______
3. The run with the mutex: counter ______ , time ______ ms. Number of additions ______
4. Time per addition with and without: ______ ______ Which is faster per addition? ______

## 2. Read the code

Open `race.c`.

5. Find the line `counter++` (or the same in words). Write its three machine steps: ______
6. A timer interrupt comes after step 1. Another thread adds 10 and gives the processor back. What does the first thread write at step 3? ______

## 3. Three locks

Run `spin`.

7. The three lines of output: ______
8. Which is wrong, and by how much? ______
9. Of the two correct ways, which is slower, and why does "exchange and yield" not have its problem? ______
10. In `spin.c` find the use of `__swap` (the instruction `SWP`). Why can that lock **not** be broken by a timer interrupt in the middle? ______

## 4. A deadlock

`philo` has five philosophers (threads) and five forks (mutexes). Any key ends it.

11. Run `philo` and wait. What does the screen say after some time? ______ How many meals did each get? ______
12. Run `philo safe`. What is different on the screen after the same time? ______
13. In `philo.c`, find the lines that make the difference (`safe`, `first`, `second`). Write the rule in one sentence: ______ and say why it makes a circle of waiting impossible: ______

## 5. Your own

Write a program of two threads that each add 1 to a shared counter 10,000 times, **with** a lock that you build from `__swap`. Hand in the program and its output.

14. The counter at the end: ______

## Hand in

The sheet and your program.
