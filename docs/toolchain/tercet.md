# Tercet

Tercet is a compiled language for the T18. It is typed, but types are mostly found by the compiler; it has classes, and it has reactions: a program says what shall happen when something changes. A truth has three values, a branch has three ways, and the trits of a number can be taken apart. This page is the reference. The reasons behind it, and the exact order in which reactions run, are in the contract: [../spec/10-tercet.md](../spec/10-tercet.md).

Contents: [First steps](#first-steps) · [Values](#values) · [Texts](#texts) · [Lists and maps](#lists-and-maps) · [Nothing](#nothing) · [Three-valued truth](#three-valued-truth) · [Deciding and repeating](#deciding-and-repeating) · [Operators and trits](#operators-and-trits) · [Functions](#functions) · [Classes and roles](#classes-and-roles) · [Choices](#choices) · [Tables, packed records, comprehensions](#tables-packed-records-comprehensions) · [Pointers](#pointers) · [Functions in C and assembly](#functions-in-c-and-assembly) · [Decimal numbers](#decimal-numbers) · [Mistakes at run time](#mistakes-at-run-time) · [Reactions](#reactions) · [The machine](#the-machine) · [Keys, lines and messages](#keys-lines-and-messages) · [Windows](#windows) · [Modules](#modules) · [Messages of the compiler](#messages-of-the-compiler) · [How it works inside](#how-it-works-inside) · [Limits](#limits)

Under each program stands what it writes. A test compiles and runs all of them inside the machine and compares (`TercetBookTests`).

## First steps

```tercet
let name = "Ada"
say "Hello, {name}!"
```

```text
Hello, Ada!
```

Write that as `HELLO.TCT` with `EDIT HELLO.TCT`; F5 translates and runs it. At the prompt it is:

| Command | Does |
|---|---|
| `TCT HELLO.TCT` | makes `HELLO.EXE` |
| `TCT /R HELLO.TCT [arguments]` | the same, and runs it; `args()` is the list of arguments |
| `TCT /C HELLO.TCT` | only looks for mistakes |
| `TCT /T HELLO.TCT` | runs the `test` blocks in it |
| `TCT /S HELLO.TCT` | keeps the C program, `HELLO.C` |
| `TCT /D HELLO.TCT` | makes `DEBUG$$$.EXE` for the debugger of TIDE, see "Debugging" |

A line is a statement. `#` begins a comment. A line that ends inside a bracket, or with an operator or a comma, goes on in the next one. Each block closes with `end`, and the kind may follow it: `end if`, `end fun`. The compiler checks the kind, so a forgotten `end` is found where it is missing. How far a line is moved to the right means nothing.

Samples are in `C:\SAMPLES\*.TCT`. They are texts: translate them first.

## Values

| Type | Holds | Written |
|---|---|---|
| `int` | -193,710,244 to 193,710,244 | `42`, `1_000`, `0t+0-`, `0x2A` |
| `tryte`, `trit` | ±9,841 and -1, 0, 1 | like an int |
| `big` | a whole number of any size | `big(2) ** 100` |
| `real` | about six digits | `2.5`, `1e6` |
| `decimal` | exact, four places | `19.99d` |
| `truth` | `yes`, `no`, `maybe` | |
| `text` | characters | `"..."` |
| `list of int`, `map of text to int`, `set of int`, `(int, text)`, `fn(int) -> int` | | see below |

```tercet
let a = 17                       # never changes
var b: tryte = 5                 # may change, and has its type written down
var c = 1
b += 1
(b, c) = (2, b)                  # both at once
say a // c, a % c, a / b, b, c
say 0t+0-, 0x2A, 1_000_000, int(2.7), round(2.7), real(3) / 2
```

```text
2 5 8.5 2 6
8 42 1000000 2 3 1.5
```

`/` gives a real, `//` a whole number. An int becomes real or decimal by itself; every other change of type is asked for: `int(x)`, `tryte(x)`, `text(x)`. `tryte(20000)` is an error at run time, not another number. An int that grows beyond ±193,710,244 starts again at the other end; a `big` does not:

```tercet
let b = big(2) ** 100
say b, b % 1000, big("123456789012") + 1
```

```text
1267650600228229401496703205376 376 123456789013
```

A big works like an int, only slower. An int beside it becomes one, `/` does not go (`//` does), and `int(b)` is an error when it does not fit.

Functions for numbers: `abs`, `sign`, `min`, `max`, `random(from, to)`, `sqrt`, `cbrt`, `sin`, `cos`, `tan`, `atan`, `atan2(y, x)`, `exp`, `log`, `log2`, `log3`, `floor`, `ceil`, `round`. `pi` is 3.14159.

## Texts

```tercet
let price = 7.5
say "It costs {price:8.2} or {price * 2}."
say "banana".upper(), "a,b,c".split(","), "banana".replace("an", "AN")
say "banana"[0], "banana"[-1], "banana"[1..3], "banana".length, "banana".find("nan")
say "42".to_int(), "x".to_int(), "A".code(), char(66), "ab".repeat(3)
```

```text
It costs     7.50 or 15.
BANANA ["a", "b", "c"] bANANa
b a ana 6 2
42 nothing 65 B ababab
```

Braces take any expression, `{x:8}` gives a width, `{x:8.2}` places as well and `{x:02}` zeros in front; `{{` is a brace. A text never changes; `+` makes a new one. More: `lower`, `trim`, `starts`, `ends`, `to_real`, `join` of a list, `pad(8)` and `pad_left(8)` for columns, and `index`, which is `find` with an error instead of nothing. `t.like("*.TXT")` compares with a pattern: `?` is one character, `*` any number, `#` a digit, `[a-z]` one of these and `[!a-z]` none of these.

## Lists and maps

```tercet
let list = [5, 3, 9]
list.add(1)
list.sort()
say list, list.length, list[0], list[-1], list[1..2], 9 in list
let ages = {"Ada": 36, "Bert": 41}
ages["Cleo"] = 7
for (name, age) in ages
    write "{name} {age}  "
end for
say
say ages.get("Dora"), ages.get("Ada") ?? 0, "Bert" in ages, ages.keys()
let empty: list of text = []
say empty.length, sum(list), least(list), most(list)
```

```text
[1, 3, 5, 9] 4 1 9 [3, 5] yes
Ada 36  Bert 41  Cleo 7  
nothing 36 yes ["Ada", "Bert", "Cleo"]
0 18 1 9
```

Places count from 0, negative ones from the end; `1..3` contains both ends. Lists: `add`, `insert(place, x)`, `remove(place)`, `pop`, `clear`, `copy`, `fill`, `sort`, `reverse`, `find`, `last`, `first(list)`. Maps: keys are ints or texts, and `get`, `remove`, `keys`, `values`, `clear`, `copy`. A map keeps the order in which its keys came. `[1..9 by 2]` is a list of numbers, `list(10, 0)` ten zeros.

```tercet
let people = [("Ada", 36), ("Bert", 41), ("Cleo", 7)]
people.sort_by(fn(p) -> p[1])
for (i, p) in people.numbered()
    say i + 1, p[0].pad(6), text(p[1]).pad_left(3)
end for
let a = {1, 2, 3}                # a set: no values, only keys
let b = [3, 4, 4].to_set()
a.add(5)
say a & b, a | b, a - b, 5 in a, b.length
let rows = "name;size\nAda;\"1;2\"".from_csv(";")
say rows[1][1], rows.to_csv().length
```

```text
1 Cleo     7
2 Ada     36
3 Bert    41
{3} {1, 2, 3, 5, 4} {1, 2, 5} yes 2
1;2 18
```

Also there: `shuffle()`, `m.items()` as a list of pairs, `s.to_list()`. Tables as text are in the [contract](../spec/10-tercet.md#tables-as-text).

## Nothing

A value that may be missing has a type with `?`. The compiler lets nobody use it before it was checked.

```tercet
fun find(name: text) -> int?
    if name = "Ada" then return 36
    return nothing
end fun

let age = find("Bert")
if age is nothing
    say "nobody knows"
else
    say age + 1                  # an int here
end if
say find("Ada") ?? 0, find("Bert") ?? 0
```

```text
nobody knows
36 0
```

`user?.name` is nothing when user is. Comparing with nothing gives `maybe`.

## Three-valued truth

```tercet
let door: truth = maybe
say yes and maybe, no and maybe, yes or maybe, not maybe
if door
    say "open"
maybe
    say "nobody has looked"
else
    say "closed"
end if
```

```text
maybe no yes maybe
nobody has looked
```

`and` is the smaller of two trits, `or` the larger, `not` turns the sign. `if` runs its part for `yes`; `maybe` goes to the part `maybe`, or to `else` when there is none.

## Deciding and repeating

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
match 3 <=> 5                    # a trit: one instruction with three ways
    - say "less"
    0 say "equal"
    + say "more"
end match
var n = 10
while n > 0
    n -= 3
    if n = 4 then continue
    write n, ""
end while
say
for i in 9..1 by -4
    write i, ""
end for
say
```

```text
nothing / a few / some / many / less than nothing / 
less
7 1 -2 
9 5 1 
```

An arm of `match` begins with `-`, `0` or `+`, a value, a range, `is`, `where` or `else`. No statement begins like that, so an arm needs no sign of its own. A name cannot begin an arm: write `where n = limit`. As a value, a match has to cover every case.

## Operators and trits

```tercet
say 5 & -2, 5 | -2, 0t+-0 @ 0t++0, 0t+0 ^ 0t+-, ~5
say 5 << 2, 45 >> 2, agree(0t+-, 0t++)
let n = 0t+0-
say n[0], n[1], n[2]
for t in trits(n)
    write t, ""
end for
say
say match n
    0t{high:1}?? "the highest trit is {high}"
    else "too large"
end match
```

```text
-4 7 6 -4 -5
45 5 3
-1 0 1
-1 0 1 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 
the highest trit is 1
```

`&` is the smaller and `|` the larger of each two trits, `@` their product, `^` their sum without carry, `~` turns all signs, `<<` and `>>` move by trits, `<<<` turns. Each is one instruction. In a pattern `?` is any trit, `*` at its beginning means anything above, and `{name:3}` gives three trits a name.

## Functions

```tercet
fun area(width: real, height: real = 1.0) -> real
    return width * height
end fun
fun square(x) = x * x            # made for each type it is used with

say area(3.0), area(height: 2.0, width: 3.0), square(5), square(1.5)

fun counter() -> fn() -> int
    var n = 0
    return fn() do
        n += 1
        return n
    end fn
end fun
let next = counter()
next()
say next(), [x * 2 for x in [1, 2, 3]]
let twice = fn(x: int) -> x * 2
say twice(21)
```

```text
3 6 25 2.25
2 [2, 4, 6]
42
```

`x |> f(a)` is another way to write `f(x, a)`: `1..10 |> even |> sum`.

`defer say "closed"` runs when its block is left, whatever ends it.

A function with `yield` gives a series: one value after the other, each made only when the loop asks for it. So it may be endless.

```tercet
fun up(from: int) -> series of int
    var n = from
    while yes
        yield n
        n += 1
    end while
end fun

for n in up(10)
    if n > 12 then break
    say n
end for
```

```text
10
11
12
```

A series stands behind `in` and is no value. The sample `STAIRS.TCT` has one that calls itself. The [rules](../spec/10-tercet.md#series), and why it is a state machine and has no stack of its own, are in the contract.

## Classes and roles

```tercet
role Sounds
    fun sound() -> text          # a promise
end role

class Animal
    let name: text
    var legs = 4
    new(name)                    # sets the field with the same name
    fun describe() = "{name} has {legs} legs"
end class

class Bird is Animal with Sounds
    new(name) do
        super.new(name)
        legs = 2
    end new
    fun sound() -> text = "tweet"
    prop loud = sound().upper()
end class

let b = Bird("Robin")
say b.describe(), b.loud
let c = b with (legs: 1)
say c.legs, b.legs, b is Sounds
```

```text
Robin has 2 legs TWEET
1 2 yes
```

`hidden` in front of a member keeps it inside of the class. `fun +(other: V) -> V` gives an operator a meaning. A child may replace every method; `super.describe()` calls the one of the parent. Memory comes back by itself.

A class may leave a type open. It is made anew for each type that it is used with:

```tercet
class Stack of T
    let items: list of T = []
    fun push(x: T)
        items.add(x)
    end fun
    fun pop() -> T = items.pop()
end class

let s = Stack of int()
s.push(3)
s.push(4)
var names: Stack of text = Stack()
names.push("Ada")
say s.pop() + 1, names.pop()
```

```text
5 Ada
```

## Choices

```tercet
choice Shape
    Circle(radius: real)
    Box(width: real, height: real)
    Dot
end choice

fun area(s: Shape) -> real = match s
    is Circle(r) 3.14159 * r * r
    is Box b b.width * b.height
    is Dot 0.0
end match

for s in [Circle(1.0), Box(2.0, 3.0), Dot]
    say s, area(s)
end for
```

```text
Circle(1) 3.14159
Box(2, 3) 6
Dot 0
```

A match over a choice names every case or has an `else`; the compiler says which are missing.

## Tables, packed records, comprehensions

```tercet
table planets
    name       mass    moons
    "Earth"    1.0     1
    "Mars"     0.107   2
    "Venus"    0.815   0
end table

for p in planets where p.moons > 0 sort by p.mass
    say p.name, p.moons
end for
say [p.name for p in planets where p.mass < 1.0 sort by -p.mass]
say sum([p.moons for p in planets]), any([p.moons = 0 for p in planets])

packed Colour                    # three times three trits: one tryte
    red: 3
    green: 3
    blue: 3
end packed

var c = Colour(13, 0, -13)
c.green = c.red
say c, int(c)
```

```text
Mars 2
Earth 1
["Venus", "Mars"]
3 yes
Colour(13, 13, -13) 9815
```

A table is a list of records. A packed record is a number with fields; a value that does not fit into a field is an error. A comprehension is `[value for x in list where condition sort by key]`. `sum`, `count`, `least`, `most`, `first`, `any` and `all` work on every list.

## Pointers

A pointer says where a value is. `@x` makes one, and `.value` is what it shows to:

```tercet
fun swap(a: pointer to int, b: pointer to int)
    let old = a.value
    a.value = b.value
    b.value = old
end fun

var x = 1
var y = 2
swap(@x, @y)
say x, y

let list = [10, 20, 30, 40]
var p = @list[0]
say p.value, p[1], p.count       # p[1] is one place further
p += 2
p.value = 33
say list, p - @list[0], p.count
let b = buffer(20)               # 20 trytes, all 0
b[0] = tryte("H".code())
b[1] = tryte("i".code())
say b.to_text(), b.count
```

```text
2 1
10 20 4
[10, 20, 33, 40] 2 2
Hi 20
```

| Written | Is |
|---|---|
| `pointer to int` | the type; any type can stand behind `to`. One that may be nothing is `(pointer to int)?` |
| `@x`, `@list[2]`, `@box.size` | a pointer to a variable (a `var`), to an item of a list, to a field. `@` takes all that hangs on the name, so the value behind a pointer made on the spot is `(@x).value` |
| `p.value`, `p[1]`, `p[-1]` | what it shows to, and the places beside it. All can be set |
| `p + 1`, `p - 1`, `p += 1`, `p - q` | a pointer to another place; how many places are between two |
| `p = q`, `p < q` | compare the places, not what stands there |
| `p.count`, `p.address` | so many places are there from here to the end; the address in memory. `say p` writes `@` and the address |
| `buffer(100)`, `buffer("text")` | a pointer to so many trytes, or to a copy of the letters with a 0 behind them |
| `b.to_text()`, `b.to_text(5)` | the letters from there up to a 0 or the end; at most 5 |
| `b.set_text("Ada")` | writes the letters and a 0 there; an error when they do not fit |
| `pointer(address, count)` | trytes anywhere in memory; only with `trusted` as the first line |

A pointer cannot go wrong in silence. What it shows to stays in memory as long as the pointer does, also a variable of a function that is over. A list may grow, and the pointer still shows to the same place in it. Where there is no place is an error of the kind `place` with its line:

```tercet
let list = [1, 2]
let p = @list[0]
try
    say p[5]
catch e
    say e
end try
```

```text
the pointer shows to place 5, outside of 0..1
```

A map entry, a letter of a text, an argument and a `let` have no pointers: the first moves when the map grows, the others never change. Watches see what goes through a pointer: `on change`, `on read(x)`, `on write(x)` and `on data` work as if x had been named. After `if x is not nothing` a variable with a pointer to it is still a `T?`, because the pointer could set it to nothing: write `let y = x` and ask y.

Most programs need no pointers: objects, lists and maps are handed over as they are, not as copies. Pointers are for a function that changes a number of its caller, and for functions in C.

## Functions in C and assembly

`use` with a file name in quotes takes functions from C or assembly. Tercet reads their first lines and calls them like its own; `TCT` translates the file and puts it into the program. The sample `RELAY.TCT` does it with `RELAY.C` and `RELAY.ASM`; `SHEEP.TCT` shows structs and calls in both directions:

```c
/* FAST.C */
int sum_of(const int *p, int count)
{
    int total = 0;
    while (count-- > 0) {
        total += *p++;
    }
    return total;
}
```

```
use "FAST.C"
let numbers = [3, 4, 5]
say sum_of(@numbers[0], numbers.length)      # 12
```

| File | What is taken |
|---|---|
| `use "FAST.C"` | every function that is written out there and is not `static` |
| `use "ADD.ASM"` | functions with their first line in C in a comment: `; int add3(int a, int b, int c);`. The arguments stand at `[SP+2]`, `[SP+4]` ..., the result goes into A |
| `use "CTYPE.H"` | functions that the header announces; they come from the library. A name of the program or of Tercet itself goes first |

The file is looked for beside the program, then in `C:\LIB`. What the types are:

| In C | In Tercet |
|---|---|
| `int`, `char`, `float`, result `void` | `int`, `tryte`, `real`, no value |
| `int *`, `float *` | `(pointer to int)?`, `(pointer to real)?`; nothing is `NULL` |
| `char *` | `(pointer to tryte)?`, from `buffer(n)`. A pointer to a `tryte` variable or list does not fit, because each of those has a word of its own, and says so when it runs |
| `const char *` | `text`; C must not change it |
| `const char *` for bytes that C only reads | takes a `pointer to tryte`, too |
| `void *` | `(pointer to tryte)?` |
| result `char *` | `text?`, a copy |
| result `int *`, `float *`, `void *` | a pointer to one place, or nothing. C knows how many there are: `p.span(10)` says it |
| `struct point *` | `point?`, see [Structs](#structs) |
| `int (*f)(int)`, also by a `typedef` | `(fn(int) -> int)?`, see [C calls Tercet](#c-calls-tercet) |
| `int **`, a struct that is no pointer, `...` | nothing: the function cannot be called, and the message says why. Write one in between that takes simple values |

### Structs

A `struct` in the file, or in a header that it includes, is a type in Tercet with the same name; so is the name of a `typedef`.

```c
struct point { int x, y; const char *name; };
int area(const struct point *p) { return p->x * p->y; }
```

```
let p = point(x: 3, y: 4)            # what is left out is 0 or nothing
p.name = "corner"
say area(p), p                       # 12 point(3, 4, "corner")
```

A struct is handed over as it is, like an object: what C changes in it, Tercet sees. `=` compares the fields. A field can be a number, a `trit`, a text, a pointer, another struct, or an array, which is a pointer with a count: `box.cells[2] = 9`, `box.title.set_text("hi")`. Chains work: `struct link *next` is a `link?`. Of other fields (`int **`, functions) only the place is kept free. A struct that C only announces (`struct handle;`) can be held and given back, but not looked into.

Where C wants a struct, an object or an event does as well when it has a name: `log_it(event)` makes a new struct and fills each field from the part with the same name. What C changes there does not come back.

### C calls Tercet

A function value is a function pointer in C, with all the variables that it has taken along:

```c
void each(int *a, int count, void (*f)(int x)) { while (count--) f(*a++); }
```

```
var sum = 0
each(@list[0], list.length, fn(x) do
    sum += x
end fn)
```

And C can call a function of the program by its name. It only has to announce it: with `int price_of(const char *what);` in the C file, `fun price_of(what: text) -> int` of the program is that function. The compiler checks that both fit together.

`fail` in such a function goes through C to the next `try`. C does not notice, so it does not finish what it was doing. Reactions run as always. Only the program itself may call Tercet, not a thread that C has started: that ends the program with a message.

### What C keeps

C may keep what it gets: a struct, a text, a pointer, a function. The collector looks through the static variables, the stacks and the `malloc` memory of the program, so whatever C still has an address of stays alive. C can hold up to 81 different function values at the same time.

**Here the safety ends.** Tercet checks that a pointer shows to something when it hands it over. How many places C may use is up to the C function, so give it the count. And C must not keep a pointer into a list: the list moves when it grows.

`on change` looks after each call of C. `on write(x)` and `on data` tell what C has changed, as one event behind the call with its line; that C has written an equal value, or has read something, they do not see. For that there are [watched places](#places-in-memory).

There is no C++ on this machine: the file is [Tern C](tern-c.md).

What it costs, measured on 2026-12-31 (one round of a loop is taken off):

| | Cycles |
|---|---|
| read `list[i]` and `p.value` | 37 and 47 |
| write `list[i]` and `p.value` | 109 and 157 |
| `p += 1`, which makes a new pointer | 163 |
| add up 500 numbers, for each one (`RELAY`): Tercet with a pointer, C, assembly | about 55, 14, 7 |

## Decimal numbers

```tercet
var account = 100.00d
account -= 0.10d
say account, account * 3, 0.10d + 0.20d = 0.30d
var r = 0.0
for i in 1..10
    r += 0.1
end for
say r = 1.0                      # real numbers only come near
```

```text
99.90 299.70 yes
no
```

Twelve digits, four of them behind the point. Adding uses the instruction DAA.

## Mistakes at run time

```tercet
fun pay(amount: decimal)
    if amount > 50.00d then fail "too much"
    say "paid", amount
end fun

try
    pay(20.00d)
    pay(70.00d)
catch e
    say "No:", e
always
    say "done"
end try

fun careful()
    on error(e) where e.kind = "place" do say "line", e.line, e.text
    let list = [1, 2]
    say list[5]
    say "not reached"
end fun
careful()
say "and on"
```

```text
paid 20.00
No: too much
done
line 18 place 5 is outside of 0..1
and on
```

`on error` takes the errors of the statements behind it in its block, also from functions that they call; `retry` in it runs them again. The kinds are `own`, `number`, `place`, `memory`, `file`, `network`, `nothing`, `unfit`, `damaged` and `serial`. An error that nobody takes ends the program with its line and exit code 1. `assert x > 0` fails with the text of the condition.

```
test "half of an odd number"
    assert half(9) = 4
end test
```

Such blocks may stand between the functions of a program. `TCT /T NAME.TCT` runs them instead of the program and tells which ones failed, with the line; without `/T` they are left out. The [contract](../spec/10-tercet.md#tests) has the details.

## Reactions

```tercet
var price = 10
var count = 2
live total = price * count       # follows both

on change(total) from old do say "{old} -> {total}"
when total > 50 do say "a large order"
once count = 0 do say "nothing left"

count = 3
price = 10                       # the same value is no change
price = 20
together                         # one change
    price = 1
    count = 0
end together
```

```text
20 -> 30
30 -> 60
a large order
60 -> 0
nothing left
```

| Written | Runs |
|---|---|
| `on change(x) from old` | each time x gets another value |
| `when condition` | each time it becomes yes; with parts `maybe` and `else` for the other two |
| `once condition`, `once set(x)` | once |
| `on data(o) as Order` | when an object of that type is made or a field of it changes |

A reaction runs directly after the statement that made the change. Reactions do not interrupt each other. A watch ends with the block in which it stands; in a class it belongs to the object. `on change(x) as w` gives it a name for `w.pause()`, `w.resume()` and `erase w`.

```tercet
class Order
    let id: int
    var paid = no
    new(id)
end class

on data(o) as Order do say o.value.id, o.how, o.member, o.new
let first_one = Order(1)
first_one.paid = yes
```

```text
1 made nothing nothing
1 changed paid yes
```

### Kinds of events

`on change` compares values. Other words ask for something else:

| Written | Runs when |
|---|---|
| `on read(x)`, `on write(x)`, `on access(x)` | x was read; something was assigned to it, also an equal value; one of both |
| `on created(x)`, `on erased(x)` | x has a value and had none; it had one and has none any more |
| `on ref change(x)` | x holds another object, list or map, not only another content |
| `on added(x)`, `on removed(x)` | an item came into a list or map, or went |

Words of one row can stand together: `on read, write(x)`. The reaction asks `event`: `event.how`, `event.line` (the line that did it), `event.value`, `event.old`, and `event.place` for items. x is a variable or a field; `created` and `erased` also take a place in a list or map, and a file.

```tercet
var jar = 20
var guests = ["Ann"]
on write(jar) do say "line {event.line}: {event.old} -> {event.value}"
once read(jar) do say "somebody looks, in line", event.line
on added, removed(guests) do say event.how, event.place, event.value

fun eat(n: int)
    jar -= n
end fun
eat(3)
jar = 17                         # equal, and written all the same
guests.add("Bert")
guests.remove(0)
```

```text
line 8: 20 -> 17
somebody looks, in line 8
line 11: 17 -> 17
added 1 Bert
removed 0 Ann
```

`erased` has several causes, and `event.how` names them. A variable ends with its block, and that moment is exact, on whatever way the block is left:

| `event.how` | Cause |
|---|---|
| `"scope"` | the block of the variable was left: end, `return`, `break`, an error |
| `"end"` | the program ends, and the variable was still there |
| `"removed"` | the place in the list or map, or the file, is gone |
| `"nothing"` | a `T?` was set to nothing |
| `"collected"` | an object of a watched type (below): the collector has found it |

```tercet
var ages = {"Ann": 5}
on erased(ages["Ann"]) do say event.how, event.value

fun visit(name: text)
    let bag = "{name}'s bag"
    on erased(bag) do say event.how, event.value
    if name = "Bert" then fail "Bert has fallen"
    say name, "is here"
end fun

visit("Ann")
try
    visit("Bert")
catch e
    say e
end try
ages.clear()
```

```text
Ann is here
scope Ann's bag
scope Bert's bag
Bert has fallen
removed 5
```

With `as Type` the words hold for all objects of a class or role, and o is the event as with `on data`:

```tercet
class Account
    let owner: text
    var balance = 0
    new(owner)
end class

on created(o) as Account do say "line", o.line, "opens", o.value.owner
on write(o) as Account do say "line", o.line, "sets", o.member, o.old, "->", o.new
let ann = Account("Ann")
ann.balance = 50
```

```text
line 9 opens Ann
line 10 sets balance 0 -> 50
```

`on erased(o) as Account` runs when the collector finds that nobody can reach the object any more. That can be much later than the last use, and at the end of a short program it does not happen at all. The object is still whole then, so it can be written to a file. For an exact moment watch the variable, or use `defer`.

A kind that no watch in the source asks for costs nothing: the machine code is the same. How much the others cost stands [below](#speed-at-5-mhz). The sample `JAR.TCT` finds out which line takes the biscuits.

### Places in memory

`on write(x)` is about a variable. `on write(p[0..9])` is about ten places in memory, and tells of everybody who writes there: the program, a function in C, another thread, the disk controller. The [bus watcher](../hardware/watch-chip.md) sees it.

```
let table = @numbers[0]
on write(table[9]) do say "place", event.place, "is now", event.value, "by", event.by
count_places(table, 9)               # a function in C that writes one place too far
```

| | |
|---|---|
| `on write(p[2..5])`, `on write(p[2])`, `on write(p.value)` | these places, or one |
| `event.place`, `event.value` | as in `p[event.place]`; what is there now |
| `event.by` | `"program"`, or `"chip"` for the disk controller, the network and the block mover |
| `event.line` | the statement behind which it was noticed, 0 when the program was waiting |
| `event.more` | yes: there were others since. Only the first one is kept until the program looks |

The program looks behind each statement that could have written there, and every 20 ms. There are three such watches at a time, for one program on the whole computer. Reading cannot be watched this way, because the data cache answers most of it. A watch of this kind does not keep a program going behind its last line.

## The machine

```tercet
var n = 0
every 100 ms as beat
    n += 1
    write n, ""
    if n = 3 then erase beat
end every
after 400 ms do say "over"
```

```text
1 2 3 over
```

The same words watch the machine: `pin[3]`, `clock.hour`, `mouse.x`, `file("A.TXT").size`, `folder("C:\\IN").files`, `memory.free`, `program("EDIT").running` and others; the [table in the contract](../spec/10-tercet.md#the-system) has them all, and how soon a change is noticed. The samples `LAMPS.TCT` (pins) and `DIARY.TCT` (a file) are whole programs of this kind.

```tercet
on change(pin[1]) do pin[4] = pin[1]
at "12:30" do say "lunch"
when memory.free < 50_000 do say "memory is getting short"
```

Reactions also run in the middle of a long calculation, between two rounds of a loop:

```tercet
var ticks = 0
every 20 ms do ticks += 1
var sum = 0
for i in 1..50_000
    sum += i % 3
end for
say sum, ticks > 5
stop
```

```text
50001 yes
```

What happens at a pin or a key while the program is busy is not lost: each change has its reaction. Inside of `together` nothing interrupts. A reaction holds the others back until it is over; one that takes long has `interruptible` at the end of its first line and lets them in: `on start.clicked interruptible`. The [rules](../spec/10-tercet.md#while-the-program-is-busy) are in the contract.

`wait 2 s` and `wait until x > 5` wait while reactions go on. A program with something of the machine to watch goes on behind its last line, until `stop`.

The counters U17: `start_counter(n, period, high)`, `count_pulses(n, count)`, `stop_counter(n)` and the value `counter[n]`, which can be watched. Files as a whole: `save(name, text)`, `append(name, text)`, `delete(name)`, `file(name).text`. Bytes are a list of int: `file(name).bytes`, `save(name, list)`, `data.int_at(18, "s4")`, `data.real_at(0, "r4 big")` and `bytes(4660, "u2")`; the [forms](../spec/10-tercet.md#bytes) are in the contract. The screen: `clear_screen()`, `move_to(column, line)`, `colour(letters, ground)`, `beep(hertz, ms)`. With `trusted` as the first line `port[n]` reads and sets ports.

`run("DIR C:\\")` gives a command to the shell, waits, and returns a pair: the exit code and all that was written. A second argument is what the program reads: `run("SORT", "b\na\n")[1]`.

`use dates` brings `now()`, `today()` and the class `Date`:

```tercet
use dates
let d = Date(2026, 1, 31)
say d.plus(days: 1), d.plus_months(1).format("%d.%m.%Y"), d.weekday
say Date(2026, 12, 25).days_since(d), d < Date(2026, 2, 1), date_of("2026-02-30") is nothing
```

```text
2026-02-01 00:00:00 28.02.2026 6
328 yes yes
```

The whole list is in the [contract](../spec/10-tercet.md#dates). The samples `BIRTHDAY.TCT` (dates, a table) and `GRAINS.TCT` (`big`, a class for any type) use the new things.

## Keys, lines and messages

```tercet
on key(k)
    if k = "esc" then stop
    say "you pressed", k
end on
on input(x) from network(5) do say x.station, x.text
on interrupt(break) do stop
on exit do say "goodbye"
send("hello", 0, 5)
```

`on input(x) from serial` hears the lines that come over the serial cable, and `send_serial("hello\n")` sends one. `serial.plugged` and `serial.errors` are values that can be watched. The sample `TALK.TCT` joins two computers. The [rules](../spec/10-tercet.md#keys-input-output-the-end) are in the contract.

`ask "Name? "` waits for a line and gives it. `on idle` runs while nothing else happens.

## Windows

```tercet
window Counter "Counter" size 30 by 8
    var n = 0
    label shown at 2, 1 "Count: {n}"
    button more at 2, 3 "&More"
    on more.clicked do n += 1
end window

show Counter()
```

The program runs in WIN and on the text screen. Every property of a control is live. Controls are `label`, `button`, `check`, `choice`, `field`, `list`, `bar` and `canvas`; the [contract](../spec/10-tercet.md#windows) has their properties and events. `SUMS.TCT`, `SUNSET.TCT` and `MOTHS.TCT` are samples.

## The whole screen

```tercet
graphics
    screen.clear(screen.rgb(-13, -13, -4))
    screen.disc(121, 80, 30, screen.rgb(13, 9, -13))
    screen.draw(90, 120, "good night", screen.rgb(4, 4, 4))
    sleep(1000)
end graphics
say "and text again"
```

```text
and text again
```

`graphics` has 243 by 162 points, `graphics fine` 648 by 486 in 27 colours, `graphics double` two pictures: draw in the hidden one, and `screen.show()` shows it at the next frame. The text comes back at the end of the block, also after an error. The orders are in the [contract](../spec/10-tercet.md#the-whole-screen); `LANTERNS.TCT` is a sample. It shows about 15 pictures in a second at 5 MHz: filling the whole picture takes 93,000 cycles, a disc of radius 5 takes 4,400, a line of 100 points 900, and a letter about 2,200.

## Modules

`use shapes` takes `SHAPES.TCT` from beside the program or from `C:\LIB`. Its functions and classes are then known; its other lines run where the `use` stands. With quotes it takes [functions in C](#functions-in-c-and-assembly).

In `C:\LIB` are:

| Module | For |
|---|---|
| `dates`, `matrix`, `web` | [dates](../spec/10-tercet.md#dates), [matrices](../spec/10-tercet.md#matrices), [pages for the web server](../spec/10-tercet.md#pages-for-the-web-server) |
| `bus` | `measure(fn() do ... end fn)` tells what that piece costs: `cycles`, `instructions`, `fetches`, `reads`, `writes`, `waited`, `asleep`, `lent` |
| `sound` | `Voice(-1)`, `Voice(0)`, `Voice(1)` sound at the same time: `play(hertz, volume, wave, side)`, `fade(steps, speed)`, `quiet()` |
| `blocks` | the block mover for trytes: `copy_block(to, from, count)`, `fill_block(p, value, count)`, `move_box` and `fill_box` for rows, `find_block(p, value, count)`, `differ_at(p, q, count)` |
| `sprites` | in a `graphics` block: `let s = cut_out(x, y, width, height)`, then `s.show(x, y)`, `s.hide()`, `s.stamp(x, y)`; `rainbow(step)` |

The last four are written in Tercet and use the headers of the C library. They are good examples of how to reach a chip: `C:\LIB\SOUND.TCT` is 45 lines long.

## Messages of the compiler

```tercet
let count = 5
count = 6
say cuont + "x"
```

```text
A.TCT(2): error: count was made with 'let' in line 1 and does not change; 'var' makes one that does
A.TCT(3): error: cuont is not known here; is count meant?
```

A message has the file, the line, what was found and, where it is known, what helps. A warning does not stop the translation. The exit code is 1 when there was an error, and an `.EXE` from before is not touched.

## How it works inside

`TCT.EXE` starts three programs one after the other, because together they would not fit into the memory: `TERCET.EXE` reads the source, finds all types and writes C; `CC.EXE` makes assembly of it; `ASM.EXE` takes that together with the parts of the library that the program uses. `TCT /S` keeps the C. All values are one word: a number, or the address of something that belongs to the collector. What follows is what the compiler wrote, without the declarations at its beginning.

### 1. Text and numbers

```tercet
let name = "Ada"
say "Hello, {name}!", 6 * 7
```

```c
int main(int argc, char **argv)
{
    int t1;
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    g_name = (int)s1;
    t1 = t_open(2), t_put((int)s2), t_put(g_name), t_put((int)s3), t_putc(' '), t_put_int((6 * 7)), t_say(t1);
    return 0;
}
```

A text in the program is a string with its length in front. `t_start` tells the collector where the variables with addresses are. `say` with several values collects them (`t_open`, `t_put`) and writes them at once. The types are known, so no value carries its type around.

### 2. Three ways

```tercet
fun sign(a: int, b: int) -> text = match a <=> b
    - "less"
    0 "equal"
    + "more"
end match
say sign(3, 5)
```

```c
int f_sign(int a_, int b_)
{
    int t1;
    return (t1 = (a_ <=> b_), (t1 < 0) ? (int)s1 : (t1 == 0) ? (int)s2 : ((t1 > 0), (int)s3));
}

int main(int argc, char **argv)
{
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    t_say_text((f_sign(3, 5)));
    return 0;
}
```

Tern C has `<=>`, and makes one CMP and conditional jumps of the chain on `t1`. With statements in the arms instead of values, Tercet writes the `branch` of Tern C, which is one BR3.

### 3. Maybe

```tercet
let door: truth = maybe
let price = 3
if door and price > 2
    say "open"
maybe
    say "nobody knows"
end if
```

```c
int main(int argc, char **argv)
{
    int t1;
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    g_door = 0;
    g_price = 3;
    branch (((t1 = g_door) < 0 ? -1 : t1 & ((g_price > 2) ? 1 : -1))) {
    pos:
        t_say_text((int)s1);
        ;
    zero:
        t_say_text((int)s2);
        ;
    }
    return 0;
}
```

`branch` has a part for each sign. `and` is `&`, the smaller of two trits; its right side is only worked out when the left one is not `no`.

### 4. A class

```tercet
class Counter
    var n = 0
    fun more()
        n += 1
    end fun
end class
let c = Counter()
c.more()
say c.n
```

```c
int i_Counter(int self_)
{
    ((struct c_Counter *)self_)->n_ = 0;
    return 0;
}

int n_Counter(int line)
{
    int self = t_object(4, k_Counter, line);
    i_Counter(self);
    return self;
}

int m_Counter_more(int self_)
{
    ((struct c_Counter *)self_)->n_ = (((struct c_Counter *)self_)->n_ + 1);
    return 0;
}

int main(int argc, char **argv)
{
    int t1;
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    g_c = (n_Counter(7));
    (m_Counter_more(g_c));
    t1 = t_open(9), t_put_int(((struct c_Counter *)g_c)->n_), t_say(t1);
    return 0;
}
```

An object is a struct whose first word is the table of its class: name, parent, roles, how it is printed and compared, size, and behind that the methods that a child replaces. No class replaces `more`, so it is called directly; otherwise the call goes through that table.

### 5. A reaction

```tercet
var x = 1
var quiet = 1
on change(x) from old do say old, "->", x
x = 5
quiet = 5
```

```c
int v2(int env, int old_)
{
    int t1;
    t1 = t_open(3), t_put_int(old_), t_putc(' '), t_put((int)s3), t_putc(' '), t_put_int(g_x), t_say(t1);
    return 0;
}

int v1(int env)
{
    return g_x;
}

int main(int argc, char **argv)
{
    int t1;
    asm("        .equ __stack, 19683");
    t_start((int *)&argv + 1, t_roots, t_files);
    t_watches((int)x0);
    g_x = 1;
    g_quiet = 1;
    t1 = t_watch_new((int)x1);
    t_watch_start(t1, (int)t_top, (int)w1, (int)w2, 0, 0);
    g_x = 5;
    if (x1[1]) { x1[0] = 4; t_react(); }
    g_quiet = 5;
    return 0;
}
```

`v1` works out the watched value, `v2` is the reaction. `x1` describes the place in the source; its second word is 0 while no such watch lives. Behind the assignment to `x` the first word gets the line, and `t_react` compares and runs what is due. `quiet` is watched by nobody, so its assignment is only the assignment.

### Speed at 5 MHz

| | |
|---|---|
| hello world: translate | 0.6 s |
| a program with windows: translate | 20 to 30 s, nearly all for the assembly of the library for windows |
| a loop round in a program that watches the machine | 5 cycles more: a load and a branch |
| 1,000 `add` to a set | 317,000 cycles |
| two numbers of a hundred digits: `+`, `*`, `text()` | 3,600, 53,000 and 13,000 cycles; 200 digits `//` 100 digits 73,000 |
| `check` of 1,000 bytes: `crc32`, `sha256` | 262,000 and 601,000 cycles |
| assignment that nobody watches | as in C |
| a value of a series | about 70 cycles more than a round of a plain loop; to begin and end a series about 900 |
| the same when a watch of it stands in the source, but does not live | 5 to 11 cycles more; a read 17 |
| assignment with `on change`, same value | about 510 cycles |
| assignment with `on change` and a short reaction | about 1,030 cycles |
| `on read`, `on write`, `on data` with a short reaction | 2,100 to 2,400 cycles, 0.4 to 0.5 ms |

### Size

Only what a program uses is linked into it. Sizes of an `.EXE` in trytes, measured 2026-12-26 with a program of one to eight lines:

| Program | Trytes |
|---|---|
| `say "hello"` | 675 |
| a class with a method | 3,146 |
| `pad`; `big(2) ** 100`; `from_csv` | 3,796; 3,982; 4,454 |
| a set; a class for any type | 4,815; 3,505 |
| `use dates` with one `Date`; with `today()` and `format` | 5,601; 7,648 |
| `run("VER")` | 5,765 |
| `bytes`; with `check` as well | 6,115; 9,064 |
| `on change(x)`; `every`; `at` | 7,353; 10,182; 11,606 |

`at` sets the alarm of the clock and sleeps until then. `use dates` costs 0.7 s when translating, because the module is read as source.

## Debugging

`TIDE` (F9, F8, F10, F5) stops a program at a line and shows its variables. For that it calls `TCT /D`, which makes `DEBUG$$$.EXE` and `DEBUG$$$.SYM` beside the source. Without `/D` the compiler writes exactly the C program that it always wrote, so nothing of this costs an ordinary program a tryte or a cycle.

| Part | Where | What it does |
|---|---|---|
| calls in the C program | `os/bin/tercet/debug.c` | `t_debug_line(frame, 12)` before each statement, `t_debug_enter(frame)` and `t_debug_leave(frame)` around each function |
| frames | the same | `frame` is an array on the stack: the frame of the caller, the description of the function, the present line, the addresses of its variables. The description has names, types, and the lines between which each variable is known |
| the part in the program | `os/lib/tercet_debug.c` | decides whether to stop, writes the variables and the watches into two texts, and sleeps until it may go on. It never runs a part of the program for that, not even `to_text` |
| the block that both know | `os/lib/tercet_debug.h` | `__t_debug`: the state, a table of lines with the breakpoints, and an address |
| the part in the editor | `os/bin/tide/debug.c` | finds the block through the `.SYM` file, and reads and writes it. `TIDE` is a trusted program |

The address is what makes steps cheap: the program stops at the next line of a function whose frame is not below it. The stack grows downwards, so the lowest address means "at the next line, wherever it is" (F8), the frame of the present function means "not in what it calls" (F10), and a number above all memory means "only at breakpoints" (F5).

**Stop when it changes** (Ctrl+F9): `TIDE` writes the name of the variable into the block. The program finds its address, works out one number from its contents and compares it before each statement. That costs time only while somebody asks for it, and it needs no help of the hardware: a program in Tercet has no threads, so whatever changes the variable, also a pointer or a function in C, does it in the statement before. (For programs in C there is the [bus watcher](../hardware/watch-chip.md).) A list or map counts with its first 12 items, a text with its first 120 characters.

Limits: it stops only in lines of the main file, not in those that it takes with `use`; test blocks cannot be debugged; a list or map shows its first 12 items and a text its first 120 characters. A `DEBUG$$$.EXE` that nobody waits for goes on by itself after five seconds.

Memory: `ASM` needs the most. Translated with `/D`, a program of six lines with one watch wanted between 340,000 and 350,000 trytes in one piece, without `/D` less than 300,000 (measured 2026-12-26). `TIDE` gives back its tables before it calls `TCT`; it leaves 385,000 in one piece on a whole screen and 265,000 in a window of DESK. At the prompt there are 606,000. What does not fit goes to the upper RAM since 2026-12-26, where it is slower. So `TIDE` can translate and debug all samples, also the three with windows of their own (`SUMS`, `SUNSET`, `MOTHS`), which want more than 500,000. From F5 to the first stop those three take 46 to 53 s of machine time. On a computer without the upper RAM they have to be translated at the prompt.

## Limits

The [contract](../spec/10-tercet.md#limits-of-version-1) lists them. The ones met first: no lines of assembly inside a program (but [files of it](#functions-in-c-and-assembly)), no threads, no roles or choices with an open type, and the names of a module are those of the program.
