# 9. The compiler

**Level:** Advanced.
**You need:** [Part 3, C 1 and C 2](../3-programming/c-1-first-programs.md) (Tern C), and [Assembly 1 and 2](../3-programming/asm-1-first-instructions.md) (reading the output). Knowing what a syntax tree is helps; the chapter explains it.

A compiler turns a text the programmer can read into a list of instructions the processor can run. It is the first large program most people meet that is **a program about programs**. This chapter follows one small function through every stage, shows the instructions that come out at the start and at the end, and shows what a machine with **three-valued digits** does that a binary machine cannot.

## 1. The simple story

A recipe in French is given to a cook who reads only a very short list of kitchen actions, "take", "put", "add", "repeat". A translator must read the recipe, understand it, and write the list. A good translator also **shortens**: if the recipe says "add salt, then add salt, then add salt", the list can say "add three salt".

The translator's steps are: read the words (**lexer**), read the sentences (**parser**), check that the sentences make sense (**types**), write the list of actions in a plain neutral form (**lowering**), shorten it (**optimiser**), adapt it to the real kitchen (**legalizer** and **register allocator**), and write it down (**emitter**).

## 2. The pipeline

`tern cc` and the C# compiler in `src/TernarySim.Toolchain/C` have eleven phases. TernDOS also has a compiler of its own, `CC.EXE` (`os/bin/cc`), written in Tern C; this chapter describes the host compiler, which `docs/toolchain/compiler-inside.md` follows with every intermediate result.

```mermaid
flowchart TD
    C[C source] --> L1["1 Lexer: characters to tokens"]
    L1 --> L2["2 Preprocessor: directives and macros"]
    L2 --> L3["3 Parser: grammar, scopes"]
    L3 --> L4["4 ExpressionBuilder: types, conversions"]
    L4 --> AST[(typed syntax tree)]
    AST --> L5["5 Lowering: tree to linear form"]
    L5 --> IR[(blocks of instructions on virtual registers)]
    IR --> L6["6 Optimizer"]
    L6 --> L7["7 Legalizer: what the machine can do"]
    L7 --> L8["8 RegisterAllocator: A B C D E X Y"]
    L8 --> L9["9 CodeEmitter: T18 instructions, frame"]
    L9 --> L10["10 Peephole: small repairs"]
    L10 --> L11["11 AssemblyWriter: text"]
    L11 --> ASM[assembly text]
```

Phases 1 to 4 build a **typed syntax tree**. Phases 5 to 9 work on the **linear form**: each function is a list of **blocks**; a block is a list of instructions such as `r5 = Add r3 r4`; a block ends with a jump, a branch or a return. A **virtual register** (`r5`) is a *name for a value*, and there are as many as the function needs. Phase 8 maps them onto the seven real registers `A B C D E X Y`. The optimiser can be switched off as a whole (`-O0`); then local variables live on the stack, "where a debugger or a student can watch them".

## 3. The example

One function, the one that the reference page uses, goes all the way through. It has a loop, an array access, two multiplications by constants and a value (`k * 4`) that does not change inside the loop:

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

### What the compiler first understands

Phase 5, lowering, produces this, before the optimiser has touched it (from [compiler-inside.md](../../toolchain/compiler-inside.md#phase-5-the-linear-form)). Read `r10` as `total` and `r11` as `i`. The loop is blocks 1 (body), 3 (the `i++`), 2 (the test); `Mul r11 2` is the scaling of an index into an array of two-tryte words:

```text
block 0 depth 0
    r7 = Load slot0 size 2           ; v
    r8 = Load slot1 size 2           ; n
    r9 = Load slot2 size 2           ; k
    r10 = Mov 0                      ; total = 0
    r11 = Mov 0                      ; i = 0
    Jump -> 2
block 1 depth 1                      ; the body
    r16 = Mul r11 2
    r15 = Add r7 r16
    r14 = Load r15 0 size 2          ; v[i]
    r13 = Mul r14 9
    r17 = Mul r9 4                   ; k * 4
    r12 = Add r13 r17
    r10 = Add r10 r12
    Jump -> 3
block 3 depth 1
    r11 = Add r11 1
    Jump -> 2
block 2 depth 1
    Branch.LT r11 r8 -> 1 4
block 4 depth 0
    Return r10
```

### The result without optimisation

`tern cc -S -O0` writes assembly text. This is the real output of this build for `scale_sum` (the `.line` markers left out):

```asm
scale_sum:
        PUSH  FP
        MOV   FP, SP
        SUB   SP, SP, 4
        MOV   A, 0
        ST    [FP-2], A            ; total
        MOV   A, 0
        ST    [FP-4], A            ; i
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

Every variable is a place on the stack (`total` at `[FP-2]`, `i` at `[FP-4]`), and the loop reads and writes them each time. The loop body is **20 instructions**. The code is plain, and it is what you want when you step through it with a debugger.

### The result with optimisation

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

The loop is **5 instructions**. No stack frame at all (the function is *frameless*: it saved nothing, because it got by with `A B C D E`). Look at what happened to each piece of the source:

| In the source | In the code | What the compiler did |
|---|---|---|
| `total` and `i` | `A` and `B` | registers instead of stack places |
| `v[i]` | `LD E, [C]+` | the index became a **pointer** `C` that starts at `v` and moves on by 2 after each load (the `+` after the bracket) |
| `i < n`, `i++` | `DJNZ B, .L1` | the index became a **counter** that runs *down* from `n`; "decrement and jump if not zero" is one instruction |
| `n <= 0` | `TST B` / `RETLE` | if `n` is not positive, return at once; `A` is already 0 |
| `k * 4` | `SHL D, E, 1` / `ADD D, E` | computed **once before the loop**, because it does not change; as `k*3 + k` |
| `v[i] * 9` | `SHL E, E, 2` | a shift by two trits |

The last two rows are the interesting ones.

## 4. Multiplying is shifting, in base 3

In binary, a shift by *n* places multiplies by 2ⁿ. The T18 shifts **trits**. `SHL E, E, 2` moves every trit two places up, and that multiplies by **3² = 9**. So `v[i] * 9` is *one* shift. Binary machines do this for powers of two; this machine does it for powers of three.

`k * 4` is not a power of three, but 4 is 3 + 1, and in balanced ternary `4` is written `++`: two non-zero trits. A multiplication by a constant with few non-zero trits becomes a few shifts and adds. `k * 4` is `(k << 1) + k` = `k*3 + k` = `SHL D, E, 1; ADD D, E`. The rule in the compiler (`ReduceStrength`): **a multiplication by a constant is replaced when the constant has at most three non-zero trits**. And since balanced ternary has *negative* digits, a number like 80 is cheap too: 80 is `81 - 1` (`+000-`), two non-zero trits, so `a * 80` is `SHL` and `SUB`. The point is that **subtraction costs the same as addition**, so a digit of -1 costs nothing extra.

Division is harder. A shift down by *n* trits divides by 3ⁿ, but **rounding**. `SHR` rounds to the nearest, because that is what dropping balanced trits does. C requires division to truncate toward zero, so the compiler adds a few instructions that find out whether the dropped part was on the wrong side. This is a place where the machine's number system and the language's rules disagree, and the compiler pays for it.

## 5. The optimiser, step by step

`Optimizer.Run` applies a fixed sequence of passes:

| Step | Pass | Job |
|---|---|---|
| 1 | `Flow.Clean` | joins blocks that follow each other, removes unreachable blocks and empty jumps |
| 2 | `Improve` | up to 5 rounds of `LocalOptimizer` and dead-code removal |
| 3 | `LoopOptimizer.Run` | moves invariant work out of loops, turns indexes into pointers, counts down |
| 4 | `Flow.Clean`, `Improve` | clean up after step 3 |
| 5 | `ReduceStrength` | multiplications and divisions by constants become shifts and adds |
| 6 | `CountLoops` | a loop counter that only counts becomes a down-counter |
| 7 | `Flow.Clean`, `Improve` | |
| 8 | `FormSteps` | joins a load or store with the pointer step after it (`[X]+`) |
| 9 | `CountDown` | `i--` and the test become one `CountDown`, which is `DJNZ` |
| 10 | `Flow.Clean` | |
| 11 | `HoistConstants` | constants that a loop stores or passes on are loaded once before it |

`LocalOptimizer` works within one block with "facts" about what each register holds: constant folding (`2 * 3` is 6), copy propagation, common subexpressions, merging address arithmetic into loads, joining a compare with its branch, deciding branches whose outcome is known, threading jumps. After the loop optimiser, the loop of our example looks like this in the linear form (from the reference page):

```text
block 1 depth 1
    r14 = Load r18 0 size 2          ; v[i], with r18 a pointer
    r13 = Mul r14 9
    r12 = Add r13 r17                ; r17 = k * 4, computed in block 0
    r10 = Add r10 r12
    r21 = Add r21 -1                 ; r21 counts down from n
    r18 = Add r18 2                  ; the pointer moves on
    Jump -> 2
block 2 depth 1
    Branch.GT r21 0 -> 1 4
```

The index `r11`, its multiplication by 2, and the addition to `v` are **gone**. The reasons the passes can do this are not tricks: each one rests on a fact about the code that the pass checks. `k * 4` can leave the loop because `k` is not written in the loop. The index can become a pointer because the index is used for nothing except addressing and comparing. Every pass is a small theorem with a test.

## 6. Phases 7 to 11: from the linear form to text

**The legalizer (7)** bends the linear form to what the machine can do. A T18 arithmetic instruction overwrites its first operand (`rd = rd op rs`), so `r23 = Add r22 r9` needs a `Mov` first; stores need the value in a register; calls use fixed registers.

**The register allocator (8)** gives every virtual register one of the seven registers. Two values needed at the same time **interfere** and must have different registers; this is **graph colouring**, here the iterated coalescing method of George and Appel, which also removes copies (`Mov`) by giving both sides the same register wherever that is safe. A value that finds no register is **spilled** to the stack. `X` and `Y` are the registers a C function must give back unchanged, so a function that uses them must save them. `scale_sum` got by with five, and the header the compiler writes says `saves X=False Y=False`.

**The emitter (9)** writes real instructions and the frame. **The peephole pass (10)** looks at a few instructions at a time for small repairs (a `MOV A, A` that does nothing, a jump to the next line). **The assembly writer (11)** produces the text. The text carries `.func` and `.endfunc` and `.line` markers, and `.note` records for the debugger.

### Where is each variable?

A debugger shows local variables by name. After eleven phases that is a hard question: `i` may have become a register that counts down, a constant, or nothing. The compiler answers in three steps: **marks** (lowering hangs a mark on every assignment: "here `i` gets the value of assignment 7"; marks never keep a value alive), **tracking** (when the instructions are final, `VariableTracker` follows them on all ways through the function), and **notes** (every change becomes a `.note` that the assembler writes into the `.SYM` file, [chapter 10](10-assembler-and-formats.md)). The rule for all three is a good one to remember: *when in doubt, the variable is nowhere*. A debugger that shows no value costs a minute; one that shows a wrong value costs an evening.

## 7. What it is worth: measured

The two versions of `scale_sum` were put into a program (`code/SUMSC.C`, [source](code/SUMSC.C), a trusted program that reads the cycle counter), compiled once with and once with `-O0`, and run on the machine with 243 numbers in the array:

```text
H:\>SUMSC0
scale_sum(data, 243, 5) = 269487 in 21797 cycles
H:\>SUMSC
scale_sum(data, 243, 5) = 269487 in 2315 cycles
```

| | Cycles for 243 elements | Per element | Instructions in the loop |
|---|---|---|---|
| `-O0` | 21,797 | about 90 | 20 |
| optimised | 2,315 | about 9.5 | 5 |

The same answer, **9.4 times faster**. Both give 269,487, which is right: the sum of 9·*i* for *i* from 0 to 242 is 264,627, and 243 times 20 is 4,860. This is the justification of the whole chapter, in one line. (The numbers include the two or three instructions around the loop; the cache and pipeline settings are the defaults of the machine, see [Assembly 4](../3-programming/asm-4-the-pipeline.md). Cycles per element are rounded.)

## 8. How a compiler is tested

A compiler has a special problem: it can be **wrong without any one test failing**. The way out is **differential testing** (`docs/toolchain/compiler-inside.md#how-it-is-tested`). `FuzzTests` builds *random programs*, as C text together with a model in C# of what they must print, and runs each with the optimiser **off and on**, on `MiniCpu`, a small interpreter of the instruction set that is independent of the machine model. All outputs must be equal to the model. `MemoryFuzzTests` does the same for programs with pointers, structs and arrays, with no model: the optimised output must equal the plain one. There are also tests of the shape of the code (`CodeShapeTests` check that a `DJNZ` appears here, a `[X]+` there) and of the debugger information (`LocalVariableTests`, random programs built twice, run side by side, stopped after each statement, with the optimised variables compared with the plain ones). The reference page quotes counts of tests per file; **this book did not run the test suites** ([chapter 13](13-testing.md)).

## 9. From source to program

`tern cc` calls `ProgramBuilder.Build`. **There is no linker.** It compiles every C source in parallel to assembly text, adds `crt0.asm` (the start-up code that calls `main` with `argc` and `argv`) and the parts of the C library that the program needs (found from the names it uses), and assembles everything as **one unit** ([chapter 10](10-assembler-and-formats.md)). The `.func` blocks that nothing reaches are dropped, so a program carries only the library functions it calls. `HELLO.EXE` in [chapter 4](04-memory-and-protection.md#4-the-loader) shows it: its first instructions are those of `crt0.asm`.

## Exercises

1. Which constants in `a * c` cost one shift, which two instructions, and which more? Try 27, 10, 80, 7, 13.
2. In the optimised `scale_sum`, why can `RETLE` return at once with `A` already equal to 0?
3. What would `-O0` do with `i` in `[FP-4]` if a debugger stopped the program? What does the optimised code keep of `i`?
4. The optimiser moved `k * 4` out of the loop. When could it **not** have done that?
5. Why does `SUMSC` print the same number in both builds, and what does that show?

**Answers**

1. 27 = 3³: one `SHL` by 3. 10 = 9 + 1 = `+0+` in balanced ternary: two non-zero trits, a shift and an add. 80 = 81 - 1: a shift and a subtract. 7 = 9 - 3 + 1 = `+-+`: three non-zero trits, the limit of what is replaced, so two shifts and two add/subtracts. 13 = 9 + 3 + 1 = `+++`: three non-zero trits, the same. A constant with more than three non-zero trits (for example 40 = 27 + 9 + 3 + 1 = `++++`) keeps its `MUL`.
2. `MOV A, 0` happens before `TST B`, and `A` is the register that holds the return value (`total`). If `n` is not greater than 0 the loop does not run, and `total` is still 0.
3. At `-O0`, `i` is a memory word, which a debugger can read at `[FP-4]` at any moment. In the optimised code `i` as such does not exist: it became the down-counter `B` and the pointer `C`, and the compiler's marks say that "here `i`" has no single register. The rule is "when in doubt, the variable is nowhere", so the debugger shows nothing instead of a wrong value.
4. If `k` could be written inside the loop: by an assignment to `k`, or through a pointer that might point at it, or by a function that the loop calls. The pass checks that nothing in the loop can change it.
5. Both builds do the same thing, so the answer must be equal: the optimiser is only allowed to change **how fast**, never **what**. That is what the differential tests check on thousands of random programs; `SUMSC` is one more case.

Next: [10. The assembler and the file formats](10-assembler-and-formats.md).
