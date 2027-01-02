# 9. The instructions that decide, remember and talk

**Level:** School (12 to 17) to College.
**You need:** chapter 8 and chapter 7 (traps, modes).
**You will have:** every jump, call, load, store, port and system instruction explained, with its flags, its cycles and a real run.

## Jumps and calls

A jump changes the PC. A **relative** jump counts from the *next* instruction, so `JMP there` has the same code wherever the program is loaded.

| Instruction | What it does | Flags | Cycles in Execute, then extra |
|---|---|---|---|
| `JMP target` | PC = target; `JMP` alone means condition AL (always) | none | 1; taken: see below |
| `Jcc target` (`JLT`, `JEQ`, `JGT`, `JGE`, `JNE`, `JLE`, `JCS`, `JCC`) | jump only if the condition holds | none | 1 |
| `JMP [reg]` | the target is in a register | none | 1; taken: 2 empty slots |
| `CALL target` | push the next PC on the stack (at SP), then jump | none | 1 |
| `RET` and `RETcc` | pop PC from the stack, if the condition holds | none | 1; taken: 3 empty slots |
| `DJNZ rd, target` | rd = rd − 1; if rd ≠ 0 jump | none | 1 |
| `BR3 less, more` | **three-way**: S = − goes to the first target, S = + to the second, S = 0 falls through | none | 1; taken: 2 empty slots |

The conditions are the nine of chapter 8. A `CALL` that is not taken does not touch the stack. `DJNZ` makes loops with a counter in one instruction. `BR3` is the instruction that only a three-valued machine has: after a `CMP`, one instruction chooses among *less*, *equal* and *more*.

The costs of a taken jump come from the pipeline (chapter 7): 1 empty slot if the predictor guessed right, 2 if it guessed wrong, 2 for a jump to a register, 3 for RET.

**A real run** (program in the scratch of this chapter: a loop adds 3 + 2 + 1, compares with 10, branches three ways, calls a function, uses the stack):

```
_start:  MOV A, 3
         MOV B, 0
again:   ADD B, A
         DJNZ A, again
         MOV C, 10
         CMP B, C
         BR3 less, more
         MOV D, 0
         JMP done
less:    MOV D, -1
         JMP done
more:    MOV D, 1
done:    CALL twice
         PUSH B
         POP E
         ...
twice:   ADD B, B
         RET
```

```
    1004  again         ADD B, A                 B 0 to 3, S 0 to +
    1005  again+1       DJNZ A, again            A 3 to 2
    1004  again         ADD B, A                 B 3 to 5
    1005  again+1       DJNZ A, again            A 2 to 1
    1004  again         ADD B, A                 B 5 to 6
    1005  again+1       DJNZ A, again            A 1 to 0
    1007  again+3       MOV C, 10                C 0 to 10
    1009  again+5       CMP B, C                 S + to -
    1010  again+6       BR3 less, more
    1017  less          MOV D, -1                D 0 to -1
    1019  less+2        JMP done
    1023  done          CALL twice               SP 1000 to 998, [998] = 1025
    1041  twice         ADD B, B                 B 6 to 12, S - to +
    1042  twice+1       RET                      SP 998 to 1000
```

Read it: `DJNZ` counts A down 3, 2, 1, 0 and stops jumping when A reaches 0. `CMP B, C` compares 6 with 10, S becomes −, so `BR3` goes to `less` (the first target; the `MOV D, 0` line is skipped). `CALL twice` pushes the return address 1025 onto the stack (SP goes down by 2 to 998 and [998] holds 1025) and `RET` takes it back. A stack word takes 2 trytes, hence the step of 2.

## Memory: loads and stores

Memory is addressed in **trytes**. A word is two trytes (18 trits); the load and store instructions come in a *word* kind and a *tryte* kind (`T`).

| Instruction | What it does | Cycles |
|---|---|---|
| `LD rd, [rs+imm]` | rd = word at the address | 1, plus a stall if the next instruction uses rd (load-use), plus cache miss |
| `ST [rs+imm], rd` | the word at the address = rd | 1 |
| `LDT`, `STT` | the same for one tryte; `LDT` clears the upper 9 trits | as above |
| `LD rd, [imm18]`, `ST [imm18], rd`, `LDT`/`STT` with an absolute address | form L only, no base register | as above |
| `LD rd, [rs]+` / `ST [rs]+, rd` | use the address in rs, **then** add 2 to rs (step 1 for tryte kinds) | as above |
| `LD rd, -[rs]` / `ST -[rs], rd` | subtract 2 from rs **first**, then use it | as above |
| `PUSH rd` | `ST -[SP], rd` | 1 |
| `POP rd` | `LD rd, [SP]+` | as LD |
| `SWP rd, [rs+imm]` | the word at the address and rd change places, in one step that no interrupt and no other chip on the bus can split. Locks are made of it (Part 5, threads and locks) | 2 × (1 + W): two bus accesses |

None of these change the flags. The variants with `+` and `-` make a **stack** or a **queue** in one instruction: PUSH and POP are just the minus-before and plus-after forms with SP as the base. The base register is written back through the second write port of the register file (chapter 5), in the same cycle.

**A real run:**

```
    1027  done+4        MOV X, 2000              X 0 to 2000
    1029  done+6        ST [X], B                [2000] = 12
    1030  done+7        LD Y, [X]                Y 0 to 12
    1031  done+8        STT [X+2], C             [2002] = 10
    1033  done+10       LDT D, [X+2]             D -1 to 10
    1035  done+12       MOV A, 7                 A 0 to 7
    1037  done+14       ST [X]+, A               X 2000 to 2002, [2000] = 7
    1038  done+15       ST [X]+, B               X 2002 to 2004, [2002] = 12
    1039  done+16       LD C, -[X]               C 10 to 12, X 2004 to 2002
```

`ST [X]+, A` writes 7 to address 2000 and then X becomes 2002; `ST [X]+, B` writes 12 to 2002 and X becomes 2004; `LD C, -[X]` first lowers X to 2002 and then reads 12. That is a stack that grows upward: store with post-increment, load with pre-decrement.

`SWP` on the machine: with 1 in the word at 3004 and 5 in A, `SWP A, [X+4]` printed `A 5 to 1, [3004] = 5`.

The memory chapter 7 covers the cost of cache misses and wait states; chapter 10 shows the bus cycle on the wires. The **page guard** checks every load and store when the program is not the kernel.

## Ports: IN and OUT

Devices are not in memory. They have **ports**, reached with `IN` and `OUT`. Port numbers are 9k + r, where k is the device and r from −4 to +4 selects one of its nine registers (the full table is in chapter 10 and [board.md](../../hardware/board.md)).

| Instruction | What it does | Cycles |
|---|---|---|
| `IN rd, port` / `IN rd, [rs]` | rd = the port's value (constant port, or the number in a register) | 1 + the bus access |
| `OUT port, rd` / `OUT [rs], rd` | port = rd | 1 + the bus access |

An ordinary program may not use them (trap −3): only the kernel and trusted programs talk to devices. Ports are never cached: reading the keyboard twice gives two different answers.

A real run:

```
    1000  _start        MOV A, 5
    1002  _start+2      OUT 99, A                port 99 = 5
    1004  _start+4      MOV B, 9
    1006  _start+6      OUT 19, B                port 19 = 9
    1008  _start+8      IN C, 19                 C 0 to 9
    1010  _start+10     MOV D, 19                D 0 to 19
    1012  _start+12     IN E, [D]                E 0 to 9
```

Port 99 is the DEBUG port (the trace shows what is written there). Port 19 is the timer's RELOAD register (k = 2 is the timer, 9 × 2 + 1 = 19); writing 9 and reading it back gives 9. `IN E, [D]` reads the same port by number from a register.

## System instructions

| Instruction | What it does | Flags | Allowed in mode |
|---|---|---|---|
| `NOP` | nothing | none | all |
| `HLT` | sleep until an enabled interrupt arrives, then go on with the next instruction | none | − and 0 |
| `INT n` | trap to vector n (1 to 40); EPC is the next instruction | I off | all |
| `RETI` | PC = EPC, FLAGS = EFL (the mode too) | all four restored | − and 0 |
| `EI`, `DI` | interrupts on or off (flag I) | I | − and 0 |
| `MFS rd, name` | rd = a special register | none | all |
| `MTS name, rs` | a special register = rs | FLAGS if written | − and 0 |

The **special registers** are reached by name:

| Name | Index | Meaning |
|---|---|---|
| FLAGS | 0 | S, C, I, M (four trits) |
| EPC | 1 | return address of the last trap |
| EFL | 2 | FLAGS at the last trap |
| IVEC | 3 | base of the trap vector table; the low 6 trits are forced to 0 |
| CFG | 4 | the seven feature switches of chapter 7; writing + to trit 8 empties both caches |
| CYC, FRAME | −1 | read: the cycle counter. Written, it is FRAME: the frame that the next entry of the page guard takes (virtual memory, chapter 7) |
| CAUSE | −2 | read: the last trap's number and the page of the last refused access; written: enters a page in the guard |
| SCR0, SCR1 | −3, −4 | scratch for the kernel |

The real run of chapter 7 (`INT 5` with IVEC set by `MTS`) used `MTS IVEC`, `MFS B, IVEC` (got 2916), `MFS C, CYC` (got 13: the number of clock cycles since the start) and read CAUSE = 5 and EPC = 1007 afterwards.

After a reset the machine is in mode − (kernel): a program started without an operating system can use every instruction. Under the operating system it cannot.

## Cycles, the whole picture

A table of what it costs (from [instruction-set.md](../../hardware/instruction-set.md), measured on the gate-level board):

| Event | Cost |
|---|---|
| jump guessed taken, taken | 1 empty slot |
| jump guessed taken, not taken | 2 empty slots |
| `JMP [reg]`, `CALL [reg]` taken | 2 empty slots |
| `BR3` taken | 2 empty slots |
| `RET` | 3 empty slots |
| load-use | 1 stall cycle |
| MUL, MULH, DIV, MOD, MULW, DIVM | 20 cycles in Execute |
| division by zero | trap entered in the second Execute cycle |
| a store or a call uses the bus; the next fetch waits | 1 empty slot, when the fetch needs the bus |
| no pipeline at all (CFG 0) | 5 cycles per instruction |

## Exercises

1. Write a loop with DJNZ that adds 1 to A, five times, starting at A = 0. How many instructions run?
2. After `CMP B, C` with B = 6 and C = 10 which target does `BR3 less, more` take, and why? What if B = 10?
3. `PUSH A` then `PUSH B` then `POP C`. Which value does C get? Where does SP stand after the three instructions, if it started at 1000?
4. (College) Why is a *relative* jump counted from the next instruction? (Hint: what does Fetch already know for every instruction?)
5. (College) `ST [X]+, A` and `ST [X+0], A` followed by `ADD X, 2` do the same. Why is the first better in a pipeline? (Count Execute cycles and write ports.)
6. (College) An ordinary program does `OUT 99, A`. Which vector does the processor take, and what does EPC point to? What does the kernel do?

## Answers

1. For example:
   ```
         MOV A, 0
         MOV B, 5
   loop: ADD A, 1
         DJNZ B, loop
   ```
   That is 2 + 5 × 2 = 12 instructions, and A = 5 at the end. (DJNZ counts B down from 5 to 0.)
2. S is − (6 − 10 < 0), so the branch goes to `less`, the first target. With B = 10, S = 0: BR3 falls through to the next instruction.
3. C gets B's value (last in, first out). The first PUSH lowers SP to 998, the second to 996, the POP raises it to 998.
4. Fetch has already computed PC + 2 + form for every instruction (the length is known from the form trit), and that value travels down the pipeline as NEXT. The branch circuit (its own adder, `u1/core/execute/branch`) adds the constant to it.
5. The first form is one instruction and one Execute cycle; the address update is done by the second write port in Writeback. The second needs two instructions and two Execute cycles.
6. Vector −3 (an instruction an ordinary program may not use); EPC points to the OUT itself. The kernel either does the port access for the program if it is harmless, or ends the program.
