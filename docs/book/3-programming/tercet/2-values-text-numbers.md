# Tercet 2: values, text and numbers

**Level:** School (12 to 17), with College boxes. You can read it with only [chapter 1](1-first-steps.md) behind you.
**You need:** the first chapter; for the trits, [Part 1, chapters 1 to 3](../../1-counting/README.md) help.
**You will have:** the types of Tercet and their limits; balanced ternary numbers written and taken apart in a program; sums that come out exactly; and a clear view of where Tercet and Python give different answers, and why.

A **type** says what kind of thing a value is: a whole number, a text, a truth. Tercet finds most types by itself (`let x = 5` is an `int`), but it knows them, and it checks them *before* the program runs. That is the first big difference from Python.

| Type | Holds | Written |
|---|---|---|
| `int` | a whole number, -193,710,244 to 193,710,244 | `42`, `1_000`, `0t+0-`, `0x2A` |
| `tryte`, `trit` | -9,841 to 9,841, and -1, 0, 1 | like an int |
| `real` | a number with a point, about six digits | `2.5`, `1e6` |
| `decimal` | exact, twelve digits, four behind the point | `19.99d` |
| `truth` | `yes`, `no`, `maybe` | |
| `text` | letters | `"..."` |

Every program here was run on the machine, and every Python program with Python 3.12. The output stands under each.

## 1. Whole numbers

```tercet
say 7 + 5, 7 - 5, 7 * 5, 7 / 5, 7 // 5, 7 % 5, 2 ** 10
say -17 // 5, -17 % 5
say 17 // -5, 17 % -5
let a = -17
let b = 5
say a // b * b + a % b
```

```text
12 2 35 1.4 1 2 1024
-3 -2
-3 2
-17
```

`/` gives a real number (1.4), `//` only the whole part (1), `%` what is left (2), `**` the power. Both languages agree on positive numbers. They disagree on negative ones:

```python
print(7 + 5, 7 - 5, 7 * 5, 7 / 5, 7 // 5, 7 % 5, 2 ** 10)
print(-17 // 5, -17 % 5)
print(17 // -5, 17 % -5)
a = -17
b = 5
print(a // b * b + a % b)
```

```text
12 2 35 1.4 1 2 1024
-4 3
-4 -3
-17
```

Python **rounds down**: `-17 // 5` is -4, and `-17 % 5` is 3. Tercet **cuts off** what is behind the point: -3, and a rest of -2, with the sign of the number that was divided. Both keep the law `a // b * b + a % b = a` (the last line). Tercet does it as the T18 instruction DIV does, so one instruction does it.

### The numbers end somewhere

An `int` is one word of 18 trits. It has 3^18 = 387,420,489 values, from -193,710,244 to +193,710,244, and it goes round at the end, like a clock:

```tercet
let top = 193_710_244
say top
say top + 1
say -top - 1
say 3 ** 18
say 2 ** 20 * 2 ** 20
```

```text
193710244
-193710244
193710244
0
12279994
```

One more than the highest number is the lowest. `3 ** 18` is 387,420,489, which is one full turn of the clock, so it comes back to **0**. Python has no end:

```python
top = 193_710_244
print(top)
print(top + 1)
print(3 ** 18)
print(2 ** 100)
```

```text
193710244
193710245
387420489
1267650600228229401496703205376
```

*Look closer.* Python's `int` grows as large as the memory allows, and that is better for most purposes. A Tercet `int` stops at 193,710,244 and then starts again at the other end. A program that needs large numbers has to say so with `big`, which has as many digits as it needs and is slower; for money there is `decimal` (section 5). A real run:

```text
H:\>TCT /R BIGT.TCT
1267650600228229401496703205376
376
123456789013
25! = 15511210043330985984000000
int stops at -193710244
```

The program is five lines: `big(2) ** 100`, its remainder `% 1000`, a `big` made from a text and one added, the product of the numbers 1 to 25 in a loop, and `193710244 + 1` as a plain `int`. The sample `GRAINS` ([the tour](../samples.md#birthday-and-grains-two-tercet-samples)) counts the grains of a chess board with it. In Python every `int` does this without being asked, and that is the better design for most programs. Tercet keeps its `int` as one word because the machine works with words, and a word is fast.

## 2. Writing a number in trits

A number in the program can be written in balanced ternary with `0t` in front, and `+`, `0` and `-` for the three digits. The lowest trit is on the right.

```tercet
say 0t+0-, 0t+++, 0t---, 0x2A, 1_000_000
say 0t+0- = 8, 0t1 = 1
```

```text
8 13 -13 42 1000000
yes yes
```

`0t+0-` is 9 + 0 - 1 = 8. `0t+++` is 9 + 3 + 1 = 13, the highest number of three trits, and `0t---` is -13. Underlines in a number (`1_000_000`) are for the eyes, and `0x2A` is hexadecimal, for the people who need it.

## 3. The trits of a number

On a binary computer, `n[3]` would be a bit. Here it is a **trit** (a number, -1, 0 or 1). `n[0]` is the lowest, and `trits(n)` goes over all eighteen:

```tercet
let n = 0t+0-
say n, n[0], n[1], n[2], n[3]
for t in trits(n)
    write t, ""
end for
say
```

```text
8 -1 0 1 0
-1 0 1 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0
```

8 is `0t+0-`: trit 0 is -1, trit 1 is 0, trit 2 is +1, and all above are 0. With this you can write the balanced ternary form of any number, with `T` for minus:

```tercet
# a number as balanced ternary text: 1, 0 and T for minus
fun balanced(n: int) -> text
    if n = 0 then return "0"
    var s = ""
    var started = no
    for i in 17..0 by -1
        let t = n[i]
        if t <> 0 then started = yes
        if started
            s += match t
                - "T"
                0 "0"
                + "1"
            end match
        end if
    end for
    return s
end fun
for n in [0, 1, 2, 3, 8, 100, -7, 193_710_244]
    say "{n:4} {balanced(n)}"
end for
```

```text
   0 0
   1 1
   2 1T
   3 10
   8 10T
 100 11T01
  -7 T1T
193710244 111111111111111111
```

Look at 8: `10T` is 9 - 1. And 100 is `11T01`: 81 + 27 - 9 + 0 + 1. Python has nothing like `n[i]` for trits. It has to calculate them:

```python
def balanced(n):
    if n == 0:
        return "0"
    digits = ""
    while n != 0:
        r = n % 3
        if r == 0:
            d = "0"
        elif r == 1:
            d = "1"
            n -= 1
        else:
            d = "T"
            n += 1
        digits = d + digits
        n //= 3
    return digits

for n in [0, 1, 2, 3, 8, 100, -7, 193_710_244]:
    print(f"{n:4} {balanced(n)}")
```

```text
   0 0
   1 1
   2 1T
   3 10
   8 10T
 100 11T01
  -7 T1T
193710244 111111111111111111
```

The work is in the `while` loop, with a `%` and a correction for the digit 2. In Tercet the number already is trits, and `n[i]` asks for one of them.

## 4. Smaller numbers, and mistakes found early

A `tryte` is nine trits: -9,841 to 9,841. A `trit` is one. They are useful for packed data and for talking to hardware ([chapter 8](8-the-machine.md)). A number that does not fit is a mistake, and it is found at the earliest moment possible. If it is written in the program, before the program starts:

```tercet
let t: tryte = 9842
```

```text
TRYERR.TCT(1): error: 9842 does not fit into a tryte, which goes from -9841 to 9841
```

If it is worked out later, while the program runs, and the program can catch it ([chapter 5](5-functions-and-errors.md)):

```tercet
let small: tryte = 9841
let t: trit = -1
say small, t, small + 1
try
    let big = tryte(20000)
    say big
catch e
    say "No:", e
end try
```

```text
9841 -1 9842
No: 20000 does not fit into a tryte
```

The first line it printed shows that `small + 1` is 9842: arithmetic is done as an `int`, and only a store into a `tryte` is checked.

## 5. Numbers with a point: real and decimal

A `real` is a floating point number with 14 trits of mantissa, which is about six digits. It is fast, and it is not exact:

```tercet
say 0.1 + 0.2
say 0.1 + 0.2 = 0.3
say 1.0 / 3.0
say sqrt(2.0)
say 1e6, 1e6 + 0.1, 2.5 * 4
var r = 0.0
for i in 1..10
    r += 0.1
end for
say r, r = 1.0
```

```text
0.3
yes
0.333333
1.41421
1e+06 1e+06 9.99999
0.999999 no
```

Everything is rounded to six digits when it is written, so `0.1 + 0.2` looks like `0.3`. A real is **base three**: it can hold sums of powers of three exactly (`1.0 / 3.0` is one trit and exact), and it cannot hold 0.1, 0.5 or 2.5, whose denominators have a 2 or a 5 in them. Python's float has the same trouble in base two, with 0.1:

```python
print(0.1 + 0.2)
print(0.1 + 0.2 == 0.3)
print(0.5 + 0.5 == 1.0)
print(2.5 * 4 == 10.0)
r = 0.0
for i in range(10):
    r += 0.1
print(r, r == 1.0)
```

```text
0.30000000000000004
False
True
True
0.9999999999999999 False
```

The two languages fail on different numbers. `0.1 + 0.2 = 0.3` is `yes` in Tercet and `False` in Python; `2.5 * 4 == 10` is `True` in Python and `no` in Tercet. Whether two reals that should be equal are equal is luck in both. This is the line of a Tercet program that shows it:

```tercet
say "0.5 + 0.5 = 1.0 ", 0.5 + 0.5 = 1.0
say "0.1 + 0.2 = 0.3 ", 0.1 + 0.2 = 0.3
say "0.5 * 3.0 = 1.5 ", 0.5 * 3.0 = 1.5
say "2.5 * 4.0 = 10.0", 2.5 * 4.0 = 10.0
say 2.5 * 4.0
```

```text
0.5 + 0.5 = 1.0  yes
0.1 + 0.2 = 0.3  yes
0.5 * 3.0 = 1.5  yes
2.5 * 4.0 = 10.0 no
9.99999
```

The rule that comes out of this is the old one: **never ask whether two reals are equal, and never use a real for money.**

For money there is `decimal`: twelve decimal digits, four of them behind the point, **exact**. It adds with the decimal adjust instruction of the T18 (DAA), so there is no rounding at all:

```tercet
say 0.10d + 0.20d, 0.10d + 0.20d = 0.30d
var total = 0.00d
for i in 1..10
    total += 0.10d
end for
say total, total = 1.00d
let price = 19.99d
say price * 3, price - 0.04d, -price
say sum([1.10d, 2.20d, 3.30d])
say price > 19.98d, int(price), text(price)
say 12 / 5, 1 / 3
```

```text
0.30 yes
1.00 yes
59.97 19.95 -19.99
6.60
yes 19 19.99
2.4 0.333333
```

Ten times ten cents is exactly one. A decimal is written with a `d` behind it. `int(price)` cuts it to `19`, and `text(price)` turns it into text. A decimal that has too many digits is a mistake that the translator sees:

```tercet
let big = 99_999_999.9999d
say big
say big + 0.0001d
```

```text
99999999.9999
DEC2.TCT(3): error: this is too large for a decimal, which has eight digits in front of the point
```

(The last line of `DEC`, `12 / 5` and `1 / 3`, has no decimals: two ints divided with `/` give a real.)

Python's answer for exact numbers is the `decimal` module:

```python
from decimal import Decimal

print(Decimal("0.10") + Decimal("0.20"), Decimal("0.10") + Decimal("0.20") == Decimal("0.30"))
total = Decimal("0.00")
for i in range(10):
    total += Decimal("0.10")
print(total, total == Decimal("1.00"))
price = Decimal("19.99")
print(price * 3, price - Decimal("0.04"), -price)
print(sum([Decimal("1.10"), Decimal("2.20"), Decimal("3.30")]))
```

```text
0.30 True
1.00 True
59.97 19.95 -19.99
6.60
```

Python's `Decimal` goes much further (28 digits by default, and you can ask for more), and it takes a *text* as its input, so that `0.1` as a float cannot enter by the back door. Tercet's `19.99d` is a decimal from the first moment. Where Python is clearly better: more digits, division, rounding rules and a whole library of them. Tercet's decimal is for sums, differences and comparisons of money.

## 6. Changing one type into another

A number becomes a real or a decimal by itself when needed. Every other change is asked for, with the name of the type as a function:

```tercet
let down = -2.5
say int(2.7), int(down), round(2.7), round(3.2)
say floor(down), ceil(down), floor(2.5), ceil(2.5)
say real(3) / 2, text(42) + "!", "42".to_int(), "x".to_int(), "2.5".to_real()
say abs(-4), sign(-4), sign(0), min(3, 9), max(3, 9)
```

```text
2 -2 3 3
-3 -2 2 3
1.5 42! 42 nothing 2.5
4 -1 0 3 9
```

`int(2.7)` cuts off: 2, and `int(down)` (which is -2.5) is -2. `round` goes to the nearest whole number, `floor` down, `ceil` up. `"42".to_int()` turns a text into a number, and `"x".to_int()` is `nothing` ([chapter 3](3-choices-and-loops.md) tells what to do with that).

```python
import math

down = -2.5
print(int(2.7), int(down), round(2.7), round(3.2))
print(math.floor(down), math.ceil(down), math.floor(2.5), math.ceil(2.5))
print(3 / 2, str(42) + "!", int("42"), float("2.5"))
print(abs(-4), (-4 > 0) - (-4 < 0), min(3, 9), max(3, 9))
```

```text
2 -2 3 3
-3 -2 2 3
1.5 42! 42 2.5
4 -1 3 9
```

Python: the same functions with other names (`math.floor`), and `int("x")` is an error, while Tercet gives `nothing`. Tercet has `sign`; Python has no built-in function for it (the program above uses a comparison trick).

## 7. Text

A text is a row of characters. It is written in quotation marks, and braces take a value into it. A text **never changes**: you make a new one. Places count from 0, negative places from the end, and `1..3` means both ends are in.

```tercet
let s = "banana"
say s.length, s[0], s[-1], s[1..3], s.find("nan"), s.find("x")
say s.upper(), s.replace("an", "AN"), s + "!", s.repeat(2)
say "a,b,c".split(","), "  hi  ".trim() + "|", "Hello".lower()
say s.starts("ban"), s.ends("x"), s.length > 3
say ["x", "y", "z"].join("-")
let price = 7.5
let who = "Ada"
say "It costs {price:8.2} or {price * 2}."
say "{42:6}|{who:6}|{-1:4}|"
say "a brace {{ is written twice"
say "A".code(), char(66)
```

```text
6 b a ana 2 nothing
BANANA bANANa banana! bananabanana
["a", "b", "c"] hi| hello
yes no yes
x-y-z
It costs     7.50 or 15.
    42|Ada   |  -1|
a brace { is written twice
65 B
```

`{price:8.2}` means: eight places wide, two behind the point. `{{` is a single brace. The text functions are `upper`, `lower`, `trim`, `split`, `replace`, `repeat`, `find`, `starts`, `ends`, and `join` of a list.

`s.find("x")` is `nothing` when the text is not found. Python gives -1, which is a number like any other, and a common cause of mistakes.

```python
s = "banana"
print(len(s), s[0], s[-1], s[1:4], s.find("nan"), s.find("x"))
print(s.upper(), s.replace("an", "AN"), s + "!", s * 2)
print("a,b,c".split(","), "  hi  ".strip() + "|", "Hello".lower())
print(s.startswith("ban"), s.endswith("x"), len(s) > 3)
print("-".join(["x", "y", "z"]))
price = 7.5
who = "Ada"
print(f"It costs {price:8.2f} or {price * 2}.")
print(f"{42:6}|{who:6}|{-1:4}|")
print(f"a brace {{ is written twice")
print(ord("A"), chr(66))
```

```text
6 b a ana 2 -1
BANANA bANANa banana! bananabanana
['a', 'b', 'c'] hi| hello
True False True
x-y-z
It costs     7.50 or 15.0.
    42|Ada   |  -1|
a brace { is written twice
65 B
```

The differences in the output: Python's `s[1:4]` stops before the 4, `1..3` does not; `{price * 2}` is `15.0` in Python and `15` in Tercet; and Python's `f"{price:8.2f}"` needs an `f` (for float). In Tercet the width and the places do not need to say what kind of number it is.

Three mistakes with text, and what they say. In Tercet each is caught before the program runs, except the place, which is a mistake at run time:

```tercet
let s = "banana"
s[0] = "B"
```

```text
TXTERR1.TCT(2): error: a text cannot be changed; make a new one
```

```tercet
let age = 10
say "I am " + age
```

```text
TXTERR2.TCT(2): error: '+' needs two texts, found text and int; values go into a text with "{x}"
```

```tercet
let s = "abc"
say s[7]
```

```text
TXTERR3.TCT(2): error: place 7 is outside of a text with length 3
```

Python finds the same mistakes, one at a time, when the program reaches them:

```python
s = "banana"
s[0] = "B"
```

```text
TypeError: 'str' object does not support item assignment
```

```python
age = 10
print("I am " + age)
```

```text
TypeError: can only concatenate str (not "int") to str
```

*Look closer.* "Found before the program runs" is the idea behind the types. In a program with 10,000 lines, the Python mistake sits in a line that may run once a year. The Tercet one stops the program from being made at all.

A number can also be turned into **bytes** for a file of a binary computer (`bytes(4660, "u2")`): see [chapter 8](8-the-machine.md#bytes). A chain of calls can be written with the pipe `|>`: see [chapter 5](5-functions-and-errors.md#7-pipes-retry-and-tests).

## 8. Tritwise operators

The T18 can work on all trits of a number at once. Tercet has a sign for each of these instructions, and Python has none, because a binary computer has no trits.

```tercet
say 5 & -2, 5 | -2, 0t+-0 @ 0t++0, 0t+0 ^ 0t+-, ~5
say 5 << 2, 45 >> 2, 8 >> 1, agree(0t+-, 0t++)
```

```text
-4 7 6 -4 -5
45 5 3 3
```

| Sign | Does, trit by trit | Example |
|---|---|---|
| `&` | the smaller of two trits | `5 & -2` is -4 |
| `\|` | the larger | `5 \| -2` is 7 |
| `@` | the product | `0t+-0 @ 0t++0` is 6 |
| `^` | the sum, without carry | `0t+0 ^ 0t+-` is -4 |
| `~` | turn all signs | `~5` is -5 |
| `<<`, `>>` | move by trits (a factor of 3) | `5 << 2` is 45; `45 >> 2` is 5 |
| `agree(a, b)` | keep the trits where both are the same, else 0 | `agree(0t+-, 0t++)` is 3 |

`5` is `1TT`, and `-2` is `T1`: seen from below, the trits of 5 are -1, -1, +1 and those of -2 are +1, -1, 0. The smaller of each pair is -1, -1, 0, which is -3 - 1 = -4. Note that `>>` **rounds to the nearest**: `8 >> 1` is 3, because 8 / 3 is 2.67.

Python has the operators `&`, `|` and `^` for bits. They do something else, and would not work with a ternary number. To get the same in Python, you have to write the loop yourself (exercise 6).

## Exercises

1. *(School)* What does `say 7 // 2, 7 % 2, -7 // 2, -7 % 2` print? What would Python print?
2. *(School)* Write 20 in balanced ternary on paper, and check it in the machine with `say 0t...`.
3. *(School)* Why is `0.1 + 0.2 = 0.3` `yes` in Tercet and `False` in Python? Is Tercet's answer better?
4. *(College)* How many different `int` values are there? What is `3 ** 18` and why?
5. *(College)* Write `trit_sum(n)`, which adds the trits of `n`. What is `trit_sum(100)`?
6. *(College)* Write in Python a function `tritwise_min(a, b)` that does what `a & b` does in Tercet. Check it with `5` and `-2`.
7. *(Advanced)* A `decimal` has twelve digits, four behind the point. What is the highest value, and what happens to `99_999_999.9999d + 0.0001d`?

**Answers**

**1.** Tercet: `3 1 -3 -1`. Python: `3 1 -4 1`, because it rounds down.

```tercet
say 7 // 2, 7 % 2, -7 // 2, -7 % 2
```

```text
3 1 -3 -1
```

**2.** 20 = 27 - 9 + 3 - 1, so `1T1T` on paper. In a program the signs are written `+`, `0`, `-`, so it is `0t+-+-`. The machine says:

```tercet
say 0t+-+-
```

```text
20
```

**3.** Both write 0.1 and 0.2 as numbers that are slightly wrong, in different bases. In Python the two errors do not cancel and the sum is one step above 0.3; in Tercet the sum happens to round to the same 14-trit number as 0.3. That is luck. Neither is better: in both a real is not for money (`2.5 * 4 = 10.0` is `no` in Tercet, `True` in Python). Use `decimal`.

**4.** 3^18 = 387,420,489 values, from -193,710,244 to 193,710,244. `3 ** 18` is 387,420,489, exactly one full turn of the word, so it comes back to 0 (see `BIG` above).

**5.**

```tercet
fun trit_sum(n: int) -> int
    var total = 0
    for i in 0..17
        total += int(n[i])
    end for
    return total
end fun
say trit_sum(100), trit_sum(-7), trit_sum(193_710_244)
```

```text
2 -1 18
```

The trits of 100 are `11T01`, and 1 + 1 - 1 + 0 + 1 = 2. For -7 (`T1T`) the answer is -1, and for the largest `int`, 18 ones, it is 18.

**6.**

```python
def trits_of(n):
    """The 18 trits of n, lowest first, as -1, 0, 1."""
    result = []
    for i in range(18):
        r = n % 3
        if r == 2:
            r = -1
        result.append(r)
        n = (n - r) // 3
    return result

def tritwise_min(a, b):
    lowest_first = [min(x, y) for x, y in zip(trits_of(a), trits_of(b))]
    return sum(t * 3 ** i for i, t in enumerate(lowest_first))

print(tritwise_min(5, -2))
```

```text
-4
```

`5 & -2` is -4 in Tercet. The function needs a loop of eighteen steps; the T18 does it in one instruction.

**7.** The highest is 99,999,999.9999. When the sum is a constant, the translator says so (`DEC2` above). When it happens while the program runs, it is a mistake that can be caught ([chapter 5](5-functions-and-errors.md)):

```tercet
var d = 99_999_999.9999d
try
    d += 0.0001d
    say d
catch e
    say "Caught:", e
end try
```

```text
Caught: this is too large for a decimal, which has eight digits in front of the point
```

Next: [Tercet 3: choices and loops](3-choices-and-loops.md).
