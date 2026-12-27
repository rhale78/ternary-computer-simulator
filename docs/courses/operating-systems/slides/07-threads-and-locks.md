# Week 7: Threads and locks

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Two threads add 1 to one number, a million times between them. The number at the end is not a million. This lesson shows why, live, and then builds the lock that makes it right.

> **Notes.** Reading: [Threads and locks](../../../book/5-inside/05-threads-and-locks.md), the part about the race, and the comments at the top of `RACE.C` and `SPIN.C` in `C:\SAMPLES`. The machine has the instruction `SWP`; the mutex of the library does without it and uses a routine that the kernel restarts (section 4 of the chapter). Lab: [Lab 7](../labs/07-threads-and-locks.md).

## Try it first

Run `RACE`. It starts two threads that add 1 to the same counter, 500,000 times each.

```text
H:\>race
Two threads add 1 to the same counter.

without a mutex 1000000 additions, counter  748792, 3262 ms: 251208 lost
with a mutex     100000 additions, counter  100000, 5099 ms: correct
H:\>
```

What should the counter be? What is it? Run it twice: do you get the same number?

> **Notes.** Each run loses another number: where the timer falls is up to the clock (the comment at the top of `RACE.C` says so; two test runs gave 834,033 and 748,792). Run it twice in front of the class. The point is that it is wrong by a large amount: in one test run a quarter of the additions were lost.

## Why it goes wrong

`counter++` looks like one step. It is three:

```asm
        LD    A, [counter]      ; 1. load
        ADD   A, 1              ; 2. add
        ST    [counter], A      ; 3. store
```

If the timer strikes **after the load and before the store**, the other thread gets the processor, adds for a whole slice, and the first thread then writes back its old value plus 1. All those additions are lost.

| Thread 1 | Thread 2 | `counter` |
|---|---|---|
| load: A = 5 | | 5 |
| (timer: switch) | load, add, store, ... 10 times | 15 |
| add: A = 6 | | 15 |
| store | | **6** |

> **Notes.** Draw the table on the board and ask which values of the counter are possible. The answer is "anything from n to 2n". The word for this is a **race condition**, and the code between load and store is a **critical section**.

## What a lock must do

Only one thread at a time inside the critical section. The first idea:

```c
while (door != 0) { }   /* wait until it is open */
door = 1;               /* go in */
```

This **is** wrong, for the same reason: the timer may strike between the `while` and the `door = 1`, and two threads both see 0 and both go in. A lock that has to be locked first is no lock.

What is needed is **one step** that looks at the door **and** closes it.

## SWP: look and close in one step

`SWP A, [X]` puts `A` into the word and gives back what was there, **in one step**. No interrupt can come in the middle.

```c
while (__swap(&door, 1) != 0) { }   /* only one thread gets the 0 back */
```

Everybody writes a 1. Only one of them gets the 0 back, and that one is inside. The others have changed nothing, since the door was 1, and try again: a **spin lock**.

> **Compare with binary.** Test-and-set, exchange or compare-and-swap exist on every processor; `SWP` is the exchange of x86. It is not a ternary idea; a ternary lock could also keep a third state (for example "closed, and somebody waits") in one word, which a bit cannot, but TernDOS does not do that.

> **Notes.** That last idea is a possibility, not a feature; present it as a thought.

## Three ways, measured

```text
H:\>spin
Two threads add 1 to the same counter, 36000 times together.

look, then close    counter  27798, 3056 ms: 8202 lost
exchange            counter  36000, 2954 ms, 292453 times in vain: correct
exchange and yield  counter  36000, 1695 ms,      8 times in vain: correct
H:\>
```

| Way | Result | Cost |
|---|---|---|
| look, then close | lost additions | cheap and wrong |
| exchange (`SWP`) | correct | hundreds of thousands of turns in front of a closed door (the "in vain" count of the run above): threads spin |
| exchange and yield | correct | a handful of turns in vain: a thread that finds the door shut lets the other run |

With one processor a spinning thread wastes its slice: the one that holds the door cannot go on while the spinner has the processor. **Yielding** is polite.

## The mutex: sleep instead of spin

A **mutex** is a lock whose waiters **sleep**. The kernel keeps a queue and wakes the right one.

```c
mutex_lock(&door);
counter++;
mutex_unlock(&door);
```

In `RACE`, the second run uses a mutex: 100,000 additions, correct, and slower **per addition**: in the run above it took more milliseconds for a tenth of the additions. A correct counter costs time; look at the numbers and say how many times.

| | Spin lock | Mutex |
|---|---|---|
| waiting costs | processor time | nothing (asleep) |
| taking a free lock | one instruction | a call into the kernel when there is a fight |
| good for | very short sections, several processors | everything that may wait |

## Deadlock

Two threads, two locks, taken in opposite order: each holds one and waits for the other. Nothing ends. `PHILO.C` in `C:\SAMPLES` has five philosophers and five forks and shows it, and a way out (a rule for the order in which forks are taken).

> **Notes.** The rule of ordering is the practical answer: number the locks and always take the lower first. The book has more (Part 5, chapter 5).

## What you can do now

- show with a table how an addition gets lost
- say what a critical section is, and why look-then-close is not a lock
- say what `SWP` does and what a spin lock is
- say when a mutex is better than a spin lock, and the other way round
- describe a deadlock and one way to prevent it

Next week: what happens to files when the power goes.
