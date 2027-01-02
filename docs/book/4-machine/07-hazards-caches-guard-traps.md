# 7. Hazards, prediction, caches, the page guard and traps

**Level:** College (the first sections of each part are School level).
**You need:** chapter 6.
**You will have:** the reason for every bubble in the pipeline film, what the CFG switches buy (with measured cycles), how the memory guard protects the kernel, and what happens in a trap.

## The simple story

A pipeline works only if the instructions are independent. They are not. Three things go wrong, and each has a cure that costs hardware:

| Trouble | Example | Cure |
|---|---|---|
| **Data hazard**: an instruction needs a result that is not written yet | `ADD A,B` then `SUB C,A` | wait, or **forward** the value |
| **Control hazard**: a jump changes where the next instruction is, but two more are already fetched | `DJNZ A, loop` | **predict** the jump |
| **Memory is slow**: one read can take many clock cycles | `LD C,[A]` | **caches**, and waiting when needed |

And a fourth thing is not a trouble but a duty: a program must not be able to wreck the system. That is the **page guard**.

## Data hazards and forwarding

A register is written three stages after it is computed. In between, the register file still holds the **old** value.

Two ways out:

| Mode | What Decode does | Cost |
|---|---|---|
| **waiting** (CFG FWD off) | holds the instruction until the older writer has reached Writeback | up to two cycles per dependency |
| **forwarding** (FWD on) | Execute takes the value from the Memory or Writeback stage (one trit per operand says where) | none, except after a load |

The one case forwarding cannot fix is **load-use**: `LD C,[A]` then `ADD C,C`. The value does not exist until the Memory stage has read it, so the following instruction waits one cycle (the circuit calls it `LOAD_USE`; `u1/core/hazards`, 75 gates).

Measured program: `MOV A,1000; MOV B,3; ADD A,B; LD C,[A]; ADD C,C; HLT`. It takes **9 cycles** with one hazard stall (the `ADD C,C`). With only PIPE on (no forwarding), the 14-cycle loop of chapter 6 needs 15 cycles.

A stall spreads backwards: a stage hands on its work only if the next stage has room. If Memory waits for the bus, everything behind it waits, and Writeback holds its value so that forwarding still finds it.

## Control hazards and the predictor

A jump is settled in Execute, two stages after Fetch. Taken without a guess, two instructions fetched for nothing. So Decode **guesses**.

The predictor is a table of **27 counters**, chosen by the low three trits of the jump's address. A counter is one trit: − "not taken lately", + "taken", 0 "no idea". With no history, backward jumps (loops) are guessed taken. After the jump is settled, the counter moves one step towards the truth with a single gate (the sign of old + outcome). A wrong guess is never dangerous, only slow.

Measured costs (gate-level board, all switches on):

| Case | Empty Execute slots |
|---|---|
| relative jump guessed taken, taken | 1 |
| relative jump guessed wrong | 2 |
| `JMP [reg]` (target only in a register), taken | 2 |
| `BR3`, taken | 2 |
| `RET` | 3 |

## Memory and the caches

Memory is much slower than the processor: reading it takes one bus cycle plus **W wait states**. Both Fetch and Memory want the one bus. The **bus unit** (`u1/bus`) gives Memory priority because its instruction is older, and finishes a fetch that has already begun.

A **cache** keeps recent trytes in a small fast memory beside the processor. The T18 has two, one for instructions and one for data. Each has **three banks of 729 entries**, so any three consecutive trytes are in three different banks and can be read together, wherever they start:

| Address trits | Used for |
|---|---|
| lowest (0) | which bank holds the first of the three trytes |
| next six (1 to 6) | the row, 3⁶ = 729 |
| upper eight (7 to 14) | the tag, to see that the entry belongs to this address |

On a hit the answer is there in the same cycle. On a miss the bus fetches three trytes at once and keeps all three. The data cache must ignore stores to ROM and to addresses with no memory, exactly like memory does; the top trit of the tag names the region (0 RAM, + video memory, − ROM).

How much the wait states cost, on the 5-instruction `hazard` program (one load), measured:

| W | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|
| cycles | 9 | 16 | 23 | 30 | 37 |
| memory stall cycles | 0 | 1 | 3 | 5 | 7 |

To get these numbers yourself: `tern run --bare` always has 2 wait states and prints 23, the column W = 2. For the others, `tern export verilog -o out --program hazard.asm --waits 0 --cfg 121` runs the program on the gate-level board with the wait states you name and writes the count as `CYCLES` into `out/hazard.expected.txt`; on the page of the simulator the settings have "Wait states, 0 to 8". The program is `MOV A, 1000`, `MOV B, 3`, `ADD A, B`, `LD C, [A]`, `ADD C, C`, `HLT`.

Each wait state adds **7 cycles** to this short program. The program does not repeat anything, so its caches only miss; caches pay off when the same code or data is used again, like the loop of chapter 6.

### Small and large caches

How large should a cache be? You can try it: switch **Large caches** off in **Hardware**, and the processor is built again with 243 entries in each bank instead of 729. One trit less of the address chooses the row (trits 1 to 5), and the tag moves down by one trit (6 to 13). Without the trit it loses, it cannot tell the **upper RAM** apart any more, so the small caches leave that out, and a program there goes over the bus for everything. Until 2027-01-01 the small caches were the standard of the TERN-1.

| Program | Where it lies | Hits, instructions: small, large | Hits, data: small, large | Large caches are faster by |
|---|---|---|---|---|
| start until the prompt | RAM | 99.3 %, 99.6 % | 80.3 %, 86.4 % | 1.01 times |
| the compiler, `CC LIFE.C` | RAM | 58.6 %, 78.0 % | 77.9 %, 84.4 % | 1.20 times |
| `SORT`, 500 lines | RAM | 94.7 %, 96.9 % | 84.9 %, 89.2 % | 1.04 times |
| a sieve for primes, 900 words | RAM | 99.3 %, 99.6 % | 4.2 %, 91.2 % | 1.06 times |
| the compiler, `CC LIFE.C` | upper RAM | 18.5 %, 79.4 % | 11.1 %, 83.1 % | 1.82 times |
| `SORT`, 500 lines | upper RAM | 9.3 %, 96.7 % | 8.4 %, 88.9 % | 2.50 times |
| a sieve for primes, 900 words | upper RAM | 3.8 %, 99.6 % | 19.1 %, 91.2 % | 2.69 times |

Three times the memory cells (78,732 trits instead of 26,244) make most programs in the RAM only a little faster. That is usual: the first small cache brings the most, and each enlargement brings less. There is a second price, which our simulator does not show. It gives every memory array the same 5 ns. A real one with three times as many rows has longer wires and answers later, and the cache lies on a long way through the processor. That is why real processors have a small fast cache and a larger, slower one behind it.

## The CFG switches: what each part buys

The special register CFG turns the features on and off at run time (and the five switches of the board `sw1` cover the first five):

| Trit | Feature | Value |
|---|---|---|
| 0 | PIPE: overlap the stages | 1 |
| 1 | FWD: forwarding | 3 |
| 2 | BP: branch prediction | 9 |
| 3 | ICACHE | 27 |
| 4 | DCACHE | 81 |
| 5 | GUARD: check loads and stores (not a switch on the board) | 243 |
| 6 | MAP: the guard also gives each page a frame, which is virtual memory (not a switch on the board) | 729 |

All five board switches on is 1 + 3 + 9 + 27 + 81 = **121**. On the loop of chapter 6, measured:

| CFG | Cycles | Cycles per instruction |
|---|---|---|
| 121 (all on) | 14 | 2.00 |
| 1 (PIPE only) | 15 | 2.14 |
| 0 (nothing) | 38 | 5.43 |

Part 6, chapter 7 builds a small model that predicts these numbers.

## Traps and interrupts

A **trap** is the processor stopping what it does to run a piece of system code. Eight things cause one:

| Vector | Cause | EPC points to |
|---|---|---|
| −1 | illegal instruction (also: running into cleared memory, a tryte 0) | the instruction |
| −2 | division by zero | the instruction |
| −3 | an ordinary program used a kernel-only instruction | the instruction |
| −4 | the page guard has no entry for the page | the load or store |
| −5 | a store to a page that is only for reading | the store |
| −6 | a mapped program runs into a page the guard does not know (virtual memory only) | the instruction |
| −10 − line | hardware interrupt, line 0 to 17 (two interrupt controllers, chapter 11) | the next instruction to run |
| 1 to 40 | `INT n` | the instruction after the INT |

What the circuit does on a trap with vector n: EPC = return address, EFL = FLAGS, CAUSE = n, I and M = − (interrupts off, kernel mode), PC = IVEC + 9n. Each vector slot is 9 trytes: enough for one long jump to the real handler. The low six trits of IVEC are always 0, and 9n fits in trits 2 to 5, so nothing is added; the trits are just wired in between.

Here is a real run of `INT 5` (`tern run --bare --trace`; the program sets IVEC = 3000, which becomes 2916 because the low six trits are cleared; slot 5 is at 2916 + 45 = 2961):

```
    1000  _start        MOV A, 3000              A 0 to 3000
    1002  _start+2      MTS IVEC, A
    1003  _start+3      MFS B, IVEC              B 0 to 2916
    1004  _start+4      MFS C, CYC               C 0 to 13
    1005  _start+5      INT 5
    2961  _start+1961   JMP handler
    2963  handler       MOV X, 77                X 0 to 77
    2965  handler+2     RETI
    1007  _start+7      MFS D, CAUSE             D 0 to 5
    1008  _start+8      MFS E, EPC               E 0 to 1007
    1009  _start+9      NOP
    1010  _start+10     HLT
```

Look at the line after `INT 5`: the trace jumps to 2961, the slot of vector 5. After `RETI` execution goes back to 1007, the instruction after `INT`. CAUSE reads 5 and EPC reads 1007.

**Traps are precise.** All older instructions finish; younger ones are thrown away. The special registers change in program order at the end of Execute, so the next instruction sees the new values without forwarding. An interrupt slips in *between* two instructions: the instruction in Decode has done nothing yet, so it is replaced and its address becomes the return address. HLT itself is never replaced by the interrupt that wakes it, or the handler would return to HLT and sleep forever.

## The page guard

A program must not read or write the memory of the kernel or of another program. The **mode** flag M says who is running:

| M | Mode | May use |
|---|---|---|
| − | kernel | everything; no page is checked |
| 0 | trusted program | every instruction; loads and stores are checked |
| + | ordinary program | not HLT, RETI, EI, DI, MTS, IN, OUT (trap −3); loads and stores are checked |

Memory is cut into **pages of 729 trytes** (3⁶). The upper twelve trits of an address (trits 6 to 17) are the page number. The guard has **27 entries**; an entry holds a 10-trit tag and a right: + read and write, 0 read only, − empty. The entries are nine **sets** of three.

How an access is checked:

1. The lowest two trits of the page number pick a set. That is one entry in each of three groups, so a page has three places where it may stand.
2. The upper ten trits of the page number are compared with the tags of all three entries at once, trit by trit (the gate `SAME`).
3. An entry allows the access if it is in use, the tags are equal and the right is enough (a store needs +, a load needs 0 or +). One of the three is enough.

This runs *while* the data cache looks up the data, so a permitted access costs **no extra cycle**.

If an access is refused, the processor traps (−4: no entry; −5: store to a read-only page). The refused instruction changes no register, not even the pointer of a PUSH or POP, and EPC points to the instruction itself so that RETI tries again. The kernel decides: if the page is the program's own, it writes an entry with `MTS CAUSE, r` (r = 729 × page + right) and returns; if not, it ends the program. This is exactly what a virtual memory system does, with 570 gates and 634 flip-flops (more than half of them hold the frames of virtual memory, below).

Which of the three places does a new entry take? One more flip-flop, `next`, says which group has its turn. Every new entry moves it on: − to 0 to + to −. Here one trit fits exactly: three groups, three levels. (Until 2026-12-26 a page had only one place, chosen by three trits. Part 6, chapter 9 shows what the change brought.)

The guard checks loads and stores, not instruction fetches, not port instructions, and only when GUARD (CFG trit 5) is on. A word on the last tryte of a page needs two pages, and the guard is asked for one after the other, which costs one cycle on the bus. The security argument and its limits are in Part 6, chapter 9.

**One more job: virtual memory.** With CFG trit 6, **MAP**, on, the guard keeps a frame number beside every entry and replaces the page number of an address by it. A program then sees the addresses it likes, and the kernel decides where in real memory they are. Then instruction fetches are checked, too (trap −6), and an instruction that stands across the end of a page may need two entries. The price is time: a mapped program runs one instruction at a time, so a loop over a table, with nearly everything in the caches, takes 6.83 cycles an instruction instead of 1.82. Part 5, chapter 4, and the sample `PAGES.ASM` (Part 3, bare machine) show it at work.

> **And in binary?** Every processor that can run a modern operating system has this, with a table that lives in memory and a small cache of it (the TLB), and it costs no cycle there because the lookup runs beside the cache. The T18 does it in a simpler and slower way, because its crystal leaves no room: 189.1<!--=board.ns--> ns of the 200 are already used.

## Exercises

1. In what order do `MOV A,1`, `ADD B,A` and `ST [X],B` use the Writeback stage? What does forwarding do for the ADD?
2. Which program has a load-use stall: (a) `LD A,[X]` then `ADD B,1`; (b) `LD A,[X]` then `ADD B,A`? Why?
3. Counters of the predictor are chosen by the low three trits of the jump's address. Why is that a *guess* and not a promise? How many different jumps can share one counter in a 3⁶-sized program?
4. (College) 27 pages of 729 trytes can be known to the guard. How many trytes is that? What fraction of the 3¹⁸ address space?
5. (College) The `hazard` program takes 9, 16, 23, 30, 37 cycles for W = 0 to 4. By how much does each wait state add? Is the cost per wait state the same as the number of memory accesses?
6. (College) A program uses pages 40, 49 and 58 in turn, then also page 67. All four have the same low two trits. What happens with three of them, and what with four?
7. (College) A program that runs `INT 5` and returns with `RETI` shows EPC = 1007 and CAUSE = 5. Why is EPC the next instruction here, but the instruction itself for vector −2?

## Answers

1. All three use Writeback in program order, one cycle apart. For `ADD B,A` forwarding takes A from the Memory or Writeback stage instead of waiting for the register file; the ST takes B the same way.
2. (b) has it: ADD B,A needs A at once, but the load only gets the value in Memory. In (a) the ADD does not use A.
3. Two jumps whose addresses agree in the lowest three trits share a counter, and the counter then holds a mixture of their histories. A wrong guess only costs time, never a wrong result. Of any 729 consecutive addresses, 27 map to each counter.
4. 27 × 729 = 19,683 trytes (3⁹). The address space has 3¹⁸ = 387,420,489 trytes. The ratio is 3⁻⁹, about 0.005 %.
5. 7 cycles per wait state (16 − 9, 23 − 16, and so on). The row "memory stall cycles" grows by 1, 2, 2, 2 and counts only the cycles in which the Memory stage waited; the rest of the 7 are cycles lost by the fetches of code. The tables do not say how many bus accesses the program makes, so this chapter does not claim a number.
6. Three of them have room side by side: after three refusals the program runs without any more. With four in turn, and no other page in between, each new entry takes the place of the page that is needed next, so every access is refused once and then succeeds. It is slow, but still right.
7. After `INT` the work is done and the handler returns to the *next* instruction. For −2 the instruction failed and may be retried (e.g. after a repair), so EPC is the instruction itself.
