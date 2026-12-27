# Unit 12: Review of units 9 to 11

**Level:** School (14 to 18).
**Time:** about 60 minutes.
**You need:** worksheets 9 to 11.
**You will have:** a clear idea whether your student can read and write small programs in assembly and in C.

```mermaid
flowchart LR
    A[Unit 9: first programs] --> B[Unit 10: loops and BR3]
    B --> C[Unit 11: Tern C]
    C --> D{Review}
```

*Figure 1: From the machine's language up to C.*

## Games (30 minutes)

| Game | How | Checks |
|---|---|---|
| **Find the bug** | You change one line of `SIGNS.ASM` (a label, a count). Find it from the output | unit 10 |
| **Translate** | You write a line of C; your student writes the assembly they expect; compare with `CC -S` | unit 11 |
| **What does the system do?** | Show `HI.ASM` with one register changed; predict | unit 9 |

## The test

[Test 3](12-review-3-test.md): 20 points, 30 minutes.

| Points | What to do |
|---|---|
| 16 to 20 | Go on to unit 13 |
| 11 to 15 | Write two more small assembly programs |
| 10 or fewer | Repeat unit 9 and 10 |

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The student reads assembly as a list of words | It is a list of steps | Track the registers on paper |

## How to see that it was understood

A program the student has not seen: they say what it prints, then run it.

**Next:** [unit 13](13-tercet.md).
