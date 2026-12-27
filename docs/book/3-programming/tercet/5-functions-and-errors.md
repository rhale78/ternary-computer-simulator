# Tercet 5: functions and errors

**Level:** School to College.
**You need:** chapters [1](1-first-steps.md) to [4](4-lists-maps-comprehensions.md).
**You will have:** functions with defaults, names and function values; closures that remember; what the translator finds, what a run can fail with, and how to catch it with `try`, `defer` and `on error` (and run again with `retry`); the pipe `|>`; and tests with `TCT /T`.

Every program was run on the machine, every Python program with Python 3.12.

## 1. Functions

`fun name(arguments) -> type` and a block, or `= expression` for a short one. An argument has a type, and may have a default. A call may name its arguments, in any order.

```tercet
fun area(width: real, height: real = 1.0) -> real
    return width * height
end fun
fun square(x) = x * x
fun largest(items)
    var best = items[0]
    for x in items
        if x > best then best = x
    end for
    return best
end fun
fun fact(n: int) -> int = if n < 2 then 1 else n * fact(n - 1)

say area(3.0), area(height: 2.0, width: 4.0), area(3, 2)
say square(5), square(1.5)
say largest([3, 8, 2]), largest(["pear", "zebra", "apple"])
say fact(10)
fun twice(x)
    return (x, x)
end fun
let (p, q) = twice("t")
say p + q, twice(3)
```

```text
3 8 6
25 2.25
8 zebra
3628800
tt (3, 3)
```

Look at what `square(x) = x * x` did: it has no types, and it was used with an `int` and a `real`. A function without types is **made anew for each set of types it is called with** (`square(5)` is one function, `square(1.5)` another). The same for `largest`, which works for numbers and for texts, because both can be compared. `twice` gives a pair.

```python
def area(width, height=1.0):
    return width * height

def square(x):
    return x * x

def largest(items):
    best = items[0]
    for x in items:
        if x > best:
            best = x
    return best

def fact(n):
    return 1 if n < 2 else n * fact(n - 1)

print(area(3.0), area(height=2.0, width=4.0), area(3, 2))
print(square(5), square(1.5))
print(largest([3, 8, 2]), largest(["pear", "zebra", "apple"]))
print(fact(10))

def twice(x):
    return (x, x)

p, q = twice("t")
print(p + q, twice(3))
```

```text
3.0 8.0 6
25 2.25
8 zebra
3628800
tt (3, 3)
```

Python does not need to be told: any value goes into any function, and mistakes show up when the line runs. In Tercet the translator checks each of the generated functions, so `square("a")` would be a mistake before the program starts. In return, Tercet has no `*args` and no `**kwargs`, and the name of an argument cannot be assigned to (a list that it holds can still be changed).

### The translator checks the calls

```tercet
fun f(x: int, y: int) = x + y
say f(1)
```

```text
ARGERR1.TCT(2): error: f takes 2 arguments (x, y), and here is 1
```

```tercet
fun double(x: int) = x * 2
let s = "21"
say double(s)
```

```text
ARGERR2.TCT(3): error: the argument x needs int, found text; write int(x)
```

```tercet
fun f(n: int) -> int
    if n > 0 then return 1
end fun
```

```text
RETERR.TCT(1): error: f has to give int, but it can come to its end without 'return'
```

The message of the second one is general; for a text, the way to a number is `to_int()` (chapter 1). The third mistake shows a function that "can come to its end without `return`" where it promised an `int`.

A trap of Python's that Tercet does not have: a default value that is a list is made once and shared.

```python
def add_to(x, items=[]):
    items.append(x)
    return items

print(add_to(1))
print(add_to(2))
```

```text
[1]
[1, 2]
```

In Tercet an argument that may be left out has a *simple* default: a number, a text, a truth, `nothing`, `[]` or `{}`. Every call gets its own:

```tercet
fun add_to(x: int, items: list of int = []) -> list of int
    items.add(x)
    return items
end fun
say add_to(1)
say add_to(2)
```

```text
[1]
[2]
```

### Order of evaluation

Arguments are worked out from left to right, always, and so is every list and every `+`. (C does not promise it; Python does.)

```tercet
var trace = ""
fun f(x: int) -> int
    trace = trace + "{x}"
    return x
end fun
fun three(a: int, b: int, c: int) -> int = a * 100 + b * 10 + c
say three(f(1), f(2), f(3)), trace
trace = ""
say f(1) - f(2), trace
```

```text
123 123
-1 12
```

`three(f(1), f(2), f(3))` called `f` as 1, 2, 3, and `f(1) - f(2)` called 1 and then 2.

## 2. Functions are values

`fn(x) -> expression` is a function without a name. A longer one is `fn() do`, lines, `end fn`. Functions can be arguments, results and list items:

```tercet
fun apply(f: fn(int) -> int, n: int) -> int = f(n)
fun double(x: int) = 2 * x
fun twice(f: fn(int) -> int) -> fn(int) -> int
    return fn(x: int) -> f(f(x))
end fun
say apply(double, 4), apply(fn(x) -> x * x, 5)
let quad = twice(double)
say quad(3), twice(fn(x: int) -> x + 7)(0)
let words = ["pear", "fig", "apple"]
say [apply(fn(n: int) -> n * n, w.length) for w in words]
```

```text
8 25
12 14
[16, 9, 25]
```

`twice(double)` makes a function out of a function. `twice(fn(x: int) -> x + 7)(0)` calls the result at once and gives 14.

### Closures

A function that was made inside another one **takes along the variables that it uses**: a `let` as a copy, a `var` shared with everybody who has it.

```tercet
fun counter() -> fn() -> int
    var n = 0
    return fn() do
        n += 1
        return n
    end fn
end fun
let a = counter()
let b = counter()
say a(), a(), b(), a()
let k = 10
let add = fn(x: int) -> x + k
say add(5)
var fs: list of fn() -> int = []
for i in 1..3
    fs.add(fn() -> i * 10)
end for
for f in fs
    write f(), ""
end for
say
```

```text
1 2 1 3
15
10 20 30
```

`a` and `b` are two counters, each with its own `n`. The third part is a well known trap. A list of three functions, each returning `i * 10`, where `i` is the variable of the loop. Tercet: each round of a loop has its own `i`. Python:

```python
def counter():
    n = 0
    def step():
        nonlocal n
        n += 1
        return n
    return step

a = counter()
b = counter()
print(a(), a(), b(), a())
fs = []
for i in range(1, 4):
    fs.append(lambda: i * 10)
print([f() for f in fs])
fs = []
for i in range(1, 4):
    fs.append(lambda i=i: i * 10)
print([f() for f in fs])
```

```text
1 2 1 3
[30, 30, 30]
[10, 20, 30]
```

Python gives `[30, 30, 30]`: all three functions look at the same `i`, which is 3 when they are called. The cure (`lambda i=i: ...`) is in the last line. Python also needs `nonlocal` to change the captured variable; Tercet does not.

### Functions that give one value after the other

`return` gives one value and the function is over. `yield` gives a value and the function **rests**: it goes on from there when the loop wants the next one. Such a function gives a *series*.

```tercet
fun squares() -> series of int
    var n = 1
    while yes
        yield n * n
        n += 1
    end while
end fun

for s in squares()
    if s > 50 then break
    say s
end for
```

```text
1
4
9
16
25
36
49
```

`while yes` never ends, and still the program does: nobody asks for a square above 64. With a list you would have to say beforehand how many squares you want. Python has the same word:

```python
def squares():
    n = 1
    while True:
        yield n * n
        n += 1

for s in squares():
    if s > 50:
        break
    print(s)
```

There are two differences. In Python a generator is a value that you can keep and ask with `next()`; in Tercet a series only stands behind `in`. And when a Tercet loop is left early, the function is left at once, and its `defer` lines run before the next line of the program. In Python that happens when the generator object is cleared away. The sample `STAIRS.TCT` finds the first ways up a staircase among millions, without making the others.

## 3. When something goes wrong

There are four ways, in the order in which you meet them.

**The translator finds it** (every message so far in this chapter and the others): the program is not made. Cost: nothing at run time.

**The program fails with an error and ends.** The message has the file, the line and what happened, the exit code is 1, and nothing after that line runs:

```tercet
let list = [1, 2, 3]
say "first"
fun deep(n: int) -> int
    return list[n]
end fun
say deep(3)
say "never"
```

```text
first
FAIL.TCT(4): error: place 3 is outside of 0..2
```

`assert` is the same with a message made of the condition itself:

```tercet
var x = 5
assert x = 5
say "fine so far"
assert x > 7
say "never"
```

```text
fine so far
ASSERT.TCT(4): error: this is not true: x > 7
```

Python tells the same, with a stack of lines (here only the last one of them):

```python
items = [1, 2, 3]
print("first")

def deep(n):
    return items[n]

print(deep(3))
print("never")
```

```text
first
IndexError: list index out of range
```

```python
x = 5
assert x == 5
print("fine so far")
assert x > 7
print("never")
```

```text
fine so far
AssertionError
```

(`python -O` removes `assert`; Tercet's `assert` is always there.)

**The program catches it** with `try`, and goes on.

**The program handles all that can happen in a block** with `on error`.

## 4. `try`, `catch`, `always` and `fail`

`fail "text"` makes an error of your own. `try` runs a block; `catch e` runs when something in it fails, with `e` as the text; `always` runs in every case, after it. A `return` inside `try` goes through `always`.

```tercet
fun risky(n: int) -> int
    if n > 2 then fail "too much: {n}"
    return n
end fun
try
    say risky(1)
    say risky(5)
    say "not here"
catch e
    say "caught:", e
end try
fun tidy(n: int) -> int
    try
        return risky(n)
    always
        say "tidy", n
    end try
end fun
say tidy(1)
try
    say tidy(3)
catch e
    say "outside:", e
end try
```

```text
1
caught: too much: 5
tidy 1
1
tidy 3
outside: too much: 3
```

The same in Python, with `raise` and `finally`:

```python
def risky(n):
    if n > 2:
        raise Exception(f"too much: {n}")
    return n

try:
    print(risky(1))
    print(risky(5))
    print("not here")
except Exception as e:
    print("caught:", e)

def tidy(n):
    try:
        return risky(n)
    finally:
        print("tidy", n)

print(tidy(1))
try:
    print(tidy(3))
except Exception as e:
    print("outside:", e)
```

```text
1
caught: too much: 5
tidy 1
1
tidy 3
outside: too much: 3
```

Python is richer in one respect: an exception is an **object of a class**, and `except ValueError` catches only that kind; there are `else` clauses, chained exceptions and tracebacks. Tercet's errors have only a *kind* (a text), and `try` catches all of them. The kinds are what `on error` is for (section 6).

## 5. `defer`

`defer statement` runs when the block is left, in every way: at its end, with `return`, `break`, `continue`, or by a failure. Several run in reverse order, the last one first. In a loop, each round has its own:

```tercet
fun work(n: int) -> int
    say "open"
    defer say "close {n}"
    defer say "first this"
    if n > 1 then fail "no"
    return n * 2
end fun
say work(1)
try
    say work(2)
catch e
    say e
end try
```

```text
open
first this
close 1
2
open
first this
close 2
no
```

```tercet
fun f()
    defer say "deferred 1"
    defer say "deferred 2"
    say "body"
end fun
f()
for i in 1..2
    defer say "end of round {i}"
    say "round {i}"
end for
```

```text
body
deferred 2
deferred 1
round 1
end of round 1
round 2
end of round 2
```

It is the place to close what you opened, next to the line that opened it. Python has `with` and `finally` for this; Go has `defer`, which this is.

## 6. `on error`: one handler for a block

`on error(e)` takes **every** error of the statements that stand behind it in its block, also from the functions that they call. The block is then over (its `defer`s run), the handler runs, and the program goes on behind the block. `e` has four parts: `text`, `line`, `code` and `kind`. The kinds are `own` (made with `fail`), `number`, `place`, `nothing`, `memory`, `file`, `network`, `unfit` and `damaged`. Here are three of them:

```tercet
fun attempt(n: int)
    try
        match n
            0 fail "my own"
            1 say 10 // (n - 1)
            2 say [1, 2][5]
            else say "all well"
        end match
    catch e
        say "caught:", e
    end try
end fun
for i in 0..3
    attempt(i)
end for
fun kind_of(n: int)
    on error(e) do say "kind:", e.kind, "| text:", e.text, "| line:", e.line
    if n = 0 then fail "my own"
    if n = 1 then say 10 // (n - 1)
    say [1, 2][5]
end fun
for i in 0..2
    kind_of(i)
end for
```

```text
caught: my own
caught: division by zero
caught: place 5 is outside of 0..1
all well
kind: own | text: my own | line: 18
kind: number | text: division by zero | line: 19
kind: place | text: place 5 is outside of 0..1 | line: 20
```

The first part uses `try` to catch a different error each time; the second asks `on error` for the `kind`. A handler may also have `where e.kind = "file"` to take only some kinds. When no handler fits, the error goes outward.

*Which of the two to use?* `try` is for one step whose failure you expect, right where it happens. `on error` is for a whole block, and is also the way for the watches of [chapter 7](7-programs-that-watch.md). A handler that sits at the lines of the program itself is its last word.

## 7. Pipes, `retry` and tests

**The pipe `|>`** says `x |> f` for `f(x)` and `x |> f(a)` for `f(x, a)`, so a chain reads in the order in which it happens:

```tercet
fun even(a: list of int) -> list of int = [x for x in a where x % 2 = 0]
fun times(a: list of int, k: int) -> list of int = [x * k for x in a]
fun total(a: list of int) -> int
    var s = 0
    for x in a
        s += x
    end for
    return s
end fun
let numbers = [x for x in 1..10]
say numbers |> even |> times(3) |> total
say total(times(even(numbers), 3))
```

```text
90
90
```

Python has no such sign. The usual ways are nested calls (the second line) or `functools.reduce` over a list of steps:

```python
def even(a): return [x for x in a if x % 2 == 0]
def times(a, k): return [x * k for x in a]
numbers = list(range(1, 11))
print(sum(times(even(numbers), 3)))

from functools import reduce
print(reduce(lambda value, step: step(value), [even, lambda a: times(a, 3), sum], numbers))
```

```text
90
90
```

**`retry`** runs the block of an `on error` again from the statement behind the handler. The function below fails twice and works the third time:

```tercet
var tries = 0
fun flaky()
    on error(e)
        say "failed:", e.text
        if tries < 3 then retry
    end on
    tries += 1
    if tries < 3 then fail "not yet"
    say "worked at try", tries
end fun
flaky()
say "end", tries
```

```text
failed: not yet
failed: not yet
worked at try 3
end 3
```

**Tests** are blocks that stand outside of everything else. `test "name"` ... `end test` with `assert` inside. The normal run (`TCT /R`) leaves them out; `TCT /T` runs only them (the variables of the program get their first values, and its watches are there, but the program itself does not run). A test ends at its first error, and the next one begins. The last line counts:

```tercet
fun area(r: real) -> real = 3.0 * r * r

say "the program itself runs"

test "area of 2"
    assert area(2.0) = 12.0
end test

test "area is wrong on purpose"
    assert area(1.0) = 4.0
end test

test "one more"
    assert area(0.0) = 0.0
end test
```

`TCT /T AREAS.TCT` printed

```text
good: area of 2
AREAS.TCT(10): error: area is wrong on purpose: this is not true: area(1.0) = 4.0
good: one more
3 tests, 1 failed
```

and the exit code is 1 because one test failed. In [TIDE](../../2-using/programs/tide.md), Shift+F7 does the same and Enter goes to the test that failed; when a program gives a wrong answer and no message, its debugger shows the variables line by line. In Python the standard way is `unittest`:

```python
import unittest

def area(r): return 3.0 * r * r

class Areas(unittest.TestCase):
    def test_area_of_2(self):
        self.assertEqual(area(2.0), 12.0)
    def test_wrong_on_purpose(self):
        self.assertEqual(area(1.0), 4.0)
    def test_one_more(self):
        self.assertEqual(area(0.0), 0.0)

unittest.main(argv=["x"], verbosity=0, exit=False)
```

```text
FAILED (failures=1)
```

Python is better here in one respect: it finds the tests by itself in a whole folder, and has fixtures and mocks.

## Exercises

1. *(School)* Write `cube(x)` without types, and call it with 3 and 1.5.
2. *(School)* Write `greet(name, greeting)` where the greeting is "Hello" if left out. Call it in three ways, once with the names in the other order.
3. *(School)* What does the translator say about `double("21")` where `double(x: int)`? What would Python do?
4. *(College)* Write `compose(f, g)` that gives the function `x -> f(g(x))`.
5. *(College)* Write `safe_div(a, b)` that gives `a // b`, or `nothing` when `b` is 0, with `try`.
6. *(College)* Why does the Python program print `[30, 30, 30]`? How does Tercet avoid it?
7. *(Advanced)* Two `defer`s and a body: in which order do they run? Compare `defer` with `try ... always`.

**Answers**

**1.**

```tercet
fun cube(x) = x * x * x
say cube(3), cube(1.5)
```

```text
27 3.375
```

The two calls are two functions, one for `int` and one for `real`.

**2.**

```tercet
fun greet(name: text, greeting: text = "Hello") -> text = "{greeting}, {name}!"
say greet("Ada")
say greet("Bert", "Good morning")
say greet(greeting: "Hi", name: "Cleo")
```

```text
Hello, Ada!
Good morning, Bert!
Hi, Cleo!
```

**3.** `the argument x needs int, found text; write int(x)`, before the program runs (`ARGERR2` above). Python runs it, and `"21" * 2` is `"2121"`: no mistake at all, and a wrong answer.

**4.**

```tercet
fun compose(f: fn(int) -> int, g: fn(int) -> int) -> fn(int) -> int
    return fn(x: int) -> f(g(x))
end fun
let inc = fn(x: int) -> x + 1
let dbl = fn(x: int) -> x * 2
say compose(inc, dbl)(5), compose(dbl, inc)(5)
```

```text
11 12
```

`compose(inc, dbl)(5)` is `inc(dbl(5))` = 11, and `compose(dbl, inc)(5)` is `dbl(inc(5))` = 12.

**5.**

```tercet
fun safe_div(a: int, b: int) -> int?
    try
        return a // b
    catch e
        return nothing
    end try
end fun
say safe_div(7, 2), safe_div(7, 0), safe_div(7, 0) ?? -1
```

```text
3 nothing -1
```

**6.** The three lambdas share one variable `i`, which has the value 3 after the loop. `lambda i=i: ...` gives each its own copy. In Tercet each round of a `for` has its own `i`, and a function made in the round takes that one along.

**7.** Last one first (`deferred 2`, then `deferred 1`); see `EX7` above. A `defer` stands next to what it cleans up, and runs at the end of the **block** it is in, even a loop round. `try ... always` is one block of its own that you have to open and close, and `always` runs at its end. They do the same job; `defer` costs fewer lines when there is more than one thing to clean up.

Next: [Tercet 6: classes, roles and choices](6-classes-roles-choices.md).
