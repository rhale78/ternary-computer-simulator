# Unit 9: Meet the machine

**Level:** Start (8 to 11).
**Time:** about 45 minutes, then 15 minutes for the worksheet.
**You need:** a computer with TernarySim installed and a grown-up to start it. Read [the README](../README.md#safety) first.
**You will have:** a child who has typed commands into a ternary computer (a simulated one) and read its answers.

```mermaid
flowchart LR
    K[You type a line] --> C[TernDOS reads it]
    C --> R[It finds the program]
    R --> S[The answer appears on the screen]
```

*Figure 1: What happens when you type a command.*

## The aim

Up to now everything was on paper. Now the real machine comes in, and it should feel like a friend: it answers, it does not break, and it can be asked anything.

**Safety.** TernarySim answers only to your own computer. Start it with `start.cmd -NoInternet` on Windows, or `./start.sh -NoInternet` on Linux. That locks the internet gateway, so nothing in the simulated machine can reach the internet. **Only an adult may change that.** Nothing in this course needs the internet. How to install is in [the guide](../../../guide/start.md).

## What to say and do

1. A grown-up starts the program. A browser page opens. Click **Power** if the screen says the computer is off. After a moment you see a welcome text and the **prompt**, `C:\>`.
2. Say: "The prompt means: I am ready, tell me what to do. `C:` is the name of the disk inside the machine."
3. Click on the black screen once. Now every key goes to the machine. (Ctrl and Alt together give the keys back to the page.)
4. Your child types a line and presses **Enter**. Start with the paper numbers of the last units.

Here is a real run. The first lines are numbers, the last two are a program that was made for the machine, and a mistake.

```text
C:\>CALC 2 + 2
  decimal  4
  trits    000000000 000000011     0t11
  base 27  000004                  0z4
  trytes   high 0, low 4
C:\>CALC 0t1T0
  decimal  6
  trits    000000000 0000001T0     0t1T0
  base 27  000006                  0z6
  trytes   high 0, low 6
C:\>CALC -6
  decimal  -6
  trits    000000000 000000T10     0tT10
  base 27  00000U                  0zU
  trytes   high 0, low -6
C:\>HELLO
Hello from a computer that counts in threes!
It writes 2026 as 10T10001.
C:\>DIRR
Bad command or file name: DIRR
Did you mean DIR? HELP lists the commands.
C:\>
```

Read it with your child:

| You typed | The machine said | What it means |
|---|---|---|
| `CALC 2 + 2` | `decimal 4`, and `0t11` | 4, and in signs `11` (3 + 1), as on paper |
| `CALC 0t1T0` | `decimal 6` | `0t` means "these are signs". `1T0` is 9 − 3 |
| `CALC -6` | `0tT10` | the mirror of `1T0`, as in unit 3 |
| `HELLO` | a greeting, and 2026 as `10T10001` | a small program that came with the machine |
| `DIRR` | `Bad command or file name`, and a guess | the computer does not break; it tells you what it thinks you meant |

Let your child invent three sums and check them against the paper.

> **Try it.** The yes-maybe-no helpers from unit 6 are on the machine too. Type `CALC "1 & 0"` for the careful one (the smaller) and `CALC "1 | 0"` for the hopeful one (the larger). Use quotation marks, because the signs `&` and `|` mean something else to the computer unless they are quoted. The machine says `decimal 0` and `decimal 1`: *yes* and *maybe* gives *maybe* (careful) and *yes* (hopeful), as on your cards.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Nothing happens when typing | The screen has not got the keyboard yet | Click on the black screen once |
| `Bad command or file name` | A typing mistake | Read what the machine guessed; try again |
| Letters of the wrong case | They do not matter | `calc` and `CALC` are the same |
| The page shows many other views | There is much to see | Ignore them for now: only the **Screen** matters |
| The child wants to try everything | Wonderful | Allow `HELP` and `DIR`. Ask your child to stay away from `DEL`: nothing can harm your real computer, but the files of the simulated disk are gone when deleted. The **Files** view of the page can back up drive C first (**Back up**) and put it back (**Restore**) |

## How to see that it was understood

Ask your child to find out, with the machine, what 8 + 5 is in signs, without telling how. If they type `CALC 8 + 5` and read `0t111` they have it. (8 + 5 = 13, and 13 is 9 + 3 + 1.)

**Next:** [worksheet 9](09-meet-the-machine-worksheet.md), then [unit 10, the first program](10-first-program.md).
