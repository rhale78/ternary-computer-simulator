# Tercet 3: choices, loops and three-way answers

**Level:** School (12 to 17), with College boxes.
**You need:** [chapter 1](1-first-steps.md) and the types of [chapter 2](2-values-text-numbers.md).
**You will have:** `if`, `match` and the loops in every form; three-valued logic with its table; `nothing` and how Tercet makes you look at it before you use it; and Python's answer to each.

Every program here was run on the machine; the Python ones with Python 3.12.

## 1. `if`, `elif`, `else`

```tercet
fun describe(n: int) -> text
    if n > 0
        return "plus"
    elif n < 0
        return "minus"
    else
        return "zero"
    end if
end fun
say describe(5), describe(-5), describe(0)
if 3 > 2 then say "one line is enough"
let mood = if 3 > 2 then "glad" else "sad"
say mood
```

```text
plus minus zero
one line is enough
glad
```

A block ends with `end` and its kind (`end if`). A single statement can stand on one line with `then`. `if` is also a *value*: `if a then b else c` (Python: `b if a else c`).

```python
def describe(n):
    if n > 0:
        return "plus"
    elif n < 0:
        return "minus"
    else:
        return "zero"

print(describe(5), describe(-5), describe(0))
if 3 > 2:
    print("one line is enough")
mood = "glad" if 3 > 2 else "sad"
print(mood)
```

```text
plus minus zero
one line is enough
glad
```

Python ends a block with the left edge of the next line, Tercet with a word. The Python way is shorter; the Tercet way tells the translator where *you* thought the block ended, and a wrong `end` is a message with both lines (chapter 1, section 5). A missing indent in Python is a different program.

## 2. A truth has three values

`yes`, `no` and `maybe`. `and` is the **smaller** of two (when `no` is -1, `maybe` 0 and `yes` +1), `or` is the **larger**, and `not` turns the sign. This is the logic of Kleene, and the T18 does each of the three in one instruction. All nine pairs:

```tercet
let all = [yes, maybe, no]
for a in all
    for b in all
        say a, "and", b, "is", a and b, " | ", a, "or", b, "is", a or b
    end for
end for
for a in all
    say "not", a, "is", not a
end for
```

```text
yes and yes is yes  |  yes or yes is yes
yes and maybe is maybe  |  yes or maybe is yes
yes and no is no  |  yes or no is yes
maybe and yes is maybe  |  maybe or yes is yes
maybe and maybe is maybe  |  maybe or maybe is maybe
maybe and no is no  |  maybe or no is maybe
no and yes is no  |  no or yes is yes
no and maybe is no  |  no or maybe is maybe
no and no is no  |  no or no is no
not yes is no
not maybe is maybe
not no is yes
```

Read it with the numbers in your head: `yes and maybe` is the smaller of +1 and 0, so 0, maybe. `no and anything` is `no`, because -1 is the smallest. `yes or anything` is `yes`. And `not maybe` is `maybe`: minus nothing is nothing. [Part 6, chapter 3](../../6-deep/03-three-valued-logics.md) goes further into three-valued logics.

`if` has a part for each value:

```tercet
var door: truth = maybe
for i in 1..3
    if door
        say "open"
    maybe
        say "nobody has looked"
    else
        say "closed"
    end if
    door = match i
        1 yes
        else no
    end match
end for
```

```text
nobody has looked
open
closed
```

The first time round the door is `maybe`, and the part `maybe` runs. The order of the parts is fixed: `if`, `elif`, `maybe`, `else`. Without `maybe` that value goes to `else`. `while` goes on only for `yes`: `maybe` stops it.

```tercet
var door: truth = maybe
var rounds = 0
while door
    rounds += 1
    say "round", rounds
    door = no
end while
say "the loop ran", rounds, "times"
```

```text
the loop ran 0 times
```

### Python has two values and `None`

Python has `True`, `False`, and `None`, and `None` is falsy. A "three-valued" program has to be written with `None` standing for "I don't know", and the language works against you:

```python
print(True and None, None and True, None or True, None or False, not None)
if None:
    print("Python says yes")
else:
    print("Python says no")

# Kleene's logic on the numbers -1 (no), 0 (maybe) and 1 (yes) is min, max and negation:
def k_and(a, b): return min(a, b)
def k_or(a, b): return max(a, b)
def k_not(a): return -a
names = {1: "yes", 0: "maybe", -1: "no"}
for a in (1, 0, -1):
    for b in (1, 0, -1):
        print(names[a], "and", names[b], "is", names[k_and(a, b)], " | ", names[a], "or", names[b], "is", names[k_or(a, b)])
```

```text
None None True False True
Python says no
yes and yes is yes  |  yes or yes is yes
yes and maybe is maybe  |  yes or maybe is yes
yes and no is no  |  yes or no is yes
maybe and yes is maybe  |  maybe or yes is yes
maybe and maybe is maybe  |  maybe or maybe is maybe
maybe and no is no  |  maybe or no is maybe
no and yes is no  |  no or yes is yes
no and maybe is no  |  no or maybe is maybe
no and no is no  |  no or no is no
```

The first line: `None or False` is `False`, where Kleene says `maybe`; and `not None` is `True`, where Kleene says `maybe`. `if None` takes the false way. In the second half, the same table comes out only after the three values are numbers and `and` and `or` are rewritten as `min` and `max` by hand. That is the point of the chapter: the table is *one line of arithmetic on trits*, and on the T18 it is one instruction.

### The right side is looked at only when needed

`and` and `or` stop when the answer is clear. `no and x` is `no` and `x` is never worked out; `yes or x` the same. For `maybe and x`, the answer is not clear, so `x` is looked at (and it could still make it `no`):

```tercet
fun loud(name: text, answer: truth) -> truth
    say "  looked at", name
    return answer
end fun
say "no and ..."
say no and loud("b", yes)
say "yes or ..."
say yes or loud("b", no)
say "maybe and ..."
say maybe and loud("b", yes)
say "yes and ..."
say yes and loud("b", maybe)
```

```text
no and ...
no
yes or ...
yes
maybe and ...
  looked at b
maybe
yes and ...
  looked at b
maybe
```

The lines `looked at b` show which right sides were worked out. Python does the same with `and` and `or` and its three kinds of falsy values.

## 3. Nothing

A value that may be missing has a type with `?`. In Python every name can be `None` at any time, and the error comes when you use it. In Tercet the translator makes you **look first**:

```tercet
fun age_of(name: text) -> int?
    if name = "Ada" then return 36
    return nothing
end fun

let age = age_of("Bert")
if age is nothing
    say "nobody knows"
else
    say age + 1
end if
say age_of("Ada") ?? 0, age_of("Bert") ?? 0
say set(age_of("Ada")), set(age_of("Bert"))
class User
    let name: text
    var boss: User?
    new(name)
end class
let ada = User("Ada")
let bob = User("Bob")
bob.boss = ada
say bob.boss?.name, ada.boss?.name, ada.boss?.name ?? "-"
```

```text
nobody knows
36 0
yes no
Ada nothing -
```

`age_of` gives an `int?`: a number, or `nothing`. `age is nothing` asks. After the `else`, the translator knows that `age` is a number, so `age + 1` is allowed. `a ?? b` means "a, or b when a is nothing". `set(x)` is `x is not nothing`. The line `bob.boss?.name` goes through a boss that may be missing, and gives `nothing` instead of an error (Python has no such operator).

What Tercet does *not* allow, with the message:

```tercet
fun age_of(name: text) -> int?
    if name = "Ada" then return 36
    return nothing
end fun
let age = age_of("Bert")
say age + 1
```

```text
NOTERR.TCT(6): error: '+' cannot work with int?: it may be nothing; ask 'is nothing' first, or write ?? and another value
```

```tercet
fun age_of(name: text) -> int?
    if name = "Ada" then return 36
    return nothing
end fun
say age_of("Ada") = nothing
```

```text
NOTEQ.TCT(5): error: comparing with nothing always gives maybe; write x is nothing
```

(Why is `= nothing` a mistake? Because comparing with nothing would give `maybe`, which is not what anybody wants to ask; `is nothing` is the question.) The Python version of the first mistake happens when the program runs:

```python
def age_of(name):
    return 36 if name == "Ada" else None

age = age_of("Bert")
print(age + 1)
```

```text
TypeError: unsupported operand type(s) for +: 'NoneType' and 'int'
```

and the Python way of writing a default has a famous trap:

```python
from typing import Optional

def age_of(name: str) -> Optional[int]:
    if name == "Ada":
        return 36
    return None

age = age_of("Bert")
if age is None:
    print("nobody knows")
else:
    print(age + 1)
print(age_of("Ada") or 0, age_of("Bert") or 0)
print(0 or 5, None or 5)
```

```text
nobody knows
36 0
5 5
```

`age_of("Ada") or 0` works; `0 or 5` is **5**, because `0` is falsy too. In Tercet `??` only replaces `nothing`:

```tercet
fun look(n: int) -> int?
    if n < 0 then return nothing
    return n
end fun
say look(0) ?? 5, look(-1) ?? 5
```

```text
0 5
```

Python's `Optional[int]` and a checker such as mypy catch the first kind of mistake too, but only if you run the checker, and only if you wrote the types. In Tercet it cannot be switched off.

## 4. Loops

`for` goes over a range, a list, a map or a text. `1..4` has both ends; `by` gives the step; `break` leaves the loop, `continue` goes to the next round. `while` goes on while its condition is `yes`.

```tercet
for i in 1..4
    write i, ""
end for
say
for i in 10..1 by -3
    write i, ""
end for
say
for fruit in ["fig", "pear"]
    write fruit, ""
end for
say
for ch in "abc"
    write ch, "-"
end for
say
let ages = {"Ada": 36, "Bert": 41}
for (name, age) in ages
    write name, age, ""
end for
say
for i in 1..10
    if i % 2 = 0 then continue
    if i > 7 then break
    write i, ""
end for
say
var n = 27
var steps = 0
while n <> 1
    n = if n % 2 = 0 then n // 2 else 3 * n + 1
    steps += 1
end while
say "27 takes", steps, "steps"
```

```text
1 2 3 4
10 7 4 1
fig pear
a -b -c -
Ada 36 Bert 41
1 3 5 7
27 takes 111 steps
```

The last lines are the Collatz problem: 27 takes 111 steps to come to 1. In Python:

```python
for i in range(1, 5):
    print(i, end=" ")
print()
for i in range(10, 0, -3):
    print(i, end=" ")
print()
for fruit in ["fig", "pear"]:
    print(fruit, end=" ")
print()
for ch in "abc":
    print(ch, end="-")
print()
ages = {"Ada": 36, "Bert": 41}
for name, age in ages.items():
    print(name, age, end=" ")
print()
for i in range(1, 11):
    if i % 2 == 0:
        continue
    if i > 7:
        break
    print(i, end=" ")
print()
n = 27
steps = 0
while n != 1:
    n = n // 2 if n % 2 == 0 else 3 * n + 1
    steps += 1
print("27 takes", steps, "steps")
```

```text
1 2 3 4
10 7 4 1
fig pear
a-b-c-
Ada 36 Bert 41
1 3 5 7
27 takes 111 steps
```

Almost the same. The differences: Tercet's `1..4` includes the 4, and `for (name, age) in ages` takes a pair out of a map without a method (`ages.items()` in Python); and in Python `print(..., end=" ")` stands where Tercet has `write`.

## 5. `match`

`match` looks at one value and has an arm for each case. An arm begins with a value, several values with commas, a range (`4..9`), a text, `where` and a condition, or `else`.

```tercet
fun word(n: int) -> text = match n
    0 "nothing"
    1, 2, 3 "a few"
    4..9 "some"
    where n < 0 "less than nothing"
    else "many"
end match
for n in [0, 2, 7, 50, -1]
    write word(n), "/ "
end for
say
fun colour(name: text) -> int = match name
    "red" 0t+--
    "green" 0t-+-
    "blue" 0t--+
    else 0t000
end match
say colour("green"), colour("grey")
match 3 <=> 5
    - say "less"
    0 say "equal"
    + say "more"
end match
match "apple" <=> "pear"
    - say "apple comes first"
    0 say "the same word"
    + say "pear comes first"
end match
for age in [4, 15, 40]
    match age
        0..12 say age, "child"
        13..19 say age, "teenager"
        else say age, "grown up"
    end match
end for
```

```text
nothing / a few / some / many / less than nothing /
-7 0
less
apple comes first
4 child
15 teenager
40 grown up
```

As a *value* (`fun word(n) = match n ...`), `match` must have an arm for every case, and the translator says it:

```tercet
fun f(n: int) -> text = match n
    0 "zero"
    1 "one"
end match
```

```text
MATCHERR.TCT(1): error: this match does not give a value in every case; add an arm 'else'
```

Python (3.10 and later) has `match` as well, and it is stronger in one thing: it takes apart lists and objects (*structural* pattern matching). It has no ranges, so a range takes a guard (`case _ if 4 <= n <= 9`):

```python
def word(n):
    match n:
        case 0:
            return "nothing"
        case 1 | 2 | 3:
            return "a few"
        case _ if 4 <= n <= 9:
            return "some"
        case _ if n < 0:
            return "less than nothing"
        case _:
            return "many"

for n in [0, 2, 7, 50, -1]:
    print(word(n), end="/ ")
print()
for age in [4, 15, 40]:
    if age <= 12:
        print(age, "child")
    elif age <= 19:
        print(age, "teenager")
    else:
        print(age, "grown up")
```

```text
nothing/ a few/ some/ many/ less than nothing/
4 child
15 teenager
40 grown up
```

In Tercet, ranges are an arm. Also: Python's `match` is a statement and not a value, and it never checks that every case is covered.

### Three ways with one instruction

The comparison `a <=> b` gives a **trit**: -1, 0 or +1 (less, equal, more). A `match` with arms `-`, `0` and `+` becomes **one instruction** (BR3), a three-way jump:

```tercet
say 3 <=> 5, 5 <=> 5, 9 <=> 5
let order = ["pear", "apple", "fig"]
var sorted = order.copy()
sorted.sort()
say sorted
```

```text
-1 0 1
["apple", "fig", "pear"]
```

Python has no `<=>`. The standard trick is `(a > b) - (a < b)`, which is two comparisons and a subtraction, and `sorted` needs a key function or a comparison of its own.

```python
print((3 > 5) - (3 < 5), (5 > 5) - (5 < 5), (9 > 5) - (9 < 5))
order = ["pear", "apple", "fig"]
print(sorted(order))
```

```text
-1 0 1
['apple', 'fig', 'pear']
```

Text goes by the same rule (`"apple" <=> "pear"` is -1, in `MATCHES` above).

### Patterns of trits

An arm can describe the **trits** of a number: `0t??-` fits every number whose lowest trit is minus, and `?` is any trit. This has no Python counterpart at all, since there is no such thing as the lowest trit of a binary number.

```tercet
fun lowest(n: int) -> text = match n
    0t??- "ends in minus"
    0t??0 "ends in zero"
    0t??+ "ends in plus"
    else "?"
end match
for n in [1, 2, 3, 4, 5, 6]
    say n, lowest(n)
end for
```

```text
1 ends in plus
2 ends in minus
3 ends in zero
4 ends in plus
5 ends in minus
6 ends in zero
```

2 is `0t+-` (lowest trit minus), 3 is `0t+0` (zero), 4 is `0t++` (plus).

Two more things in a pattern: `*` at the beginning means "anything above", and `{name:3}` gives three trits a name that the arm can use:

```tercet
fun top(n: int) -> text = match n
    0t{high:1}?? "three trits, the highest is {high}"
    0t*+ "the lowest trit is plus, anything above"
    else "something else"
end match
say top(0t+0-), top(0t-0-), top(0t+0+0), top(0t+++0+), top(1000)
let n = 0t+-0+
say match n
    0t{a:2}{b:2} "{a} and {b}"
    else "too big"
end match
```

```text
three trits, the highest is 1 three trits, the highest is -1 something else the lowest trit is plus, anything above the lowest trit is plus, anything above
2 and 1
```

The first arm takes only numbers of three trits (`0t+0-`, 8, and `0t-0-`, -10, but not the number of five trits that the third call has) and calls the top trit `high`. In the last lines, `0t+-0+` is split into the two upper trits (`+-`, which is 2) and the two lower (`0+`, which is 1). In the machine this is a mask and a comparison. Python can do it with divisions and remainders, never with one pattern.

## 6. A puzzle for three values

Ada, Bert and Cleo each tell the truth always, or never. Ada says: "Bert and Cleo are of the same kind." Bert: "Cleo lies." Cleo: "Ada lies." Who is honest?

`LIARS.TCT` in `C:\SAMPLES` solves it with a list of three truths, each starting as `maybe` ("not found out yet"). The rules of the three statements go on working with `maybe`, so the program tries a guess only where the rules cannot decide. Read it with `EDIT C:\SAMPLES\LIARS.TCT`. Its output:

```text
Ada lies, Cleo is honest, Bert lies
11 steps; without maybe it would be 15, for all ways to fill in the answers
```

Without `maybe` every guess would have to fill in all three answers first, for a tree of 15 steps (1 + 2 + 4 + 8). With it, 11 steps are enough, because a contradiction or a certainty shows up before all three are filled in.

## Exercises

1. *(School)* What are `yes and maybe`, `no and maybe`, `yes or maybe`, and `not maybe`? Check your table.
2. *(School)* Write `grade(score)` that gives "A" for 90 to 100, "B" for 80 to 89, and "C" for everything else, with `match` and ranges.
3. *(School)* Write FizzBuzz for 1 to 15: "Fizz" for the multiples of 3, "Buzz" for those of 5, "FizzBuzz" for both.
4. *(College)* What does `while maybe` do, and why is that useful?
5. *(College)* Write `sign3(n)` that says "minus", "zero" or "plus" with only one `match` on `n <=> 0`.
6. *(College)* Write Kleene's `and` in Python for `True`, `False` and `None`, correctly.
7. *(Advanced)* Why is the table of `and` the minimum and not something else? Name the properties that hold.

**Answers**

**1.**

```tercet
say yes and maybe, no and maybe, yes or maybe, not maybe
```

```text
maybe no yes maybe
```

(maybe, no, yes, maybe.)

**2.**

```tercet
fun grade(score: int) -> text = match score
    90..100 "A"
    80..89 "B"
    else "C"
end match
say grade(95), grade(80), grade(12)
```

```text
A B C
```

**3.**

```tercet
for i in 1..15
    if i % 15 = 0
        say "FizzBuzz"
    elif i % 3 = 0
        say "Fizz"
    elif i % 5 = 0
        say "Buzz"
    else
        say i
    end if
end for
```

```text
1
2
Fizz
4
Buzz
Fizz
7
8
Fizz
Buzz
11
Fizz
13
14
FizzBuzz
```

**4.** The loop does not run (the `WHILEM` program printed "the loop ran 0 times"). A loop that waits for a sensor to say `yes` does not start while the sensor does not answer. With two values the loop would have to take `maybe` as one of them.

**5.**

```tercet
fun sign3(n: int) -> text = match n <=> 0
    - "minus"
    0 "zero"
    + "plus"
end match
say sign3(-12), sign3(0), sign3(7)
```

```text
minus zero plus
```

**6.**

```python
def k_and(a, b):
    if a is False or b is False:
        return False
    if a is None or b is None:
        return None
    return True

print(k_and(True, None), k_and(False, None), k_and(None, None), k_and(True, True))
```

```text
None False None True
```

It needs `is` and not `==`, because `0 == False` is true in Python.

**7.** The minimum on {-1, 0, 1} is associative, commutative and idempotent; `yes` (+1) is its identity and `no` (-1) swallows everything; it distributes over the maximum; with `not` (which turns the order round) it obeys De Morgan's laws, `not (a and b)` = `(not a) or (not b)`. What is *not* true in Kleene's logic: `a or not a` is not always `yes` (for `maybe` it is `maybe`), so the law of the excluded middle fails. [Part 6, chapter 3](../../6-deep/03-three-valued-logics.md) goes further.

Next: [Tercet 4: lists, maps, tuples and comprehensions](4-lists-maps-comprehensions.md).
