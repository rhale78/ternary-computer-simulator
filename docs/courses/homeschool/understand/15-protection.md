# Unit 15: Protection: what a program may touch

**Level:** School (14 to 18).
**Time:** about 70 minutes, then 25 minutes for the worksheet.
**You need:** units 11 and 14.
**You will have:** a student who has seen the machine stop a program that touched memory it did not own, has seen a C array overrun, and knows what the machine checks and what it does not.

```mermaid
flowchart LR
    P[a program] -->|reads or writes address| G{the guard}
    G -- inside its memory --> M[memory]
    G -- outside --> T[trap: the system stops the program]
```

*Figure 1: Every address goes through a check.*

## The aim

If one program can overwrite another, nothing is safe. The student sees the check on the machine, and learns where it stops.

## What to say and do

**1.** Run `OUTSIDE`. It reads its own variable, then tries an address that is not its own:

```text
C:\>OUTSIDE
My own variable, at 630408: 42
And now one at 400000 ...
OUTSIDE was stopped: memory that is not its own at offset 198
C:\>
```

The system **stopped** the program: *memory that is not its own*. The rest of the computer went on.
2. Say: the **guard** sits between the processor and the memory and checks the address of every access against what the system gave to that process. See [Memory and protection](../../../book/5-inside/04-memory-and-protection.md).
**3.** The guard cannot know about **inside**. A program may still ruin its own data. Run `OVERRUN` three times:

```text
C:\>OVERRUN 1
Annabelle is 101 years old. She was 42.
C:\>OVERRUN 2
samples/OVERRUN.C(40): index 8 is outside of the array: it has 8 elements, 0 to
7
C:\>OVERRUN 3
Copied: Annabelle
heap: the block of 9 trytes, made at offset 305 was written behind its end
heap: free at offset 333 has found it
C:\>
```

- **1:** `Annabelle is 101 years old. She was 42.` The name has room for 8 characters; "Annabelle" and its end mark need 10. The copy ran past the end of `name` and into the next variable, `age`. Nobody was stopped: the neighbour is in the program's own memory. The copy is done by a function that gets a *pointer*, and a pointer knows only an address, not how much room there is.
- **2:** the C compiler's option `/B` adds a check on every array index and reports *index 8 is outside of the array*. It costs time, and has to be asked for.
- **3:** the heap (memory handed out by the program) has a mark behind each block; `free` finds the damage and says so.
4. Ask: "Which of the three is the dangerous one?" The first: it gave a wrong answer and no message at all.
**5.** **What the machine does not check.** An array passed to a function loses its size; a pointer carries only an address. So some mistakes stay invisible. Compare BASIC and Tercet, which check every index (`ARR.BAS` writes `a(9)` into an array of 4, `ARR.TCT` reads `xs[9]` of a list of 3). Type them with `EDIT`:

```basic
DIM a(3)
PRINT "before"
a(9) = 1
PRINT "a(9) ="; a(9)
```

```text
let xs = [1, 2, 3]
say "before"
say xs[9]
```

Then run both:

```text
H:\>BASIC ARR.BAS
before
Line 3: The index 9 is outside of the array (0 to 3)
a(9) = 1
H:\>TCT /R ARR.TCT
before
ARR.TCT(3): error: place 9 is outside of 0..2
```

Both stop at once with a message that names the line (BASIC shows the line itself under the message; it did not run). They pay with a little speed.

> **Compare with binary.** Memory protection is the same on every modern processor. This guard is simple and the book argues how well it fits its aim ([The memory guard: a security argument](../../../book/6-deep/09-memory-guard-security.md)). Real systems have more: separate rights for reading, writing and running, and randomised addresses.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| "The program crashed the computer" | It was stopped, the computer went on | Run `PS` after: the system is fine |
| The student thinks `/B` is always on | It is an option | Show the two compiles |
| A wrong answer, no message | An overrun inside the program's own memory | Use `/B`, or a language that checks |

## How to see that it was understood

Ask: "A program writes one place beyond its array. When does the machine stop it, and when not?" Stopped only if that place is outside the memory given to the process; otherwise it is silent.

**Next:** [worksheet 15](15-protection-worksheet.md), then [unit 16, review and project plan](16-review-4.md).
