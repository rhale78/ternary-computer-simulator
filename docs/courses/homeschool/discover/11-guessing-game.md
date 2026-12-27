# Unit 11: A guessing game

**Level:** Start (8 to 11).
**Time:** about 50 minutes, then 15 minutes for the worksheet.
**You need:** unit 10 done; 27 small cards for the paper game.
**You will have:** a child who has played a game with three answers, written one in BASIC, and found out how to guess in as few tries as possible.

```mermaid
flowchart TD
    S[The computer has a secret number] --> G[You guess]
    G --> C{Compare}
    C -- too small --> G
    C -- too big --> G
    C -- right --> W[You win]
```

*Figure 1: The guessing game has three answers: too small, too big, right.*

## The aim

A decision with **three** outcomes is the heart of this machine, and it is also the heart of a guessing game. Your child writes the game and finds a clever way to win.

## First on paper: 27 cards, three questions

1. Write the numbers 1 to 27 on cards. Lay them in three piles of nine, in order: 1 to 9, 10 to 18, 19 to 27.
2. Ask your child to think of one card and say only **which pile** it is in. Now deal that pile into three piles of three. Ask again. Then again.
3. After three questions only one card is left. Say: "Three questions with three answers each: 3 × 3 × 3 = 27. That is why the weights of unit 1 are 1, 3, 9 and 27."
4. Try it again with 81 cards and four questions if you want a longer game.

This is how a ternary question works: every answer cuts the number of choices into **thirds**.

## Then on the computer

The program asks for guesses and says "too small", "too big", or "yes". The secret is 7, so that the example is short. Type it with `EDIT SEVEN.BAS` and F5:

```basic
' SEVEN.BAS - I am thinking of a number from 1 to 10
secret = 7
DO
  INPUT "Your guess"; guess
  IF guess < secret THEN PRINT "Too small."
  IF guess > secret THEN PRINT "Too big."
LOOP UNTIL guess = secret
PRINT "Yes! It was"; secret
```

A real run with the guesses 3, 9 and 7 (they came from a file, so they do not show; on your screen you will see what you typed):

```text
H:\>BASIC SEVEN.BAS < G.TXT
Your guess? Too small.
Your guess? Too big.
Your guess? Yes! It was 7
```

| Line | What it does |
|---|---|
| `secret = 7` | puts 7 into a box called `secret` |
| `DO ... LOOP UNTIL guess = secret` | does the lines between again and again, until the guess is right |
| `IF guess < secret THEN ...` | does the part after `THEN` only when the test is true |

Next, change the program. A good idea: let the machine choose by chance. The sample `C:\SAMPLES\GUESS.BAS` does that, with the numbers from 1 to 100. Run it with `BASIC C:\SAMPLES\GUESS.BAS`. A comment at its top says that seven questions are always enough for 1 to 100. That is because 2 × 2 × 2 × 2 × 2 × 2 × 2 = 128.

> **Compare with binary.** The best guessing strategy halves the numbers left: that works with two answers, "too small" and "too big". With the three answers of unit 6 it is no better here, because "right" ends the game. But with 27 cards and the question "which pile?" all three answers split the cards, and three questions are enough. How well two-way and three-way questions work depends on the game.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The game never ends | The test says `guess = secret` but the guess is never equal (for example, a typing mistake in `secret`) | Press **Ctrl+C**. Read the line again |
| Guessing 1, 2, 3, 4... | It works, but it is slow | Ask: "What if the secret is 100? What is the best first guess?" (the middle) |
| `Too small` and `Too big` swapped | A mix-up of `<` and `>` | The small end of `<` points at the small side |

## How to see that it was understood

Ask: "The secret is a number from 1 to 10. What do you guess first, and why?" (5 or 6, the middle: whatever is said, the next guess halves the rest.)

**Next:** [worksheet 11](11-guessing-game-worksheet.md), then [unit 12, review and project](12-review-3-and-project.md).
