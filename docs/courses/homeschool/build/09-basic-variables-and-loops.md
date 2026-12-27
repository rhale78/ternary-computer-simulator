# Unit 9: BASIC for builders, 1: boxes and loops

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** the machine running (see [the README](../README.md#safety)), and Discover unit 10 or [BASIC 1](../../../book/3-programming/basic-1-first-steps.md).
**You will have:** a teenager who writes a program with variables and loops in the window editor `TB`, runs it, and can read the trits that the machine itself prints for a number.

```mermaid
flowchart TD
    A[n = 1] --> B{n at most 5?}
    B -- yes --> C[PRINT the line]
    C --> D[n = n + 1]
    D --> B
    B -- no --> E[end]
```

*Figure 1: What `FOR n = 1 TO 5 ... NEXT n` does.*

## The aim

From now on the course writes real programs. This unit uses **`TB`**, the editor with windows that comes with the machine. It runs a BASIC program, stops it where you say, and goes through it line by line. The program prints the trits of numbers, so everything you learned in hardware comes back.

## What to say and do

**1.** At the prompt type `TB TABLE3.BAS` and press Enter. A window opens with an empty page. Type:

```basic
' TABLE3.BAS - a times table, and the trits of each answer
FOR n = 1 TO 5
  PRINT n; "times 4 is"; n * 4; "  trits "; TRIT$(n * 4)
NEXT n
```

**2.** Press **Shift+F5**. The program runs. The screen shows:

```text
 1 times 4 is 4   trits ++
 2 times 4 is 8   trits +0-
 3 times 4 is 12   trits ++0
 4 times 4 is 16   trits +--+
 5 times 4 is 20   trits +-+-
```

When it ends, the editor says: *The program has ended. Press any key to go back to it.* (We tried this in the page.)
3. Read the trits. `TRIT$` writes a number in balanced ternary with `+`, `0` and `-` instead of `1`, `0` and `T`. So 8 is `+0-`, which is 9 − 1. Compare with the paper: 8 is `10T`. Check 16: `+--+` is 27 − 9 − 3 + 1 = 16.
4. **Stop and look.** Put the cursor on the `PRINT` line and press **F9** (a breakpoint). Run again with Shift+F5. The program stops there. **F8** goes one statement further. Watch `n` change. (The keys are in `HELP TB`, and **F1** explains the word under the cursor.)
5. Change `4` to `3`, then to `9`. At `9` the answers are 9, 18, 27, 36, 45. Look at the trits of 27: `+000`. A power of three is one `+` and zeros, as the weights of unit 1.

| Word | What it does |
|---|---|
| `FOR n = 1 TO 5 ... NEXT n` | does the lines in between five times, with `n` taking the values 1 to 5 |
| `PRINT a; "text"; b` | writes the pieces one after the other; `;` glues them |
| `TRIT$(x)` | the trits of `x`, as text, with `+`, `0`, `-` |
| `'` | the rest of the line is a note for people |

> **Compare with binary.** Other BASICs have a function `BIN$` or `HEX$` to show a number in bits. This one has `TRIT$` and also `BASE27$`. The idea is the same; the digits differ. A person reading `+--+` has to learn three signs rather than two, and that costs a little attention. The machine does not care.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| A message `I do not know the statement ...` | A typing mistake | Read the line number and the `^` under the word. BASIC checks everything before it runs |
| The window shows the file but nothing runs | The wrong key | **Shift+F5** starts the program; F5 goes on after a stop |
| `+` and `T` mixed | `TRIT$` writes `-` for minus; the course writes `T` | `-` here, `T` on paper: both mean minus |

## How to see that it was understood

Ask your teenager to guess the trits of 25 on paper first (27 − 3 + 1, so `10T1`). Then print `TRIT$(25)` and compare: the machine writes `+0-+`.

**Next:** [worksheet 9](09-basic-variables-and-loops-worksheet.md), then [unit 10](10-basic-three-ways.md).
