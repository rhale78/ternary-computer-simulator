# Week 3: Scheduling

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

One processor, many processes. The scheduler decides who runs. A good scheduler makes everybody feel they have the machine. This lesson measures what that costs.

> **Notes.** Reading: [Processes and scheduling](../../../book/5-inside/02-processes-and-scheduling.md), and [the kernel page](../../../os/kernel.md), the section The scheduler. Lab: [Lab 3](../labs/03-scheduling.md). Quiz 1 is this week or next, on weeks 1 to 3.

## Try it first

`burn` computes for a while and says how long it took. Run it alone, then three at once:

```text
H:\>burn 3000
process 7: 3000 rounds took 623 ms
H:\>burn 3000 & burn 3000 & burn 3000
[8] started
[9] started
process 9: 3000 rounds took 1705 ms
process 8: 3000 rounds took 1703 ms
process 10: 3000 rounds took 1707 ms
[8] burn has ended
[9] burn has ended
H:\>
```

If you had a fair scheduler, how long should the three take? Why is it not exactly that?

> **Notes.** Alone: 624 ms. Three together: about 1,700 ms each, 2.7 times as long, not 3. The work of each is the same. The explanation: while one waits it does not use its slice, the shell and the screen also need time, and the numbers come from the clock, not from a count of cycles. Do not claim a reason you did not check: say "less than 3 times" and ask why.

## Round-robin

The processes that are `ready` stand in a ring. The first gets the processor for a **time slice**: **9 ticks of 10 ms: 90 ms**. When the slice is used up, the timer interrupt sets a flag, the kernel switches to the next.

| Number | Value |
|---|---|
| tick | 10 ms (the timer interrupts 100 times a second) |
| slice | 9 ticks |
| context switch | saves 3 registers and the stack pointer, loads the others |

A process that waits (for a key, a disk, a lock) gives up the processor at once, and when its event comes it is run **first**: the one woken last goes first.

> **Compare with binary.** Round-robin is the oldest scheduling policy and the same on any machine. A real system adds priorities and many queues. TernDOS has none of that, which makes the behaviour easy to predict, and a long job and an interactive one are not told apart except by the woken-first rule.

## Preemption: not in the kernel

The timer can take the processor from a **program** at any time. It does **not** take it from the **kernel**: a timer interrupt in the middle of a system call is counted, the flag is set, and the kernel goes on until it returns to the program or sleeps.

| | A program | The kernel |
|---|---|---|
| can be preempted | yes | no |
| a runaway loop | loses the processor when the slice ends | would hang the machine |
| shared data | needs locks (week 7) | needs none against other processes, but against interrupt handlers |

> **Notes.** This is a design choice that makes the kernel simple and puts the risk in the kernel's own code. Linux has since made its kernel preemptible, at the price of locks everywhere. Students enjoy being asked which is right; both are, for different goals.

## The cost of a switch

A system call that gives the processor up, `yield`, costs about 460<!--=kernel.yield--> cycles (the kernel has a test with the limit 650). A slice is 9 × 10 ms × 5 MHz = **450,000 cycles**. So a switch costs about 0.1 % of a slice.

If the slice were 1 tick, a switch would cost about 0.9 % of its slice. A shorter slice feels faster for the person who types, and wastes more on the switching.

> **Notes.** The 460 and 650 are from the kernel's own speed test (the speed tests of the kernel in the repository). The arithmetic is the students' job: 450,000 divided by 460.

## The kernel's choice

```text
$ grep -n "SLICE\|HZ" os/kernel/kernel.h
10:#define HZ        100       /* timer ticks per second */
11:#define SLICE     9         /* ticks a program may run before the next one gets a turn */
```

In week 10 you change `SLICE` in a copy of the kernel and measure again.

## What you can do now

- say what round-robin and a time slice are, and give the numbers of TernDOS
- say why the kernel is not preempted, and what that costs and gains
- measure the effect of sharing the processor
- say what a context switch costs

Next week: how a program asks the kernel for something.
