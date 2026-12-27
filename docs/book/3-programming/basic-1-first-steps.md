# BASIC 1: first steps

**Level:** Start (age 8 to 11), with a "Look closer" box in each section for School (12 to 17).
**You need:** that you can start the TERN-1 and type at the prompt ([chapter 1](../2-using/01-start-the-machine.md), [chapter 4](../2-using/04-the-prompt.md)). Nothing else.

BASIC is the easiest language on the TERN-1. You type a line, and the computer does what the line says. This chapter makes four small programs. Every program here was typed into the real machine, and the output shown is what the machine printed.

## 1. The first program

BASIC lives in `C:\BIN\BASIC.EXE`. Type `BASIC` at the prompt and you are in BASIC. Try this:

```text
C:\>BASIC
```

Then, at the BASIC prompt, type:

```text
PRINT 6 * 7
```

The machine answers:

```text
 42
```

`PRINT` means "show this on the screen". The star means "times". BASIC worked out 6 times 7 for you.

Look closer: the space in front of the 42 is where a minus sign would go. Numbers in BASIC always leave room for their sign, because in balanced ternary a number may well be negative.

## 2. A program in a file

A program is a list of lines. You write it in the editor (`EDIT HELLO1.BAS`, see [chapter 6](../2-using/06-edit.md)), save it, and run it with `BASIC HELLO1.BAS`.

Here is the whole of `HELLO1.BAS`:

```basic
' HELLO1.BAS - the first BASIC program
PRINT "Hello! What is your name?"
INPUT name$
PRINT "Nice to meet you, "; name$; "."
PRINT "Your name has"; LEN(name$); "letters."
```

Run it and type `Ada`:

```text
H:\>BASIC HELLO1.BAS
Hello! What is your name?
? Ada
Nice to meet you, Ada.
Your name has 3 letters.
```

What happened, line by line:

| Line | What it does |
|---|---|
| `' HELLO1.BAS ...` | An apostrophe starts a comment. The computer skips it. It is a note for people. |
| `PRINT "Hello! ..."` | Shows the words between the quotation marks. |
| `INPUT name$` | Stops, shows `?`, waits for you to type and press Enter. What you type goes into the box called `name$`. |
| `PRINT "Nice to meet you, "; name$; "."` | The semicolons glue the pieces together. `name$` is replaced by what is in the box. |
| `LEN(name$)` | How many letters are in the box. |

A **variable** is a box with a name. The `$` at the end of a name means the box holds text. A box without `$` holds a number.

Look closer: `PRINT "Your name has"; LEN(name$); "letters."` prints a space before the number 3 (the place for its sign) and one after it. That is why the output has single spaces and not none.

## 3. Doing things again and again

Computers are good at boring work. A `FOR` loop counts for you. A `WHILE` loop goes on as long as something is true. An `IF` chooses.

```basic
' COUNT1.BAS - loops and decisions
FOR i = 1 TO 10
  IF i MOD 2 = 0 THEN
    PRINT i; "is even"
  ELSE
    PRINT i; "is odd"
  END IF
NEXT i
total = 0
n = 1
WHILE n <= 100
  total = total + n
  n = n + 1
WEND
PRINT "The sum of 1 to 100 is"; total
```

Output:

```text
H:\>BASIC COUNT1.BAS
 1 is odd
 2 is even
 3 is odd
 4 is even
 5 is odd
 6 is even
 7 is odd
 8 is even
 9 is odd
 10 is even
The sum of 1 to 100 is 5050
```

`i MOD 2` is what is left over when you divide `i` by 2: 0 for an even number, 1 for an odd one. The second half adds 1 + 2 + 3 + ... + 100 one number at a time. A famous story says a boy called Gauss did this sum in his head: 50 pairs, each pair making 101, so 50 times 101 is 5050. The computer got the same answer the slow way.

Look closer: `total = total + n` looks wrong in mathematics. In a program the `=` means "put into the box". The new value of `total` is the old value plus `n`.

## 4. Numbers and text: a few tries

Type these at the BASIC prompt, or put them in a file. They are the real results.

```basic
PRINT 7 MOD 3; -7 MOD 3
PRINT 2 ^ 10
PRINT 10 / 4
PRINT 10 \ 4
PRINT LEN("ternary"); LEFT$("ternary", 3); MID$("ternary", 2, 3); UCASE$("tern")
PRINT ABS(-4); SGN(-9); INT(2.7); SQR(81)
PRINT 1 / 3
```

```text
 1 -1
 1024
 2.5
 2
 7 terernTERN
 4 -1  2  9
 0.3333333333
```

- `/` is ordinary division and gives a fraction. `\` is whole-number division and throws the rest away.
- `-7 MOD 3` is -1, not 2. The leftover has the sign of the number you started with.
- `LEFT$("ternary", 3)` is the first three letters, `MID$("ternary", 2, 3)` is three letters from the second one on.
- `SGN` gives -1, 0 or 1 for a negative, zero or positive number. Ternary computers like that: it is exactly one trit.

## 5. True and false are -1 and 1

This is the first place where BASIC on the TERN-1 is not like other BASICs. On a binary machine, "false" is 0. Here the three-valued trit gives a natural pair, and the machine uses **-1 for false and 1 for true**.

```basic
PRINT 1 = 1; 1 = 2
PRINT 5 > 3
PRINT NOT 1; NOT 0; NOT -1
PRINT 1 AND -1; 1 OR -1; 1 XOR 1
```

```text
 1 -1
 1
-1  0  1
-1  1 -1
```

- `1 = 1` is true, which is 1. `1 = 2` is false, which is -1.
- `NOT` turns each trit around: `NOT 1` is -1, `NOT -1` is 1, and `NOT 0` stays 0 ("unknown").
- `AND` takes the smaller trit, `OR` the larger one. `1 AND -1` is -1; `1 OR -1` is 1.
- `XOR` adds trits and wraps around: `1 XOR 1` is -1.

An `IF` takes a number as "true" when it is **above 0**. So `IF 5 THEN` is true, and `IF 0 THEN` and `IF -1 THEN` are both not. A program that only ever uses real comparisons never needs to think about this. The next chapter uses the middle value, zero, on purpose.

## 6. When something goes wrong

| What you typed | What the machine says | What to do |
|---|---|---|
| `PRNT "Hi"` on line 5 | `Line 5: I do not know the statement PRNT`, then the line with a `^` under the place | fix the spelling. Nothing of the program runs: BASIC checks the whole file first |
| `DECLARE FUNCTION f(n)`, but there is no `FUNCTION f` | `Line 1: There is no SUB or FUNCTION F in this program` | write the `FUNCTION`, or take the `DECLARE` line out |
| `BASIC NOFILE.BAS` | `I cannot open NOFILE.BAS: File not found` | check the drive: is the file on `H:` or `C:`? |

BASIC does not need `DECLARE` (common in older QBasic programs), but it accepts it. The reference page [BASIC](../../os/basic.md#what-is-different-from-other-basics) lists what is different from other BASICs.

## Exercises

1. What does `PRINT 3 + 4 * 2` show? (Which is done first?)
2. In `COUNT1.BAS`, what must change to add up 1 to 10 instead of 1 to 100? What is the answer?
3. `PRINT -7 MOD 3` shows -1. What does `PRINT 7 MOD 3` show, and why do the two differ?
4. What does `PRINT 1 AND 1; 1 OR -1; NOT 0` show?
5. Write down, without running it, what `FOR i = 3 TO 1 STEP -1: PRINT i; : NEXT` prints.

**Answers**

1. `11`. Times is done before plus. The line shows ` 11`.
2. Change `100` to `10` in the `WHILE n <= 100` line. The answer is 55 (1 + 2 + ... + 10: five pairs, each making 11).
3. ` 1`. The leftover keeps the sign of the first number: positive 7 leaves +1, negative -7 leaves -1.
4. ` 1  1  0`. `1 AND 1` is 1, `1 OR -1` is 1 (the larger trit), and `NOT 0` is 0.
5. ` 3  2  1` on one line (the semicolon keeps the numbers on the same line, and each number has a space for its sign).

Next: [BASIC 2: going deeper](basic-2-deeper.md).
