# 14. One job on six levels

**Level:** College, Advanced for the exercises.
**You need:** C; chapter 7 of this part (what an instruction costs, and what a load makes the next one wait for); for the last level, [the binary coprocessor](../../hardware/binary-chip.md).
**You will have:** one job in six versions, from the textbook down to the gates, each measured; a formula that says when a preparation pays; and a way to tell whether the next step down is worth it.

## The simple idea

There are four ways to make a program faster. Keep the data in another **form**. Use another **method**. Say the same thing more **tightly**, by yourself or through a better compiler. Or build a **circuit** for it. They are listed from cheap to expensive, and it is a good habit to try them in this order.

This chapter takes one job through all four. The job is CRC-32, the checksum in every ZIP and PNG file, over 2,000 bytes. You need to know only this much about it: there is a sum of 32 bits, and for each bit of the data it moves down by one place. If a 1 falls out, some fixed bits of the sum turn round.

The programs are [`crc.c`](../../courses/optimization/code/crc.c) and [`crcfast.asm`](../../courses/optimization/code/crcfast.asm). Run them yourself:

```text
tern cc crc.c crcfast.asm -o CRC.EXE
```

## The measurement

Clock cycles for each byte, on the TERN-1 at 5 MHz. All versions give the same sum, `ff1135cc`.

| | Version | Cycles | Faster than the one before | What changed |
|---|---|---|---|---|
| 1 | as in the textbook | 3,717.5 | | |
| 2 | one bit in each trit | 210.5 | 17.7 times | the form |
| 3 | a table | 31.2 | 6.7 times | the method |
| 4 | the same, tidied | 29.2 | 1.07 times | the wording |
| 5 | in assembly | 28.3 | 1.03 times | the wording |
| 6 | with the chip | 15.1 | 1.9 times | the hardware |

Together 246 times. The 2,000 bytes took a second and a half; now they take 6 milliseconds.

Look at the factors before you read on. The two cheap steps at the top brought 119 times. Assembly, which many people try first, brought 3 %.

## Step 1 to 2: the form

The textbook keeps the sum as two numbers of 16 bits. On a ternary machine a bit in the middle of such a number is hard to reach: moving a number down by one *binary* place is a division by 2, and an exclusive or has to take both numbers apart.

Version 2 stores one bit in each trit, as 0 or 1. That wastes a third of the memory, and now both steps are cheap:

- **Down by one place** is a shift, one instruction.
- **Exclusive or** is two instructions. `XOR` adds trit by trit and drops the carry, so 1 and 1 give 2, which is written -1. An `OR` with 0 takes the larger one of each trit and 0, and the -1 becomes 0.

The algorithm did not change at all. *If an operation is expensive, ask whether it is the operation or the way you write the number.*

## Step 2 to 3: the method

What eight steps do depends only on the eight bits that fall out. There are 256 possibilities. So work them all out before, and do eight steps with one look into a table.

A table is not free. Let F be the cost of making it and c the cost for each byte afterwards. Then n bytes cost

  **T(n) = F + c · n**

Here F is 55,085 cycles and c is 31.2; without a table F is 0 and c is 210.5. The table wins when 55,085 + 31.2 · n < 210.5 · n, that is from

  n > 55,085 / (210.5 − 31.2) ≈ **307 bytes**

on. For a checksum over 20 bytes it would be a mistake. The formula works for every preparation: sorting before searching, opening a file with a buffer, compiling before running.

## Step 3 to 5: the wording

Version 4 uses pointers in place of indexes and does two bytes in a round. Version 5 is written in assembly: nothing waits for a load that could have been filled, and both halves of the sum stay in registers.

It gains 3 %. The reason is not poor assembly. The loop has 24 instructions and takes 28.3 cycles. Even with no wait at all it could not take less than 24. All of them are needed, so no rearranging will help.

And there is a small defeat in it. `tern cc -O2` needs 27.2 cycles for version 4. The compiler beat me, because its loop counts only once for two bytes, and mine for each one.

With a weaker compiler the verdict is another one. `CC`, the compiler inside TernDOS, makes 58.2 cycles out of version 4. There the assembly is twice as fast. *How much assembly is worth depends on what you compare it with.*

## Step 5 to 6: the hardware

Twenty-four instructions, and each does one small thing: fetch, decode, move some trits. The circuit does not fetch anything. It has four steps of the checksum in a row, 13 gates each, and works four bits into the sum in one cycle. Two bytes take it 12 cycles in all, **6 for each byte**.

So why 15.1? Because somebody has to bring the bytes. The kernel takes two from memory, looks whether they are bytes at all, and writes them to a port. While the chip works, the processor already looks at the next two, but it is the slower of the two now.

There is also a part that is paid only once for each request: the call, the trap, the start and the result, about 1,000 cycles. For 2,000 bytes it hardly shows. For 20 bytes the chip needs 65.7 cycles each and the program 42.0; for 200 bytes it is 19.5 against 28.6. The formula T(n) = F + c · n again.

Split any helper into the way and the work:

| | The way | The work |
|---|---|---|
| CRC-32, for each byte | 9.1 | 6 |
| one addition of 32 bits with the chip | 269 | 2 |
| the same addition in the program | 0 | 41 |

In the last two rows the chip is twenty times as fast and loses badly: 271 cycles against 41. **A helper is worth the way only if the work is longer than the way.** The same is true for a system call, a graphics card and a letter to an office.

## Was it worth it?

The chip has 1,662 gates and 128 flip-flops, 6 % of the transistors of the board. The shortest possible clock period went from 187.6 to 189.1 ns. Everybody pays that, also those who never make a checksum.

What a part brings to the whole is [Amdahl's law](07-pipeline-performance-model.md): if a part takes the share p of the time and becomes s times as fast, the whole becomes

  1 / ((1 − p) + p / s)

times as fast. Here are four ideas that were measured for this machine and **not** built:

| Idea | What it would bring | Why not |
|---|---|---|
| Divisions of small numbers in 11 cycles, not 20 | 0 to 1.4 % | dividing and multiplying is under 1 % of most programs: p is too small |
| A circuit for SHA-256, a longer checksum | 400 cycles for a block, not 33,000 | 18 % of the board for one command: the price is too high |
| The chip for every calculation with 32 bits | nothing, or a loss | the way is longer than the work |
| Another rule for filling the instruction cache | 1 to 13 % | only 20 flip-flops, but nearly every cycle count in this book would be wrong: a price is not always in gates |

The last one was the hardest to turn down.

> **And in binary?** Exactly the same story. A PC does CRC-32 with a table, too, and newer processors have an instruction for it. There the way is short, because the circuit sits inside the processor and reads its registers. Here it is a chip on the bus, and the way costs more than the work.

## The order

1. Measure. Which part takes the time, and what is its p?
2. Is the work needed at all?
3. Another form of the data?
4. Another method?
5. What does the compiler do by itself, and what with `-O2`?
6. Assembly, for a loop that is short and runs often.
7. Hardware, if the work is long, the way is short, and many will use it.

The whole path, with labs, is the course [Making programs fast](../../courses/optimization/README.md).

## Exercises

1. (College) `CC` needs 348.6 cycles for a byte with version 2 and 59.7 with version 3, and 94,211 for the table. From how many bytes on does the table pay there?
2. (College) Would a chip that is infinitely fast, with the same way, be much better than U27? Calculate the cycles for each byte, if the 9.1 cycles of the way stay.
3. (Advanced) In the command `HASH`, SHA-256 takes 76 % of the time. How much faster would `HASH` become with a circuit that needs 400 cycles for a block, where the program needs 33,000?
4. (Advanced) A program spends 1 % of its time in divisions of 20 cycles. They become 11 cycles long. What does the whole program gain?
5. (Advanced) Version 6 takes 1,314 cycles for 20 bytes and 3,900 for 200; version 5 takes 840 and 5,726. Find F and c for both, and the length from which on the chip wins.
6. (Advanced) The chip needs 2 cycles for an addition, and the way is 269. How many additions, one after the other in the chip and with one way for all of them, are needed before it beats 41 cycles for each in the program?

## Answers

1. 94,211 / (348.6 − 59.7) = 326.1, so from 327 bytes on. Nearly the same as with the better compiler: it makes both sides faster.
2. 9.1 instead of 15.1 cycles for each byte, 1.7 times as fast. The chip would not be worth improving; the way would.
3. s = 33,000 / 400 = 82.5. 1 / (0.24 + 0.76 / 82.5) = 1 / 0.2492 = 4.0 times as fast. With an infinitely fast circuit it would be 4.2. The gain is real, and so are the 18 % of the board.
4. s = 20 / 11 = 1.82. 1 / (0.99 + 0.01 / 1.82) = 1.0045: less than half a percent.
5. Chip: c = (3,900 − 1,314) / 180 = 14.4 and F = 1,314 − 20 · 14.4 = 1,027. Program: c = (5,726 − 840) / 180 = 27.1 and F = 840 − 20 · 27.1 = 297. The chip wins when 1,027 + 14.4 · n < 297 + 27.1 · n, that is from 58 bytes on.
6. 269 + 2 · n < 41 · n gives n > 6.9: seven additions. This is why graphics cards and the vector instructions of a PC take their numbers by the dozen: one way, much work.
