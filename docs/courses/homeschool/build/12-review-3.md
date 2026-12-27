# Unit 12: Review of units 9 to 11

**Level:** School (11 to 14).
**Time:** about 60 minutes: 30 for games, 30 for the test.
**You need:** the machine, worksheets 9 to 11.
**You will have:** a clear idea whether your teenager can write and read small BASIC programs.

```mermaid
flowchart LR
    A[Unit 9: boxes and loops] --> B[Unit 10: three ways]
    B --> C[Unit 11: an adder]
    C --> D{Unit 12: review}
    D -- ready --> E[Unit 13: the board]
    D -- not yet --> A
```

*Figure 1: The software half of Build.*

## Games (30 minutes)

| Game | How | What it checks |
|---|---|---|
| **Find the bug** | You hand over `ADD3.BAS` with one change (a `+` for a `-`, a wrong `STEP`). The first one to find it wins | all three |
| **Predict, then run** | You write a four-line program on paper. Your teenager says what it prints, you run it | unit 9 |
| **Three ways** | Write a function that has to answer "small", "medium" or "large" for a number. Use `BRANCH` where it fits and `IF` where not | unit 10 |
| **Race the adder** | Run `ADD3.BAS` and `CALC` for the same sums. They must agree | unit 11 |

## The test

[Test 3](12-review-3-test.md): 20 points, 30 minutes, on paper.

| Points | What to do |
|---|---|
| 16 to 20 | Go on to unit 13 |
| 11 to 15 | Write three small programs of your own choice and run them |
| 10 or fewer | Repeat unit 9 and unit 10 with new numbers |

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| Programs read as text and not as steps | Beginners' eyes see words | Go through each line with a finger and say the values of the boxes |
| A wrong `NEXT` | The loop variable is forgotten | Every `FOR` needs its `NEXT` |

## How to see that it was understood

Give a 6-line program that you did not show before and ask what it prints. If the answer is right, and the reason too, go on.

**Next:** [unit 13](13-a-walk-over-the-board.md).
