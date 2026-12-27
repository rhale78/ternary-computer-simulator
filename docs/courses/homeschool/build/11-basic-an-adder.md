# Unit 11: BASIC for builders, 3: an adder in software

**Level:** School (11 to 14).
**Time:** about 60 minutes, then 20 minutes for the worksheet.
**You need:** units 5, 9 and 10.
**You will have:** a teenager who has written the full adder as a BASIC program, and has seen that it gives the same answer as the machine's own `+`.

```mermaid
flowchart LR
    A[A and B] --> P[For each place: trit of A + trit of B + carry]
    P --> W[Write the trit, keep the carry]
    W --> P
    W --> T[Total]
```

*Figure 1: The program does with a loop what the hardware does with a row of adders.*

## The aim

Hardware and software do the same job in different ways. A row of full adders adds all places at once (with a ripple). A program adds one place after another. Your teenager sees both give the same answer, and why.

## What to say and do

1. Remind: a full adder takes the two trits and the carry in; total is −3 to 3; if the total is 2 or 3, write total − 3 and carry `1`; if it is −2 or −3, write total + 3 and carry `T`.
**2.** Type `TB ADD3.BAS` and enter the program. `TRIT(n, p)` is the trit of `n` at place `p`, counted from 0 at the right.

```basic
' ADD3.BAS - add two numbers trit by trit, the way the adder does it
INPUT "First number"; a
INPUT "Second number"; b
carry = 0
total = 0
weight = 1
FOR place = 0 TO 5
  x = TRIT(a, place) + TRIT(b, place) + carry
  IF x > 1 THEN
    carry = 1
    x = x - 3
  ELSEIF x < -1 THEN
    carry = -1
    x = x + 3
  ELSE
    carry = 0
  END IF
  PRINT "place"; place; "  trit"; x; "  carry"; carry
  total = total + x * weight
  weight = weight * 3
NEXT place
PRINT "Trit by trit:"; total; "  The machine says:"; a + b
```

**3.** Run it with 25 and 38, the same numbers as the `ADDER` program of unit 5. Here the answers came from a file, so they do not show; on your screen you type them:

```text
H:\>BASIC ADD3.BAS < N.TXT
First number? Second number? place 0   trit 0   carry 0
place 1   trit 0   carry 0
place 2   trit 1   carry 0
place 3   trit-1   carry 1
place 4   trit 1   carry 0
place 5   trit 0   carry 0
Trit by trit: 63   The machine says: 63
H:\>
```

Compare the trits with the table of `ADDER 25 38` in [unit 5](05-full-adder.md): place 0 (the weight 1) is `0`, place 2 (the weight 9) is `1`, place 3 (27) is `-1`, place 4 (81) is `1`. The same sum, the same carries.
4. Try negative numbers: `-7` and `4`. Check the answer by hand.
5. Ask: "What happens if the numbers have more than six trits?" The loop stops at place 5 and the answer is wrong. Change `5` to `10` and try again with 1000 and 2000. (A number of 6 trits holds up to 364, so 1000 needs 7.)
6. Ask which is faster, hardware or software. Hardware: the adders work at once and the carry ripples. Software: one place at a time. This is why a processor has an adder in it, and a program calls `+`.

> **Compare with binary.** The same program works for binary with `2` for `3` and bits for trits, and it needs no negative carry: binary has no `T`. Ternary needs one more case in the `IF` (the `-1` carry) and has fewer places for the same number: a smaller loop.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The answers differ for big numbers | The loop is too short | Make `FOR place = 0 TO 5` longer |
| `carry` stays 1 forever | The `ELSE` is missing | Check the three ways of the `IF` |
| `TRIT` is unknown | A typing mistake | The name is `TRIT` with two numbers in brackets |

## How to see that it was understood

Ask: "If I give 40 and 1, what are the carries?" Place 0: 1 + 1 = 2 → write `T`, carry 1. Let them run it and see.

**Next:** [worksheet 11](11-basic-an-adder-worksheet.md), then [unit 12, review](12-review-3.md).
