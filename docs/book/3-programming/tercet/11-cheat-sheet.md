# Tercet 11: cheat sheet. Tercet, Python, C# and BASIC

**Level:** all, a page to look things up in.
**Read it with:** chapters [1](1-first-steps.md) to [10](10-inside.md); they explain what is only named here.

Every line in the tables below was run: the Tercet and BASIC lines on the TERN-1 (`TCT /R` and `BASIC`), the Python lines with Python 3.12, the C# lines with the .NET SDK of this computer (as top-level statements). A dash means the language has no short form, or none that is the same. The longer forms under the tables are complete programs with their output.

## One-line forms

| What | Tercet | Python | C# | BASIC |
|---|---|---|---|---|
| print | `say "Hi", n` | `print("Hi", n)` | `Console.WriteLine($"Hi {n}");` | `PRINT "Hi"; n` |
| text with a value | `"n is {n}"` | `f"n is {n}"` | `$"n is {n}"` | `PRINT "n is"; n` |
| fixed name | `let a = 5` | `A = 5` (by habit) | `const int a = 5;` | — |
| changing name | `var b = 5` | `b = 5` | `int b = 5;` | `b = 5` |
| add to it | `b += 1` | `b += 1` | `b += 1;` | `b = b + 1` |
| whole division | `7 // 2` | `7 // 2` | `7 / 2` | `7 \ 2` |
| remainder | `7 % 2` | `7 % 2` | `7 % 2` | `7 MOD 2` |
| power | `2 ** 10` | `2 ** 10` | `Math.Pow(2, 10)` | `2 ^ 10` |
| real division | `7 / 2` | `7 / 2` | `7 / 2.0` | `7 / 2` |
| a list | `[3, 1, 2]` | `[3, 1, 2]` | `new List<int> { 3, 1, 2 }` | — |
| its length | `items.length` | `len(items)` | `items.Count` | — |
| text length | `"abc".length` | `len("abc")` | `"abc".Length` | `LEN("abc")` |
| capitals | `"abc".upper()` | `"abc".upper()` | `"abc".ToUpper()` | `UCASE$("abc")` |
| a map | `{"Ada": 36}` | `{"Ada": 36}` | `new Dictionary<string, int> { ["Ada"] = 36 }` | — |
| a key, or nothing | `ages.get("Bob")` | `ages.get("Bob")` | `ages.TryGetValue("Bob", out int v)` | — |
| default for missing | `find(1) ?? 0` | `v if (v := find(1)) is not None else 0` | `Find(1) ?? 0` | — |
| comprehension | `[x * x for x in items]` | `[x * x for x in items]` | `items.Select(x => x * x).ToList()` | — |
| sum of a list | `sum(items)` | `sum(items)` | `items.Sum()` | — |
| function value | `fn(x: int) -> x * 2` | `lambda x: x * 2` | `(int x) => x * 2` | — |
| short function | `fun twice(x: int) = x * 2` | `def twice(x): return x * 2` | `int Twice(int x) => x * 2;` | — |
| exact money | `19.99d` | `Decimal("19.99")` | `19.99m` | — |
| three-way compare | `3 <=> 5` | `(3 > 5) - (3 < 5)` | `3.CompareTo(5)` | `SGN(3 - 5)` |
| a third truth | `maybe` | `None` (a stand-in) | `bool? m = null;` | — |
| make an error | `fail "bad"` | `raise Exception("bad")` | `throw new Exception("bad");` | — |
| check | `assert n > 0` | `assert n > 0` | `Debug.Assert(n > 0);` | — |
| wait | `wait 10 ms` | `time.sleep(0.01)` | `Thread.Sleep(10);` | `SLEEP 1` |

In the table, `n`, `items`, `ages` and `find` are defined as in the programs `LINES.TCT`, `lines.py`, `Lines.cs` and `LINES.BAS`; `find(1)` is a function that has no answer for 1. What the Tercet one-liners print, from the machine:

```tercet
let n = 7
let items = [3, 1, 2]
let ages = {"Ada": 36}
fun find(k: int) -> int?
    if k = 1 then return nothing
    return k
end fun
fun twice(x: int) = x * 2
say "Hi", n
say "n is {n}"
let a = 5
var b = 5
b += 1
say 7 // 2, 7 % 2, 2 ** 10, 7 / 2
say items.length, "abc".length, "abc".upper()
say ages["Ada"], ages.get("Bob")
say find(1) ?? 0
say [x * x for x in items], sum(items)
let f = fn(x: int) -> x * 2
say f(4), twice(4)
say 19.99d
say 3 <=> 5
say maybe
try
    fail "bad"
catch e
    say e
end try
assert n > 0
wait 10 ms
```

```text
Hi 7
n is 7
3 1 1024 3.5
3 3 ABC
36 nothing
0
[9, 1, 4] 6
8 8
19.99
-1
maybe
bad
```

## Things only some of them have

| | Tercet | Python | C# | BASIC |
|---|---|---|---|---|
| a type checked before the program runs | always | only with a checker (mypy) | always | no |
| three-valued truth | `yes` `no` `maybe`, with `and` `or` `not` as Kleene | no (`None` is falsy) | `bool?`, with lifted `&` and `\|` | no (true is 1, false is -1) |
| a value that may be missing | `T?`, and use is checked | `Optional[T]`, only with a checker | `T?` (nullable) with warnings | no |
| a three-way jump | `match a <=> b` with `-` `0` `+`; one instruction | no | `switch` on `CompareTo` | `BRANCH` |
| the trits of a number | `n[3]`, `trits(n)`, `0t+0-` | no | no | `TRIT$`, `TRIT` |
| exact decimal | `decimal`, 12 digits | `decimal.Decimal`, more | `decimal`, 28 digits | no |
| a value that follows others | `live total = price * count` | no (a property, by hand) | no (a property, by hand) | no |
| run when a value changes | `on change(x)`, `when`, `once` | no (observer, by hand) | events by hand, `INotifyPropertyChanged` | no |
| watch a file, a pin, the clock | the same words | libraries | `FileSystemWatcher`, timers | no |
| a window whose controls follow values | `window` with `label`, `button` | `tkinter` with traces | WinForms, WPF with binding | no |
| memory | a collector, by itself | reference counts and a collector | a collector | by itself |
| a pointer | `@x`, `p.value`, `p + 1`; checked | no | `ref`, or `int*` in `unsafe` | no |
| functions in C | `use "FAST.C"` | `ctypes` | `DllImport` | no |
| big whole numbers | no (±193,710,244 and round) | yes, any size | `long`, `BigInteger` | no |
| a library of everything | no | yes | yes | no |

### Added later: Tercet and Python

These forms were run too (the programs `PIPE`, `AREAS`, `BYTES` and `CNT`, and Python 3.12; `yield` with those of [chapter 5](5-functions-and-errors.md#functions-that-give-one-value-after-the-other)). C# and BASIC are left out: their lines were not run.

| | Tercet | Python |
|---|---|---|
| a chain of calls | `numbers \|> even \|> times(3) \|> total` | `sum(times(even(numbers), 3))` |
| a test beside the code | `test "area of 2"` ... `assert area(2.0) = 12.0` ... `end test`, run by `TCT /T` | `self.assertEqual(area(2.0), 12.0)` in a `unittest` class |
| the bytes of a file | `file("A.BIN").bytes ?? []` | `list(open("A.BIN", "rb").read())` |
| a number as bytes | `bytes(4660, "u2")` | `struct.pack("<H", 4660)` |
| a counter chip | `start_counter(0, 250000, 125000)`, `counter[0]` | no |
| run again after an error | `on error(e)` ... `retry` | a loop around `try` |
| which line wrote a variable | `on write(x) do say event.line` | `sys._getframe(1).f_lineno` in a setter |
| values made one at a time | `yield n` in a `fun` ... `-> series of int` | `yield n` in a `def` |
| the end of a scope | `on erased(x)` | `with`, `try ... finally` |

Where Python or C# are **better** is in the last two rows and in the length of their libraries: a vast world of packages, tools and people who know them. Tercet is better where the machine has a feature that they cannot map: trits, three-way jumps, exact decimals in hardware, and watching, which it made a part of the language.

## Longer forms, four languages

**A loop and a choice.**

```tercet
var total = 0
for i in 1..5
    total += i
end for
if total > 10
    say "big", total
else
    say "small", total
end if
```

```text
big 15
```

```python
total = 0
for i in range(1, 6):
    total += i
if total > 10:
    print("big", total)
else:
    print("small", total)
```

```text
big 15
```

```csharp
int total = 0;
for (int i = 1; i <= 5; i++)
{
    total += i;
}
if (total > 10)
{
    Console.WriteLine($"big {total}");
}
else
{
    Console.WriteLine($"small {total}");
}
```

```text
big 15
```

```basic
total = 0
FOR i = 1 TO 5
  total = total + i
NEXT i
IF total > 10 THEN
  PRINT "big"; total
ELSE
  PRINT "small"; total
END IF
```

```text
big 15
```

**A function that calls itself.**

```tercet
fun fact(n: int) -> int = if n < 2 then 1 else n * fact(n - 1)
say fact(5)
```

```text
120
```

```python
def fact(n):
    return 1 if n < 2 else n * fact(n - 1)

print(fact(5))
```

```text
120
```

```csharp
int Fact(int n)
{
    return n < 2 ? 1 : n * Fact(n - 1);
}
Console.WriteLine(Fact(5));
```

```text
120
```

```basic
FUNCTION Fact(n)
  IF n < 2 THEN
    Fact = 1
  ELSE
    Fact = n * Fact(n - 1)
  END IF
END FUNCTION

PRINT Fact(5)
```

```text
 120
```

**A class.** (BASIC has none.)

```tercet
class Counter
    var n = 0
    fun more()
        n += 1
    end fun
end class
let c = Counter()
c.more()
c.more()
say c.n
```

```text
2
```

```python
class Counter:
    def __init__(self):
        self.n = 0

    def more(self):
        self.n += 1

c = Counter()
c.more()
c.more()
print(c.n)
```

```text
2
```

```csharp
Counter c = new Counter();
c.More();
c.More();
Console.WriteLine(c.N);

class Counter
{
    public int N = 0;

    public void More()
    {
        N += 1;
    }
}
```

```text
2
```

**An error, caught.** The texts of the messages are those of each language. (BASIC has no `try`.)

```tercet
let zero = 0
try
    say 1 // zero
catch e
    say "caught:", e
end try
```

```text
caught: division by zero
```

```python
zero = 0
try:
    print(1 // zero)
except ZeroDivisionError as e:
    print("caught:", e)
```

```text
caught: integer division or modulo by zero
```

```csharp
int zero = 0;
try
{
    Console.WriteLine(1 / zero);
}
catch (DivideByZeroException e)
{
    Console.WriteLine($"caught: {e.Message}");
}
```

```text
caught: Attempted to divide by zero.
```

**Three ways.** Tercet and BASIC have a three-way jump; the others use two comparisons or a pattern.

```tercet
match 3 <=> 5
    - say "less"
    0 say "equal"
    + say "more"
end match
```

```text
less
```

```python
a, b = 3, 5
if a < b:
    print("less")
elif a == b:
    print("equal")
else:
    print("more")
```

```text
less
```

```csharp
switch (3.CompareTo(5))
{
    case < 0:
        Console.WriteLine("less");
        break;
    case 0:
        Console.WriteLine("equal");
        break;
    default:
        Console.WriteLine("more");
        break;
}
```

```text
less
```

```basic
BRANCH 3 - 5
  NEGATIVE: PRINT "less"
  ZERO: PRINT "equal"
  POSITIVE: PRINT "more"
END BRANCH
```

```text
less
```

Back to [the contents](README.md).
