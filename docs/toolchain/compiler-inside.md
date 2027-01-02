# How the compiler works

This page follows **one function** through the Tern C compiler, phase by phase, with the real intermediate results, and then lists every optimisation with a before and after pair produced by the compiler. The language is described on [tern-c.md](tern-c.md); the instructions that come out are on [instruction-set.md](instruction-set.md); how fast they run is on [optimising-by-hand.md](optimising-by-hand.md). The code is in `src/TernarySim.Toolchain/C`. The compiler that runs inside TernDOS (`os/bin/cc`) is a different program with the same input language; this page is about the host compiler (`tern cc`).

Contents: [Overview](#overview) · [The example](#the-example) · [Phase 1: tokens](#phase-1-tokens) · [Phase 2: the preprocessor](#phase-2-the-preprocessor) · [Phases 3 and 4: syntax tree](#phases-3-and-4-the-syntax-tree) · [Phase 5: the linear form](#phase-5-the-linear-form) · [Phase 6: optimisation](#phase-6-optimisation) · [Phases 7 to 11](#phases-7-to-11-from-the-linear-form-to-text) · [The result](#the-result) · [Every optimisation, before and after](#every-optimisation-before-and-after) · [From source to program](#from-source-to-program) · [How it is tested](#how-it-is-tested)

## Overview

```mermaid
flowchart TD
    C[C source] --> L1["1 Lexer: characters to tokens"]
    L1 --> L2["2 Preprocessor: directives and macros"]
    L2 --> L3["3 Parser: grammar, scopes"]
    L3 --> L4["4 ExpressionBuilder: types, conversions"]
    L4 --> AST[(typed syntax tree)]
    AST --> L5["5 Lowering: tree to linear form"]
    L5 --> IR[(IrFunction: blocks of instructions on virtual registers)]
    IR --> L6["6 Optimizer"]
    L6 --> L7["7 Legalizer: what the machine can do"]
    L7 --> L8["8 RegisterAllocator: A B C D E X Y"]
    L8 --> L9["9 CodeEmitter: T18 instructions, frame"]
    L9 --> L10["10 Peephole: small repairs"]
    L10 --> L11["11 AssemblyWriter: text with .func blocks"]
    L11 --> ASM[assembly text]
```

Phase 1 to 4 build a **typed syntax tree** (`Ast.cs`). Phases 5 to 9 work on the **linear form** (`Ir.cs`): each function is a list of **blocks**, a block is a list of **instructions** such as `r5 = Add r3 r4`, and a block ends with a jump, a branch or a return. A **virtual register** (`r5`) is a name for a value; there are as many as the function needs. Phase 8 maps them onto the seven real registers. Phase 9 writes real instructions, and phases 10 and 11 clean up and write text. The text is handed to the assembler ([assembler.md](assembler.md)).

`TernCompiler.Compile` runs the whole pipeline on a thread with a 64 MB stack, so that a deeply nested expression cannot overflow it. The optimiser is switched on or off as a whole: `Optimize` true is the default of `tern cc`, `-O0` is false. At `-O0`, local variables live on the stack, where a debugger or a student can watch them; with optimisation they get registers.

## The example

One function is used all the way through:

```c
int scale_sum(int *v, int n, int k)
{
    int total = 0;
    for (int i = 0; i < n; i++) {
        total += v[i] * 9 + k * 4;
    }
    return total;
}
```

It has a loop, an array access, two multiplications by constants and a value (`k * 4`) that does not change inside the loop, which gives the optimiser something to do in each of its steps. The dumps below were made by a throwaway program that calls the compiler's own classes, runs the phases one after the other and prints the result after each; its replay of the optimiser was checked to give exactly the code that `Optimizer.Run` gives.

## Phase 1: tokens

The lexer cuts the characters into tokens and drops comments. Keywords are not special in the lexer: `int` and `for` come out as identifiers, and the parser decides what they mean. The first 40 tokens (line number, kind, text):

```text
  1  Identifier int
  1  Identifier scale_sum
  1  Punctuator (
  1  Identifier int
  1  Punctuator *
  1  Identifier v
  1  Punctuator ,
  1  Identifier int
  1  Identifier n
  1  Punctuator ,
  1  Identifier int
  1  Identifier k
  1  Punctuator )
  2  Punctuator {
  3  Identifier int
  3  Identifier total
  3  Punctuator =
  3  Number     0   value 0
  3  Punctuator ;
  4  Identifier for
  4  Punctuator (
  4  Identifier int
  4  Identifier i
  4  Punctuator =
  4  Number     0   value 0
  4  Punctuator ;
  4  Identifier i
  4  Punctuator <
  4  Identifier n
  4  Punctuator ;
  4  Identifier i
  4  Punctuator ++
  4  Punctuator )
  4  Punctuator {
  5  Identifier total
  5  Punctuator +=
  5  Identifier v
  5  Punctuator [
  5  Identifier i
  5  Punctuator ]
...
```

## Phase 2: the preprocessor

The preprocessor works on tokens, not on text, so each file is read once. It handles `#define` (object and function macros, `#`, `##`, variadic), `#undef`, `#include` (up to 40 levels), the conditional directives, `#error`, `#warning`, `#pragma once`, and the predefined names. The example has no directives, so nothing changes. A macro call like `SQUARE(x)` is replaced by its body, with the arguments put in; the result goes on to the parser.

## Phases 3 and 4: the syntax tree

The parser is a recursive-descent parser over the tokens. It keeps the scopes, because C cannot be parsed without knowing which names are types. For every operator it recognises, it calls the **expression builder** (phase 4), which checks the types, inserts the conversions and builds a typed node. That is why the tree already shows `v[i]` as `*(v + i * 2)`: the builder multiplies the index by the size of the element, 2 trytes.

The tree of the loop (the part of the dump for the loop; the two declarations, `total = 0` and `i = 0`, have the same shape as the `NumberExpr` leaves at the top and are cut):

```text
      Condition:
        BinaryExpr Op=Lt Type=int
          Left:
            VariableExpr Symbol=i Type=int
          Right:
            VariableExpr Symbol=n Type=int
      Step:
        UpdateExpr Op=Add ConstantCount=True ReturnsOld=True Type=int
          Target:
            VariableExpr Symbol=i Type=int
          Value:
            NumberExpr Value=1 Type=int
      Body:
        BlockStmt
          Body:
            ExprStmt
              Expression:
                UpdateExpr Op=Add Type=int
                  Target:
                    VariableExpr Symbol=total Type=int
                  Value:
                    BinaryExpr Op=Add Type=int
                      Left:
                        BinaryExpr Op=Mul ConstantCount=True Type=int
                          Left:
                            DerefExpr Type=int
                              Pointer:
                                BinaryExpr Op=Add Type=int *
                                  Left:
                                    VariableExpr Symbol=v Type=int *
                                  Right:
                                    BinaryExpr Op=Mul ConstantCount=True Type=int
                                      Left:
                                        VariableExpr Symbol=i Type=int
                                      Right:
                                        NumberExpr Value=2 Type=int
                          Right:
                            NumberExpr Value=9 Type=int
                      Right:
                        BinaryExpr Op=Mul ConstantCount=True Type=int
                          Left:
                            VariableExpr Symbol=k Type=int
                          Right:
                            NumberExpr Value=4 Type=int
    ReturnStmt
      Value:
        VariableExpr Symbol=total Type=int
```

`LoopStmt` is the one node for `for`, `while` and `do`. `BinaryExpr Op=Lt Type=int` is the comparison `i < n`; a comparison has type `int` (0 or 1). `UpdateExpr` stands for `+=` and `++`; `ReturnsOld=True` says that the old value is the result (`i++`), which does not matter when nobody uses the result. `ConstantCount` marks operators whose second operand is a constant.

## Phase 5: the linear form

Lowering turns the tree into blocks of instructions on virtual registers. Control flow becomes blocks: `block 2` below is the loop test, `block 1` the body. In the dump, `r7 = Load slot0 size 2` loads the first argument from its place in the argument area; `Branch.LT r11 r8 -> 1 4 -1` jumps to block 1 if `r11 < r8`, else to block 4; `depth` is the loop nesting.

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r11 = Mov 0
    Jump -> 2 -1 -1
block 1 depth 1
    r16 = Mul r11 2
    r15 = Add r7 r16
    r14 = Load r15 0 size 2
    r13 = Mul r14 9
    r17 = Mul r9 4
    r12 = Add r13 r17
    r10 = Add r10 r12
    Jump -> 3 -1 -1
block 3 depth 1
    r11 = Add r11 1
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.LT r11 r8 -> 1 4 -1
block 4 depth 0
    Return r10
```

With optimisation, each local (`total`, `i`) is one virtual register (`r10`, `r11`); at `-O0` it would be a memory slot. `Mul r11 2` is the scaling of the index, `Mul r14 9` and `Mul r9 4` are the two constant multiplications.

## Phase 6: optimisation

`Optimizer.Run` applies a fixed sequence of passes. Each shows what it did to the example.

| Step | Pass | Job |
|---|---|---|
| 1 | `Flow.Clean` | Joins blocks that follow each other, removes unreachable blocks and empty jumps |
| 2 | `Improve` | Up to 5 rounds of `LocalOptimizer` and dead-code removal |
| 3 | `LoopOptimizer.Run` | Moves invariant work out of loops, turns indexes into pointers, counts down |
| 4 | `Flow.Clean`, `Improve` | Clean up after step 3 |
| 5 | `ReduceStrength` | Replaces multiplications and divisions by constants with shifts and adds |
| 6 | `CountLoops` | A loop counter that only counts becomes a down-counter |
| 7 | `Flow.Clean`, `Improve` | |
| 8 | `FormSteps` | Joins a load or store with the pointer step after it |
| 9 | `CountDown` | `i--` and the test become one `CountDown` that maps to `DJNZ` |
| 10 | `Flow.Clean` | |
| 11 | `HoistConstants` | Constants that a loop stores or passes on are loaded once before it |

### `Flow.Clean`

Block 3 held only `r11 = Add r11 1` and a jump to block 2. It is merged into block 1:

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r11 = Mov 0
    Jump -> 2 -1 -1
block 1 depth 1
    r16 = Mul r11 2
    r15 = Add r7 r16
    r14 = Load r15 0 size 2
    r13 = Mul r14 9
    r17 = Mul r9 4
    r12 = Add r13 r17
    r10 = Add r10 r12
    r11 = Add r11 1
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.LT r11 r8 -> 1 4 -1
block 4 depth 0
    Return r10
```

### `Improve`, round 1

`LocalOptimizer` does constant folding, copy propagation, common subexpression elimination, merging address arithmetic into loads, joining a compare with its branch, deciding branches whose outcome is known, and threading jumps. It works within a block, with "facts" about what each register holds. Here it finds nothing: `Improve #1` is identical to the code above (the dump of it is not repeated). The rules are shown with their own examples in the [catalogue](#every-optimisation-before-and-after).

### `LoopOptimizer.Run`

Every loop is looked at several times, and each look needs to know which registers are still wanted at the end of its blocks. `Flow.LiveOut` follows each register by itself from its readers back to its writers, and gives the answer only for the blocks asked about, so 1,500 loops in one function take seconds.

Three things happen at once:

- `r17 = Mul r9 4` (`k * 4`) moved to block 0: it does not change in the loop.
- The index `r11` that is multiplied by 2 and added to `v` becomes a **pointer** `r18` that starts at `v` and moves on by 2 each round.
- The index that is only compared with `n` becomes a counter `r21` that starts at `n` and runs **down**. The test is now `r21 > 0`, which is cheaper than comparing two registers.

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r11 = Mov 0
    r17 = Mul r9 4
    r19 = Mul r11 2
    r20 = Add r19 r7
    r18 = Add r20 0
    r21 = Mov r8
    Jump -> 2 -1 -1
block 1 depth 1
    r14 = Load r18 0 size 2
    r13 = Mul r14 9
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = Add r21 -1
    r18 = Add r18 2
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.GT r21 0 -> 1 4 -1
block 4 depth 0
    Return r10
```

The second `Improve` then removes what the loop optimiser left behind: the multiplication of the old index, the `Add r20 0`.

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r17 = Mul r9 4
    r18 = Mov r7
    r21 = Mov r8
    Jump -> 2 -1 -1
block 1 depth 1
    r14 = Load r18 0 size 2
    r13 = Mul r14 9
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = Add r21 -1
    r18 = Add r18 2
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.GT r21 0 -> 1 4 -1
block 4 depth 0
    Return r10
```

### `ReduceStrength`

`Mul r9 4` and `Mul r14 9` are multiplications by constants, which take 19 extra cycles on the T18 ([optimising-by-hand.md](optimising-by-hand.md)). A shift left by `n` trits multiplies by 3ⁿ, so 9 is `Shl 2`, and 4 is 3 + 1: `Shl 1` and an `Add` of the original. The pass writes a constant in balanced ternary and works from the highest trit down; it handles constants with at most three trits that are not 0.

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r22 = Shl r9 1
    r23 = Add r22 r9
    r17 = Mov r23
    r18 = Mov r7
    r21 = Mov r8
    Jump -> 2 -1 -1
block 1 depth 1
    r14 = Load r18 0 size 2
    r13 = Shl r14 2
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = Add r21 -1
    r18 = Add r18 2
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.GT r21 0 -> 1 4 -1
block 4 depth 0
    Return r10
```

### `CountLoops`, `FormSteps`, `CountDown`

`CountLoops` has nothing to do here (the loop counter was already turned into a down-counter by the loop optimiser). `FormSteps` joins `Load r18` and the pointer step `r18 += 2` into one `LoadStep`, which becomes the instruction `LD E, [C]+`:

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r22 = Shl r9 1
    r23 = Add r22 r9
    r17 = Mov r23
    r18 = Mov r7
    r21 = Mov r8
    Jump -> 2 -1 -1
block 1 depth 1
    r14 = LoadStep r18 size 2
    r13 = Shl r14 2
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = Add r21 -1
    Jump -> 2 -1 -1
block 2 depth 1
    Branch.GT r21 0 -> 1 4 -1
block 4 depth 0
    Return r10
```

`CountDown` joins the decrement `r21 += -1` and the test into one `CountDown`, which becomes `DJNZ`:

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r22 = Shl r9 1
    r23 = Add r22 r9
    r17 = Mov r23
    r18 = Mov r7
    r21 = Mov r8
    Jump -> 2 -1 -1
block 1 depth 1
    r14 = LoadStep r18 size 2
    r13 = Shl r14 2
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = CountDown r21 -> 1 4 -1
block 2 depth 1
    Branch.GT r21 0 -> 1 4 -1
block 4 depth 0
    Return r10
```

### `Flow.Clean` again, and `HoistConstants`

The last two steps show how the entry to the loop changed. The old test block (block 2) is now entered only from block 0, because the loop body ends with its own test, `CountDown`; `Flow.Clean` merges it into block 0. The test `Branch.GT r21 0` therefore sits **before** the loop and works as a guard: the body runs only when `n` is above 0. Without the guard, `DJNZ` would count down from 0 through the negative numbers. `HoistConstants` moves constants that a loop stores or passes on out of it; there is nothing of that kind here.

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r22 = Shl r9 1
    r23 = Add r22 r9
    r17 = Mov r23
    r18 = Mov r7
    r21 = Mov r8
    Branch.GT r21 0 -> 1 4 -1
block 1 depth 1
    r14 = LoadStep r18 size 2
    r13 = Shl r14 2
    r12 = Add r13 r17
    r10 = Add r10 r12
    r21 = CountDown r21 -> 1 4 -1
block 4 depth 0
    Return r10
```

## Phases 7 to 11: from the linear form to text

**Phase 7, the legalizer**, bends the linear form to what the machine can do. A T18 arithmetic instruction overwrites its first operand (`rd = rd op rs`), so `r23 = Add r22 r9` needs a `Mov` first; stores need their value in a register; calls use fixed registers. Compare `r23 = Add r22 r9` above with the result:

```text
scale_sum
block 0 depth 0
    r7 = Load slot0 size 2
    r8 = Load slot1 size 2
    r9 = Load slot2 size 2
    r10 = Mov 0
    r22 = Shl r9 1
    r23 = Mov r22
    r23 = Add r23 r9
    r17 = Mov r23
    r18 = Mov r7
    r21 = Mov r8
    Branch.GT r21 0 -> 1 4 -1
block 1 depth 1
    r14 = LoadStep r18 size 2
    r13 = Shl r14 2
    r12 = Mov r13
    r12 = Add r12 r17
    r10 = Add r10 r12
    r21 = CountDown r21 -> 1 4 -1
block 4 depth 0
    r0 = Mov r10
    Return r0
```

**Phase 8, the register allocator**, gives every virtual register one of the seven registers A, B, C, D, E, X, Y. Two values that are needed at the same time **interfere** and must have different registers; this is graph colouring with the iterated coalescing method of George and Appel, which removes copies (`Mov`) by giving both sides one register wherever that is safe. Values that find no register are **spilled** to the stack. `X` and `Y` must be saved if used, because a C function has to give them back; the header says `saves X=False Y=False`, because this function got by with five registers.

```text
scale_sum
block 0 depth 0
    r2 = Load slot0 size 2
    r1 = Load slot1 size 2
    r4 = Load slot2 size 2
    r0 = Mov 0
    r3 = Shl r4 1
    r3 = Add r3 r4
    Branch.GT r1 0 -> 1 4 -1
block 1 depth 1
    r4 = LoadStep r2 size 2
    r4 = Shl r4 2
    r4 = Add r4 r3
    r0 = Add r0 r4
    r1 = CountDown r1 -> 1 4 -1
block 4 depth 0
    Return r0
```

Compare with the legalized code: all the `Mov` instructions but `r0 = Mov 0` are gone, because the allocator gave both sides of a copy the same register where that is safe. One register (`r4`) holds `k` at first and, inside the loop, the element that is read in each round; `k` is no longer needed once `k * 4` has been put into `r3`.

**Phase 9, the code emitter**, writes T18 instructions. A function that needs no stack storage needs no frame: arguments are read straight from the stack with `[SP+2]`, `[SP+4]`, `[SP+6]`. At `-O0` it writes the standard frame: `PUSH FP`, `MOV FP, SP`, `SUB SP, SP, n` ... `MOV SP, FP`, `POP FP`, `RET`. With more than 720 trytes of local variables a `ST [FP-720k], FP` for every further 720 follows, so that a stack that is too small is noticed at the page below it and not behind that. A `Branch` becomes `CMP` or `TST` and a conditional jump; a `CountDown` becomes `DJNZ`.

**Phase 10, the peephole optimiser**, repairs what only shows when real instructions stand next to each other. It runs up to 10 rounds. Its rules, as the comments in `Peephole.cs` give them: follow jumps that only lead to other jumps; turn a conditional jump over an unconditional jump or `RET` around and drop one of the two; remove a `TST r` when the flags already describe `r`; fold the address of an array in the frame into the instruction (`ADD C, FP, -16` / `ADD A, C` / `LD A, [A]` becomes `ADD A, FP` / `LD A, [A-16]`); and do not load a word of the stack frame a second time while a register still holds it. In the example it turns the jump to a `RET` into a conditional return:

```text
.L0:
        LD    C, [SP+2]
        LD    B, [SP+4]
        LD    E, [SP+6]
        MOV   A, 0
        SHL   D, E, 1
        ADD   D, E
        TST   B
        JLE   .L4
.L1:
        LD    E, [C]+
        SHL   E, E, 2
        ADD   E, D
        ADD   A, E
        DJNZ  B, .L1
.L4:
        RET
```

becomes

```text
        LD    C, [SP+2]
        LD    B, [SP+4]
        LD    E, [SP+6]
        MOV   A, 0
        SHL   D, E, 1
        ADD   D, E
        TST   B
        RETLE
.L1:
        LD    E, [C]+
        SHL   E, E, 2
        ADD   E, D
        ADD   A, E
        DJNZ  B, .L1
        RET
```

`JLE .L4` jumped to a `RET`; `RETLE` returns at once if the condition holds, and the label `.L4` and its jump are gone.

**Phase 11, the assembly writer**, wraps each function in `.func` and `.endfunc` so that the assembler can drop unused ones ([assembler.md](assembler.md#func-code-that-is-left-out-when-unused)), and adds `.line` marks for the debugger.

### Where is each variable?

The debugger shows local variables by name. After eleven phases that is a hard question: `i` may have become a register that counts down, a constant, or nothing. The compiler answers it in three steps:

1. **Marks.** Lowering hangs a mark on the instructions at every assignment: "here `i` gets the value of assignment 7". The optimiser may move, change or drop the instruction that makes the value; the mark stays where the source has the assignment. Marks never keep a value alive, so the code is the same with and without them.
2. **Tracking.** When the instructions are finished, `VariableTracker` follows them on all ways through the function and keeps, for every assignment, the registers and stack places that hold its value now. An instruction that overwrites a register ends that. Where two ways meet, only what both agree on stays.
3. **Notes.** Every change becomes a `.note`, and the assembler writes it into the [`.SYM` file](file-formats.md#records-for-variables).

The rule for all three: *when in doubt, the variable is nowhere*. A debugger that shows no value costs a minute; one that shows a wrong value costs an evening. `LocalVariableTests` checks it with random programs. Each is built twice. In the plain build (`-O0`) every variable is in memory, so that one is the witness. Both run side by side and stop after every statement, and whatever the optimised program says about a variable must be what the plain one has. `TERNARYSIM_FUZZ_LOCALS=20000,400` runs 400 programs from seed 20000 on in each part.

`CC.EXE` does the same in `os/bin/cc/notes.c`, in one pass. There a variable has one home as long as it exists, so there is less to follow. Of a function with more than 108 variables it leaves out the rest.

## The result

`tern cc -S` of the same function, with the optimiser on:

```asm
scale_sum:
        LD    C, [SP+2]
        LD    B, [SP+4]
        LD    E, [SP+6]
        MOV   A, 0
        SHL   D, E, 1
        ADD   D, E
        TST   B
        RETLE
.L1:
        LD    E, [C]+
        SHL   E, E, 2
        ADD   E, D
        ADD   A, E
        DJNZ  B, .L1
        RET
```

and at `-O0` (`-S -O0`):

```asm
scale_sum:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 4
        MOV   A, 0
        ST    [FP-2], A
        MOV   A, 0
        ST    [FP-4], A
.L2:
        LD    A, [FP-4]
        LD    B, [FP+6]
        CMP   A, B
        JGE   .L4
        LD    A, [FP+4]
        LD    B, [FP-4]
        MUL   B, B, 2
        ADD   A, B
        LD    A, [A]
        MUL   B, A, 9
        LD    A, [FP+8]
        MUL   A, A, 4
        ADD   B, A
        LD    A, [FP-2]
        ADD   A, B
        ST    [FP-2], A
        LD    A, [FP-4]
        ADD   A, A, 1
        ST    [FP-4], A
        JMP   .L2
.L4:
        LD    A, [FP-2]
        MOV   SP, FP
        POP   FP
        RET
```

Both programs give the same results. They were checked by building the function into a program with a `main` and running it on TernDOS:

```text
scale_sum(v, 4, 5) = 170
scale_sum(v, 0, 5) = 0
```

(Output of both builds; 9 · (1+2+3+4) + 4 · 5 · 4 = 170.) To compare the cost, a throwaway driver called the function with `n` = 100 and `k` = 5 on the machine model:

| Build | Instructions | Cycles, all features off (`CFG` 0) | Cycles, all features on (`CFG` 121) |
|---|---|---|---|
| `-O0` | 2,023 | 21,883 | 9,035 |
| optimised | 517 | 3,833 | 989 |

That is 3.9 times fewer instructions and 9.1 times fewer cycles on the full machine. The features (caches, pipeline, forwarding, prediction) are explained in [optimising-by-hand.md](optimising-by-hand.md).

## Every optimisation, before and after

Each pair below is real output of `tern cc -S -O0` (before) and `tern cc -S` (after) for a small function. Note that `-O0` is not "nothing": the front end already folds constants such as `(2 + 3) * 4`, and `-O0` already removes the code after `if (0)`.

### Constant folding and identities

`LocalOptimizer` calculates operations whose operands are constants, and applies identities such as `x * 1 = x`, `x + 0 = x`, `x - x = 0`, `x * 0 = 0`, `x & x = x`, and a double negation. It also makes `x - 5` and `x + -5` one form, so that they are recognised as the same, and it moves constants in sums to the end: `(i + 1) * 2` becomes `i * 2 + 2`, so the constant can move into an address.

```c
int fold(int x) { return (2 + 3) * 4 + x * 1 + 0; }
```

```asm
fold:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        MUL   A, A, 1
        ADD   A, A, 20
        ADD   A, A, 0
        POP   FP
        RET
```

```asm
fold:
        LD    A, [SP+2]
        ADD   A, A, 20
        RET
```

### Frameless functions

In the pair above, the `-O0` code builds a frame with `PUSH FP` and `MOV FP, SP`; the optimised code does not. A function that needs no stack storage is a **leaf with no frame**: its arguments are read at `[SP+2]`, `[SP+4]`, and so on. The frame is what `docs/spec/03-toolchain.md` describes; the spec describes only that standard frame, and optimised leaf functions do not have it.

### Copy propagation and common subexpressions

A copy `b = a` is replaced by `a` in what follows. A calculation that has been done already, with the same operands and no change in between, is not done again (the facts are versioned, so a changed register cancels them).

```c
int copyp(int a) { int b = a; int c = b; return c + c; }
int cse(int a, int b) { int x = a * b + 1; int y = a * b + 2; return x + y; }
```

```asm
copyp:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 4
        LD    A, [FP+4]
        ST    [FP-2], A
        LD    A, [FP-2]
        ST    [FP-4], A
        LD    A, [FP-4]
        LD    B, [FP-4]
        ADD   A, B
        MOV   SP, FP
        POP   FP
        RET
```

```asm
copyp:
        LD    A, [SP+2]
        ADD   A, A
        RET
```

```asm
cse:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 4
        LD    A, [FP+4]
        LD    B, [FP+6]
        MUL   A, B
        ADD   A, A, 1
        ST    [FP-2], A
        LD    A, [FP+4]
        LD    B, [FP+6]
        MUL   A, B
        ADD   A, A, 2
        ST    [FP-4], A
        LD    A, [FP-2]
        LD    B, [FP-4]
        ADD   A, B
        MOV   SP, FP
        POP   FP
        RET
```

```asm
cse:
        LD    A, [SP+2]
        LD    B, [SP+4]
        MUL   A, B
        ADD   A, A
        ADD   A, A, 3
        RET
```

In `cse`, `a * b` is calculated once, and `(p + 1) + (p + 2)` becomes `p + p + 3`.

### Dead code and known branches

A value nobody uses is not calculated (`unused = a * 7`), and a branch whose condition is known to the compiler goes to its target at once.

```c
int deadc(int a) { int unused = a * 7; if (0) { return 5; } return a; }
```

```asm
deadc.c(1): warning: variable 'unused' is never used
deadc:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 2
        LD    A, [FP+4]
        MUL   A, A, 7
        ST    [FP-2], A
        LD    A, [FP+4]
        MOV   SP, FP
        POP   FP
        RET
```

```asm
deadc.c(1): warning: variable 'unused' is never used
deadc:
        LD    A, [SP+2]
        RET
```

(The warning `variable 'unused' is never used` is the same in both.)

### Jump threading

If a jump leads to a place that decides the same question again, the jump goes straight to the answer. In this function, `r` is 1 exactly when `a > 0`, so the second `if` is known when the first one is passed:

```c
int thr(int a) { int r; if (a > 0) { r = 1; } else { r = 2; } if (r == 1) { return 10; } return 20; }
```

```asm
thr:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 2
        LD    A, [FP+4]
        TST   A
        JLE   .L3
        MOV   A, 1
        ST    [FP-2], A
        JMP   .L2
.L3:
        MOV   A, 2
        ST    [FP-2], A
.L2:
        LD    A, [FP-2]
        CMP   A, 1
        JNE   .L5
        MOV   A, 10
        JMP   .L6
.L5:
        MOV   A, 20
.L6:
        MOV   SP, FP
        POP   FP
        RET
```

```asm
thr:
        LD    A, [SP+2]
        TST   A
        JLE   .L3
        MOV   A, 10
        RET
.L3:
        MOV   A, 20
        RET
```

### Address arithmetic merged into the load

The constant part of an address is moved into the displacement of the instruction.

```c
int addr(int *v, int i) { return v[i + 2]; }
```

```asm
addr:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        LD    B, [FP+6]
        ADD   B, B, 2
        MUL   B, B, 2
        ADD   A, B
        LD    A, [A]
        POP   FP
        RET
```

```asm
addr:
        LD    A, [SP+2]
        LD    B, [SP+4]
        ADD   B, B
        ADD   A, B
        LD    A, [A+4]
        RET
```

The `+ 2` of the index became `+ 4` trytes in `[A+4]`, and `* 2` became `ADD B, B`.

### Compare joined with branch

A comparison whose only use is a branch is not stored as 0 or 1 first: the branch gets the compare directly (`CMP` and a conditional jump), and the two returns each get their own `RET`.

```c
int cmpbr(int a, int b) { if (a < b) { return 1; } return 2; }
```

```asm
cmpbr:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        LD    B, [FP+6]
        CMP   A, B
        JGE   .L2
        MOV   A, 1
        JMP   .L3
.L2:
        MOV   A, 2
.L3:
        POP   FP
        RET
```

```asm
cmpbr:
        LD    A, [SP+2]
        LD    B, [SP+4]
        CMP   A, B
        JGE   .L2
        MOV   A, 1
        RET
.L2:
        MOV   A, 2
        RET
```

### Memory facts

A value stored to a global and read back soon after is not read again, as long as nothing could have changed it (up to 40 facts are kept; a call or a store through a pointer cancels them).

```c
int g;
int memf(int a) { g = a; g = g + 1; return g + g; }
```

```asm
memf:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        ST    [g], A
        LD    A, [g]
        ADD   A, A, 1
        ST    [g], A
        LD    A, [g]
        LD    B, [g]
        ADD   A, B
        POP   FP
        RET
```

```asm
memf:
        LD    A, [SP+2]
        ST    [g], A
        ADD   A, A, 1
        ST    [g], A
        ADD   A, A
        RET
```

The loads of `g` after the stores are gone; the stores stay.

### Strength reduction

Multiplications and divisions by constants become shifts (a shift by `n` trits is a multiplication or division by 3ⁿ) and additions. A multiplication is replaced when the constant has at most three non-zero trits (`80` is 81 − 1: `SHL`, `SUB`). Division by 3ⁿ must **truncate**, but `SHR` rounds to the nearest, so the result is corrected with a few instructions that find out whether the dropped trits pointed the other way (using consensus of signs); the same for the remainder.

```c
int sh(int a) { return a * 9; }
int sh80(int a) { return a * 80; }
int dv(int a) { return a / 9; }
int md(int a) { return a % 3; }
```

```asm
sh:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        MUL   A, A, 9
        POP   FP
        RET
sh80:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        MUL   A, A, 80
        POP   FP
        RET
dv:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        DIV   A, A, 9
        POP   FP
        RET
md:
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        MOD   A, A, 3
        POP   FP
        RET
```

```asm
sh:
        LD    A, [SP+2]
        SHL   A, A, 2
        RET
sh80:
        LD    B, [SP+2]
        SHL   A, B, 4
        SUB   A, B
        RET
dv:
        LD    A, [SP+2]
        MSK   B, A, -4
        SGN   C, B
        SGN   B, A
        CNS   B, C
        SHR   A, A, 2
        SUB   A, B
        RET
md:
        LD    B, [SP+2]
        MSK   A, B, 1
        MSK   C, B, -1
        SGN   B
        CNS   B, C
        SHL   B, B, 1
        ADD   A, B
        RET
```

Division by a power of three is longer than the `DIV` instruction, but it costs 7 cycles less per call than `DIV`, whose 19 extra cycles are a fixed cost ([optimising-by-hand.md](optimising-by-hand.md) has the measured numbers).

### Loops: invariant code, index to pointer, counting down

These three were shown in `scale_sum`. A smaller example, which adds up an array:

```c
int sum(int *v, int n) { int i; int t = 0; for (i = 0; i < n; i++) { t += v[i]; } return t; }
```

```asm
sum:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 4
        MOV   A, 0
        ST    [FP-4], A
        MOV   A, 0
        ST    [FP-2], A
.L2:
        LD    A, [FP-2]
        LD    B, [FP+6]
        CMP   A, B
        JGE   .L4
        LD    A, [FP+4]
        LD    B, [FP-2]
        MUL   B, B, 2
        ADD   A, B
        LD    B, [A]
        LD    A, [FP-4]
        ADD   A, B
        ST    [FP-4], A
        LD    A, [FP-2]
        ADD   A, A, 1
        ST    [FP-2], A
        JMP   .L2
.L4:
        LD    A, [FP-4]
        MOV   SP, FP
        POP   FP
        RET
```

```asm
sum:
        LD    C, [SP+2]
        LD    B, [SP+4]
        MOV   A, 0
        TST   B
        RETLE
.L1:
        LD    D, [C]+
        ADD   A, D
        DJNZ  B, .L1
        RET
```

The optimised loop has four instructions: `LD D, [C]+` (load and move the pointer), `ADD A, D`, and `DJNZ B, .L1`, plus the `RET`. The guard `TST B` / `RETLE` is the check for `n <= 0` that the loop optimiser added.

The conditions: a loop gets a down-counter only if the counter is not used in any other way inside the loop and the start and end are known to be safe; if the loop needs more registers than exist, the pointer and counter changes are applied one by one, as far as the registers go (at most three pointers). A loop that uses the index for something else keeps it. In this example the loop counts rounds, but the array `arr` in the frame needs the index `j` for its value, so `DJNZ` does not apply and the loop ends with `CMP B, 8` / `JLT .L1`:

```c
int t2(int i) { int arr[8]; int j; for (j = 0; j < 8; j++) { arr[j] = j * j; } return arr[i]; }
```

```asm
t2:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 16
        LD    C, [FP+4]
        MOV   B, 0
        ADD   D, FP, -16
.L1:
        MOV   A, B
        MUL   A, B
        ST    [D]+, A
        ADD   B, B, 1
        CMP   B, 8
        JLT   .L1
        ADD   C, C
        ADD   A, FP, -16
        ADD   C, A
        LD    A, [C]
        MOV   SP, FP
        POP   FP
        RET
```

### Counting loops and constants

A loop `for (i = 0; i < 100; i++)` that does not use `i` runs `DJNZ` from 100. The `HoistConstants` pass moves a constant that the loop stores into a register in front of it:

```c
void fill(int *p, int n, int x) { int i; for (i = 0; i < 100; i++) { p[i] = x; } }
void set(int *p) { int i; for (i = 0; i < 50; i++) { p[i] = 1234; } }
```

```asm
fill:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 2
        MOV   A, 0
        ST    [FP-2], A
.L2:
        LD    A, [FP-2]
        CMP   A, 100
        JGE   .L4
        LD    B, [FP+8]
        LD    A, [FP+4]
        LD    C, [FP-2]
        MUL   C, C, 2
        ADD   A, C
        ST    [A], B
        LD    A, [FP-2]
        ADD   A, A, 1
        ST    [FP-2], A
        JMP   .L2
.L4:
        MOV   SP, FP
        POP   FP
        RET
```

```asm
fill:
        LD    A, [SP+2]
        LD    B, [SP+6]
        MOV   C, 100
.L1:
        ST    [A]+, B
        DJNZ  C, .L1
        RET
```

```asm
set:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 2
        MOV   A, 0
        ST    [FP-2], A
.L2:
        LD    A, [FP-2]
        CMP   A, 50
        JGE   .L4
        LD    A, [FP+4]
        LD    B, [FP-2]
        MUL   B, B, 2
        ADD   A, B
        MOV   B, 1234
        ST    [A], B
        LD    A, [FP-2]
        ADD   A, A, 1
        ST    [FP-2], A
        JMP   .L2
.L4:
        MOV   SP, FP
        POP   FP
        RET
```

```asm
set:
        LD    A, [SP+2]
        MOV   B, 50
        MOV   C, 1234
.L1:
        ST    [A]+, C
        DJNZ  B, .L1
        RET
```

`MOV C, 1234` is outside the loop in the second pair, and the loop is `ST [A]+, C` and `DJNZ B, .L1`.

### Pointer steps

`*s++` and `*--p` on a pointer in a register, where the step is exactly one element, become the instructions with `[X]+` and `-[X]`, which load or store **and** move the pointer.

```c
int strl(char *s) { int n = 0; while (*s++) { n++; } return n; }
```

```asm
strl:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 2
        MOV   A, 0
        ST    [FP-2], A
.L2:
        LD    A, [FP+4]
        ADD   B, A, 1
        ST    [FP+4], B
        LDT   A, [A]
        TST   A
        JEQ   .L3
        LD    A, [FP-2]
        ADD   A, A, 1
        ST    [FP-2], A
        JMP   .L2
.L3:
        LD    A, [FP-2]
        MOV   SP, FP
        POP   FP
        RET
```

```asm
strl:
        LD    B, [SP+2]
        MOV   A, 0
        JMP   .L2
.L1:
        ADD   A, A, 1
.L2:
        LDT   C, [B]+
        TST   C
        JNE   .L1
        RET
```

### Peephole

The remaining rules work on instructions. `TST` is removed when the flags already tell about the register: after `AND A, B` the flag `S` is the sign of `A`, so the test is not needed:

```c
int t1(int a, int b) { int x = a & b; if (x == 0) { return 1; } return 2; }
```

```asm
        AND   A, B              ; emitted by the code emitter
        TST   A
        JNE   .L2
```

```asm
        AND   A, B              ; after the peephole
        JNE   .L2
```

This works for the logic instructions (`AND`, `OR`, `XOR`, ...), whose `S` is always the sign of the register they leave. It does **not** work for `ADD`, `SUB` and `MUL`: after an overflow their `S` is the sign of the **exact** result, which differs from the sign of the wrapped value in the register. That is why `int x = a - b; if (x < 0)` keeps its `TST A` after the `SUB A, B`:

```asm
        SUB   A, B
        TST   A
        JGE   .L2
```

Other peephole results shown on this page: `JLE .L4` over a `RET` became `RETLE` (the example function and `sum`), and unused labels were removed everywhere.

### The level `-O2`

Everything above is what `tern cc` does by itself. `tern cc -O2` adds four passes. The system programs of TernDOS, its kernel and the C library are built with it; your programs and the listings in the books are not, unless you ask. Since 2027-01-01. `CC` in TernDOS does not have it.

| Pass | Where | What it does |
|---|---|---|
| `Inliner` | before phase 6, when all functions of the file are in the linear form | writes the body of a tiny function where it is called |
| `TailCalls` | after phase 6 | a call that is the last thing a function does becomes a jump |
| `Divisions` | after `TailCalls` | `n / d` and `n % d` become one `DIVM` |
| `Scheduler` | at the very end | puts something useful into the cycle after a load |

**Tiny functions.** The way to a function and back is often longer than what it does there. And when the body stands in the caller, the other passes see both together:

```c
static int larger(int a, int b) { return a > b ? a : b; }
int width(int w) { return larger(w, 20); }
```

```asm
width:                          ; before: and larger has 6 more
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        MOV   B, 20
        PUSH  B
        PUSH  A
        CALL  larger
        ADD   SP, SP, 4
        POP   FP
        RET
```

```asm
width:                          ; after
        LD    A, [SP+2]
        CMP   A, 20
        RETGT
        MOV   A, 20
        RET
```

A function is tiny if it has at most 14 instructions in the linear form, no loop, no array and no `asm`. Why 14? The time of 20 everyday commands was measured for four limits:

| Up to | 8 | 14 | 20 | 28 |
|---|---|---|---|---|
| less time | 3.0 % | **6.3 %** | 6.2 % | 6.8 % |

With 28, `CC.EXE` grew by 18 %. More code means more misses in the instruction cache, and at some point the cure is worse than the illness.

**The last call.** `find_after` has nothing left to do when `find` returns. So `find` may just as well return to the caller of `find_after`, and the argument goes where the old one was:

```c
int find(const char *s, int c);
int find_after(const char *s, int c) { return find(s + 1, c); }
```

```asm
find_after:                     ; before
        PUSH  FP
        MOV   FP, SP
        LD    A, [FP+4]
        LD    B, [FP+6]
        PUSH  B
        ADD   A, A, 1
        PUSH  A
        CALL  find
        ADD   SP, SP, 4
        POP   FP
        RET
```

```asm
find_after:                     ; after
        LD    A, [SP+2]
        ADD   A, A, 1
        ST    [SP+2], A
        JMP   find
```

`c` is not touched at all: it lies in the right place already. It stays a call when the other function takes more arguments than this one got, when somebody has the address of a local variable, and in a function that calls `setjmp`.

**Two results from one division.** `DIVM` works out quotient and remainder together. `n / 10` beside `n % 10` needs only one division on every level ([above](#every-optimisation-before-and-after)), because 10 is a cheap factor. This pass is for the others, above all for a divisor that the compiler does not know:

```c
int digits(int n, int base) { int s = 0; while (n) { s += n % base; n /= base; } return s; }
```

```asm
.L1:                            ; before        .L1:                    ; after
        MOV   B, C                                      MOV   C, D
        MOD   B, D              ; 20 cycles             DIVM  C, B      ; 20 cycles
        ADD   A, B                                      ADD   A, B
        DIV   C, D              ; 20 cycles             MOV   B, C
```

`i / d + i % d` in a loop takes 29 cycles for a round and not 48. It is rare: in 130 files of the system there are three such places.

**The cycle after a load.** What a load brings is there one cycle too late for the next instruction. In `a[0] * 3 + b[1]` the multiplication would have to wait for the first load; now the second load fills the time:

```asm
        LD    A, [A]            ; before        LD    A, [A]            ; after
        SHL   A, A, 1           ; waits         LD    B, [B+2]
        LD    B, [B+2]                          SHL   A, A, 1
        ADD   A, B              ; waits         ADD   A, B              ; waits
```

**What it costs you.** In the debugger, a function that was written into another one does not appear in the list of calls, and a function that ended with a jump is gone from it. To follow a program step by step, leave `-O2` out.

**A mistake worth telling.** The first version of the second pass took an argument for "still in its place" if its register was written only once. That is right, until nobody reads the old value: then an earlier pass removes the load, and the one write left is a *new* value. `a = b * 3; return show(a);` showed the old `a`. Thousands of random programs had not found it, because in large functions nearly every parameter is read somewhere. A reviewer found it by asking what "written once" really proves. Now there are random programs with tiny functions that do nothing but change a parameter and pass it on.

### The code of `??` and `branch`

A `branch` or `??` is one `CMP` or `TST` and a `BR3`; see [tern-c.md](tern-c.md#branch).

## From source to program

`tern cc` calls `ProgramBuilder.Build`. There is no linker. It does this:

1. Compiles every C source, **in parallel**, to assembly text.
2. Adds `crt0.asm` (the start-up code, which calls `main` with `argc` and `argv`) and the parts of the C library that the program needs, found from the names it uses.
3. Assembles everything as one unit ([assembler.md](assembler.md#what-the-assembler-does-with-your-program)). The `.func` blocks that nothing reaches are dropped, so the program carries only the library functions it calls.

A `static` name in two files would clash in the one unit; the builder detects this and compiles again, with the names already taken so that the compiler chooses other labels.

## How it is tested

Tests are in `tests/TernarySim.Toolchain.Tests`. The central one is **differential fuzzing**:

- `FuzzTests` builds random programs (as C text, together with a model of what they must print written in C#) and runs each one with the optimiser **off and on**, on `MiniCpu`, a small interpreter of the instruction set that is independent of the machine model. All outputs must equal the model. Settings: `TERNARYSIM_FUZZ="first,count"` chooses the seeds (default 1 to 300); each run has a 10 s timeout and a limit of 3 million instructions. Seed 16453 is a regression seed from a bug that was found and fixed.
- `MemoryFuzzTests` does the same for programs with pointers, structs, arrays and side effects. It has no model; the output of the optimised program must equal the output of the plain one. `TERNARYSIM_FUZZ_MEMORY="first,count"` chooses the seeds (default 1 to 150), and `TERNARYSIM_FUZZ_OUT` names a folder where failing programs are written.
- Every test that uses the helper `CProgram.Expect` runs its program on all levels: `-O0`, the ordinary one, and `-O2` with two limits for tiny functions.

The other test files check the pieces: `AssemblerTests` (27 tests), `FormatTests` (5), `MiniCpuTests` (3), `CodeShapeTests` (18, which check that the optimiser produces the shape of code it should: a `DJNZ` here, a `[X]+` there), `DiagnosticTests` (7), `PreprocessorTests` (8), `ProgramBuilderTests` (11), `ProgramTests` (28), `SuspectTests` (23), `SystemStyleTests` (31), and the two fuzz classes. (Counts are the number of `[Fact]` and `[Theory]` attributes in each file; a theory runs several cases.) The test run itself was not part of this documentation task; the examples in this chapter were each compiled and run, as the text says.

## Where to go next

- [tern-c.md](tern-c.md): the language.
- [optimising-by-hand.md](optimising-by-hand.md): what the instructions in the examples cost.
- [file-formats.md](file-formats.md): the `.EXE` and `.SYM` the assembler writes from this text.
