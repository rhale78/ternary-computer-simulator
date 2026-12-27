# Unit 18: Compilers, and the cost of a line

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** units 9, 10 and 11.
**You will have:** a student who can predict what a line of C turns into, and who understands what a compiler does in steps.

```mermaid
flowchart LR
    A[text] --> B[words: tokens]
    B --> C[structure: a tree]
    C --> D[assembly]
    D --> E[numbers: the program]
```

*Figure 1: The usual steps of a compiler. The book describes the real ones of this machine in [The compiler](../../../book/5-inside/09-compiler.md).*

## The aim

A line of C is not one instruction. The student sees what it costs, and learns why a compiler is a program like any other.

## What to say and do

**1.** Write `CUBE.C`:

```text
#include <stdio.h>

int cube(int n)
{
    return n * n * n;
}

int main(void)
{
    printf("%d\n", cube(3));
    return 0;
}
```

**2.** Compile it, ask for the assembly and run it:

```text
H:\>CC -S CUBE.C
H:\>CC CUBE.C
CUBE.EXE: 2778 trytes
H:\>CUBE
27
```

Look at the function in `CUBE.ASM`:

```text
	.line	5 "CUBE.C"
	MOV	A, E
	MUL	A, E
	MUL	A, E
	RET
```

`n * n * n` became `MOV A, E` and two `MUL A, E`. Compare with `n * n` in `SQUARES.ASM`: one `MUL`. The cost of one more `*` is one more instruction.
3. **Predict.** Ask for the assembly of `n * n * n * n` before compiling. Then compile and see. A student who predicts three `MUL` has the idea.
**4.** **Smarter than the line.** Change `n * n * n` to `n * 3` and compile with `-S` again. The compiler does not use `MUL` at all:

```text
	.line	5 "TRI.C"
	SHL	A, E, 1
	RET
```

`SHL A, E, 1` shifts `E` left by one trit, and that is multiplying by 3, as the shift of unit 2 was dividing by 3. A shift is cheaper than a multiplication. The compiler noticed that 3 is the base.
5. Say what a compiler is: a program that reads text and writes text. It is made of the same loops and tests as other programs. It can itself be written in C (the book says how that is done in [The compiler](../../../book/5-inside/09-compiler.md)).

> **Compare with binary.** A compiler for a binary machine does the same steps. What is special to a ternary target is that multiplying by 3 is a shift and by 2 is not, and that `<=>` has an instruction. The usual trick (replace a multiplication by a shift) works with a different base.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "One line, one instruction" | The idea from BASIC | Count the lines of `.ASM` for one line of C |
| Reading all of the assembly | It is long | Follow the `.line` marks |
| "The compiler is magic" | It is a program | Show that it reads text and writes text |

## How to see that it was understood

Ask: "What would `return n * n * n * n;` compile to?" `MOV A, E` and three `MUL A, E`, and `RET`.

**Next:** [worksheet 18](18-compilers-worksheet.md), then [unit 19](19-project-work.md).
