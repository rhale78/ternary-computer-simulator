# 10. Tercet: a language for a machine that counts in threes

This is a contract between the compiler, the library and the book. Where the compiler has a good reason to differ, change this page in the same commit.

A tercet is a verse of three lines. Tercet the language is compiled, statically typed with inference, object-oriented and event-driven. Its ideas come from many languages. What none of them has is here because the T18 has it: a truth with three values, a branch with three ways, patterns of trits, records packed into a tryte, and decimal numbers without rounding.

## Rules of the design

1. **A child can read the first page.** `say "Hello"` is a program.
2. **Nothing ternary is hidden behind a library.** What the processor does in one instruction has a sign or a word in the language, and compiles to that instruction.
3. **One source, two homes.** A program with windows runs in WIN and on the text screen without a change.
4. **A mistake is found early and told clearly.** Types are checked by the compiler; a message says what was found, what was expected, and the line.

## Tools

| Command | Does |
|---|---|
| `TCT name.TCT` | translates and makes `NAME.EXE` beside the source |
| `TCT /R name.TCT [arguments]` | the same, and runs it |
| `TCT /C name.TCT` | only looks for mistakes |
| `TCT /T name.TCT` | runs the [test blocks](#tests) in it |
| `TCT /S name.TCT` | keeps the C program that it makes, `NAME.C`, to read |

`TCT.EXE` is written in Tern C and runs on TernDOS. It starts `TERCET.EXE`, which translates to Tern C, then `CC.EXE` and `ASM.EXE`, one after the other: together they would not fit into the memory. Its library is `os/lib/tercet.h` and `tercet*.c`. Messages have the form `FILE.TCT(line): error: text`, which EDIT understands. EDIT colours `.TCT` files and runs them with F5.

## Layout

The left edge of a line means nothing, and a tab is a blank like any other. The end of a line ends a statement. A line that ends inside brackets, or with an operator, `=` or a comma, goes on in the next one. `#` starts a comment.

Every block closes with `end`. The kind may follow and is then checked: `end if`, `end while`, `end for`, `end match`, `end fun`, `end class` and so on. A wrong kind is an error that names both lines: `'end while' does not close the 'if' of line 12`. When an `end` is missing at the end of the file, the message has the line where the block began. `elif`, `maybe`, `else`, `catch` and `always` divide a block and have no `end` of their own. `pass` is a statement that does nothing.

Forms with `=` (`fun square(x) = x * x`, `prop p = ...`) are one line without `end`, and so is `if x > 0 then say "yes"`.

Examples are written with four blanks for each level. That is for readers only.

Names: letters, digits, `_`; upper and lower case are different. Statements outside of functions run from top to bottom: they are the program. Functions and classes may be used above the place where they stand; a function that is called before a variable it reads has got its value is an error.

A bracket that calls or looks something up touches its name: `f(x)`, `a[1]`.

## Values and types

| Type | Holds | Written |
|---|---|---|
| `trit` | -1, 0, 1 | `-`, `0`, `+` in patterns; -1, 0, 1 |
| `truth` | `no`, `maybe`, `yes` (the trits -1, 0, 1) | |
| `tryte` | ±9,841 | |
| `int` | a word, ±193,710,244 | `42`, `0t+0-`, `0z1A`, `0x2A`, `1_000_000` |
| `real` | floating point, 14 trits of mantissa | `2.5`, `1e6` |
| `decimal` | twelve decimal digits, four of them behind the point, exact | `19.99d` |
| `big` | a whole number of any size | `big("123456789012345678901")`, `big(2) ** 100` |
| `text` | characters, cannot be changed | `"a {expression} b"`, `"\n"`; `{{` is a brace; `{x:8}` and `{x:8.2}` give width and places, `{x:02}` zeros in front |
| `list of T` | `[1, 2, 3]`, `[]` | |
| `map of K to V` | keys int or text | `{"one": 1}` |
| `set of T` | ints or texts, each at most once | `{1, 2, 3}`; `{}` where a set is wanted |
| `(A, B)` | a pair or triple of values | `(1, "x")` |
| `fn(A, B) -> C` | a function | `fn(x) -> x * x` |
| `T?` | a T or `nothing` | `nothing` |
| `pointer to T` | a place where a T is, see [Pointers](#pointers) | `@x` |
| a class, a role, a packed record | | |

`let x = 5` never changes, `var x = 5` may. A type can be given: `var n: tryte = 0`. int becomes real, decimal or big by itself; everything else is asked for: `int(x)`, `real(x)`, `text(x)`, `decimal(x)`, `big(x)`, `tryte(x)`.

Lists count from 0, negative places count from the end, and `a[2..5]` is a part, both ends included as everywhere. A place outside is an error at run time with the line, and so is a key that is not in a map: `m.get(key)` gives `nothing` instead, and `key in m` asks. `[1..9 by 2]` is a list of numbers. A map keeps the order in which its keys came.

An int that grows beyond a word starts again at the other end, as the processor does it. trit and truth are the same trits, and still `trit(t)` and `truth(t)` are asked for.

A **big** has no end but the memory. `+ - * // % **`, all comparisons, `abs`, `sign`, `min`, `max`, `least`, `most` and `sum` work as with ints, and `**` takes an int behind it. An int beside a big becomes one. `/` is refused, because it would give a real: write `//`, or `real(a) / real(b)`. `int(b)` is an error of the kind `number` when it does not fit. The signs for trits (`&`, `<<` ...) are for numbers that fit into a word. `let n = 2 ** 100` is still an int: one side has to be big before the work begins.

A **set** knows what is in it, and nothing else. `x in s` asks, `s.add(x)` puts in, `s.remove(x)` takes out; both may be said twice. `a & b` is what both have, `a | b` what one of them has, `a - b` what only a has: minimum and maximum, as with truths. `s.length`, `for x in s`, `s.copy()`, `s.clear()` and `=` work as with maps, `s.to_list()` and `list.to_set()` change one into the other. The items keep the order in which they came, and `=` does not look at it. The watches of maps work on sets; the item is `event.value`.

## Nothing

Only a type with `?` can be `nothing`, and a `T?` is no `T`: it cannot be added, called or looked into before it was checked. `if x is not nothing`, `if set(x)`, `x is nothing` with `return`, and any comparison that turned out `yes` make it a T in the lines that this holds for. For a `var` of the program that ends at the next call of a function, which might change it. `x ?? 0` is x, or 0 when x is nothing. `user?.name` is `nothing` when user is, and otherwise the name; everything behind the `?.` belongs to it, as in `user?.name.upper()`.

## Three-valued truth

`and` is the minimum, `or` the maximum, `not` the negation: Kleene's logic, one instruction each. Comparing with `nothing` gives `maybe`. Both sides of `and` and `or` are only looked at when needed.

```
if door.open
    say "open"
maybe
    say "nobody has looked"
else
    say "closed"
end if
```

The part `maybe` runs when no condition was `yes` and at least one was `maybe`. Without a `maybe` part, `maybe` goes to `else`. `while` goes on only for `yes`. `a ?? b` is a, or b when a is `nothing` or `maybe`.

## Three ways

`a <=> b` is a trit. `match` with the arms `-`, `0`, `+` becomes one BR3:

```
match guess <=> secret
    - say "too low"
    0 say "right"
    + say "too high"
end match
```

`match` also takes values (`1, 2, 3`), ranges (`4..9`), texts, `is Circle c`, trit patterns, a condition `where x > y`, and `else`. An arm holds one statement on its line, or lines up to the next arm or the `end`. As an expression every arm is a value: `let word = match x <=> 0` with the arms `- "minus"` and so on; it has to cover every case.

**How an arm is recognised.** An arm begins with a sign (`-`, `0`, `+`), a literal, `is`, `where` or `else`, and no statement of the language begins with one of these. So a line in a match is an arm exactly when its first word is on that list. A name cannot begin an arm: for a named constant write `where x = limit`. Inside of an inner block that is still open an arm is an error that names both blocks. After `if a then b` on one line, `else` could be read in two ways and is an error.

**Trit patterns.** `0t+?-` fits every number whose lowest trits are +, anything, -; trits above the pattern must be 0, unless it begins with `*`. A name binds what it covers: `0t{high:3}{low:3}`. Compiles to MSK and CMP.

## Operators, weakest first

`or` · `and` · `not` · `??` · `= <> < <= > >= in is` (two values at a time) · `<=>` `|>` · `..` · `&` `|` `^` `@` · `<<` `>>` `<<<` · `+ -` · `* / // %` · `-x ~x` · `**` · calls, `[]`, `.`

`=` compares in an expression and assigns in a statement. `&` minimum, `|` maximum, `^` sum without carry, `@` product of trits (MSK), `~` inverts, `<<<` turns (ROL). `x |> f` is `f(x)` and `x |> f(a)` is `f(x, a)`, so `1..10 |> even |> times(3) |> sum` reads in the order in which it happens. `/` of two ints is a real. `//` drops what is behind the point and `%` has the sign of the dividend, as DIV and MOD do it, so `a // b * b + a % b` is a. `>>` rounds to the nearest. Values that change something are worked out from left to right. `x[3]` of an int is its trit 3.

## Statements

`say a, b` · `write a` (the same without a new line) · `ask "Name? "` (an expression, text) · `x = 1`, `x += 1`, `(a, b) = (b, a)` · `if / elif / maybe / else` · `match` · `while` · `for x in 1..10`, `for x in 10..1 by -1`, `for x in list`, `for (key, value) in map`, `for t in trits(n)` · `break`, `continue`, `return` · `try / catch e / always` with `fail "text"` · `assert condition` · `stop` ends the program · `save(name, text)`, `append(name, text)`, `delete(name)` for whole files, and [bytes](#bytes) in place of the text · `clear_screen()`, `move_to(column, line)`, `colour(letters, ground)`, `beep(hertz, ms, side, envelope)` (the last two may be left out: side -1, 0 or 1, envelope 16 trits as `dos_envelope` takes them, over the time of the tone) · `use name` takes `name.TCT` from beside the program or from `C:\LIB`, `use "NAME.C"` [functions in C](#functions-in-c-and-assembly).

## Tests

```
test "area"
    assert area(3.0) = 3.0
end test
```

`test` and a text begin a block that stands outside of all others. Only `TCT /T` translates it; otherwise nothing of it is left in the program, and only its grammar is checked. With `/T` the tests of the file run in their order. What the program itself does is left out, except that its variables get their first values and its watches are there. A variable that one test has changed stays so for the next. A test ends at its first error, which is told as `NAME.TCT(line): error: name of the test: text`, and the next one begins. The last line counts them, and the exit code is 1 when one has failed. `NAME.EXE` is not touched. Tests in files behind `use` do not run. `test` is a name like others everywhere else.

## Functions

```
fun area(width: real, height: real = 1.0) -> real
    return width * height
end fun

fun square(x) = x * x
```

Arguments can be named: `area(height: 2.0, width: 3.0)`. A function without types for its arguments is made anew for each set of types it is called with. A function value takes along the variables that it uses: `let` as a copy, `var` shared with everybody else who has it. A longer one is a block: `let f = fn(x: int) do`, lines, `end fn`. Arguments do not change. Functions do not stand inside of other blocks. An argument that may be left out has a simple value: a number, a text, a truth, nothing, `[]` or `{}`. `if c then a else b` is a value, too.

## What is built in

Beside `min`, `max`, `abs`, `sqrt` and the others of the [guide](../toolchain/tercet.md):

| Written | Gives |
|---|---|
| `pi`, `atan2(y, x)` | 3.14159; the angle of the point (x, y), from -pi to pi. A program may have its own `pi` |
| `t.pad(width)`, `t.pad_left(width)` | the text with blanks behind or in front, until it has so many characters. A second argument is the character to take: `"7".pad_left(3, "0")`. A longer text stays as it is |
| `cbrt(x)`, `log2(x)`, `log3(x)` | the cube root, also of negative numbers; the logarithms to base 2 and 3, exact for powers of 2 and 3 |
| `t.like(pattern)` | yes when all of the text fits the pattern, see `strlike` in the [C library](../os/c-library.md) |
| `l.index(x)`, `t.index(part)` | the first place, as `find`, but an int: when there is none, it is an error of the kind `place` |
| `l.shuffle()` | puts the items into an order by chance |
| `l.sort_by(fn(p) -> p.age)` | sorts by a key: a number, a text, or whatever has an order. Items with equal keys keep their order. The function is called once for each item |
| `l.numbered()` | `[(0, a), (1, b)]`, for `for (i, x) in l.numbered()` |
| `m.items()` | a list of pairs (key, value) |
| `t.from_csv()`, `rows.to_csv()` | see [Tables as text](#tables-as-text) |
| `run(command)` | see [Other programs](#other-programs) |
| `data.check("crc32")` | see [Bytes](#bytes) |

## Series

```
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

A function with `yield` in it gives a **series**. Calling it runs none of its lines. The loop asks for a value, the function runs up to its next `yield` and rests there with all its variables; it goes on behind the `yield` when the loop asks again. The series ends when the function does: at its end or at `return`, which has no value there. So a series may be endless.

- `-> series of int` says what it gives. It may be left out, as the type of other functions, but not when the function calls itself.
- A series stands behind `in`: of `for`, or of a comprehension. It is not a value: it cannot be kept in a variable, handed over or put into a list. `[x for x in up(1) where ...]` makes a list of one that ends.
- Methods may give a series, those of roles and those that replace another one, too, and functions for each type. Series may use series, and themselves: a tree is walked through that way.
- `yield` may stand in every block of the function, also in `try`, behind `catch`, and where `on error` watches. It may not stand in `together`, `defer` and `always`, which have to come to their end, nor in `new`, a property, a function value, a reaction, or outside of functions. The compiler says so.
- When the loop is left early, by `break`, `return` or an error, the function is left at the `yield` where it rests, as if a `return` stood there: `defer` and `always` run, and its watches end. This happens before the line behind the loop. `stop` ends the program at once and runs no `defer`, here as elsewhere.
- An error in the function comes out of the loop that asked. One in the loop is not seen by a `try` in the function.
- Between two values the watches of the function live on, and their reactions run while the loop works.

**How it is made.** The compiler turns such a function into a state machine. Its arguments, local variables and what lies between the parts of an expression become the fields of a block on the heap, the frame; each `yield` gets a number, writes it into the frame and returns; the next call jumps to it. The other way would have been a stack for each open series. Three things speak against it here:

1. The kernel looks at the stack pointer at every trap and ends a program whose pointer has left its own stack. That rule finds stacks that ran over, and series should not weaken it.
2. A stack has to be as large as the deepest call may need: at least 2,187 trytes for each open series, against some 20 to 60 for a frame, and 36 more for each `try` around a `yield`. A walk through a tree has one open series for each level.
3. The collector looks through one stack and the heap. A frame is one more block of the heap; it needs nothing new, and a series that nobody uses any more is cleared away like everything else.

The price is that `yield` stands only in the function itself, not in one that it calls; that one is a series, too, or a function that gives a value.

| | cycles |
|---|---|
| a round of `for i in 1..1000` with `s += i` | 19 |
| the same through a series with one `yield` in a loop | 87 |
| to begin a series, have one value of it and end it | 884 |

(Measured 2026-12-26 on the simulated machine.) A program without `yield` has nothing of all this in it.

## Classes for any type

```
class Stack of T
    let items: list of T = []
    fun push(x: T)
        items.add(x)
    end fun
    fun pop() -> T = items.pop()
    prop empty = items.length = 0
end class

class Pair of (A, B)
    let first: A
    let second: B
    new(first, second)
end class

let s = Stack of int()
let p = Pair("one", 1)                 # what new() gets says it: a Pair of (text, int)
var waiting: Stack of text = Stack()   # and so does the type that is wanted
```

The name behind `of` stands for a type in the whole class, several stand in brackets. The class is made anew for each type it is used with, as a function without types is, so it costs no time and a check of types is never left out. What a T can do is asked when the class is made: `Stack of T` with a `sort()` in it works for int and not for a type without an order, and the message names the class with its type. A child says which one it means: `class Undo is Stack of text`. Roles, choices and packed records have no `of`. A generic function needs no sign at all: leave out the types of its arguments.

## Classes and roles

```
role Drawable
    fun draw()                     # only a promise; `do` behind it would begin a body for those that have no own
end role

class Shape
    var x = 0
    var y = 0
    new(x, y)                      # an argument with the name of a field sets it
    fun area() -> real = 0.0
    prop place = "{x}, {y}"
end class

class Circle is Shape with Drawable
    let radius: real
    new(x, y, radius)
    fun area() -> real = 3.14159 * radius ** 2
    fun draw()
        say "circle at {place}"
    end fun
end class
```

A `new` without a body is one line; with a body it ends in `do`: `new(name: text) do`, lines, `end new`.

One parent, any number of roles. All methods can be replaced by a child; `super.area()` calls the one of the parent. Fields of `self` are used without a prefix. `hidden` in front of a member keeps it inside the class. `fun +(other: V) -> V` gives an operator a meaning, `fun <=>(other)` all comparisons at once. Memory is given back by itself: a mark-and-sweep collector looks through the stack, the globals and the heap.

A copy with a difference: `p with (x: 5)` is a new object with the fields of p and another x.

## Choices

```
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
```

A value of a choice is one of its cases, with what belongs to it. A `match` over it needs an arm for every case or `else`; the message names those that are missing. `is Circle(r)` takes the case apart, with `_` for what is not needed; such an arm stands alone. Two values are equal when they are the same case with equal contents, and they are printed as they are written. A choice can hold itself, as in `Node(left: Tree, right: Tree)`.

## At the end of a block

`defer say "closed"` runs when its block is left, in every way: at its end, with `return`, `break` or `continue`, and by a failure. Several run in reverse order. `defer do`, lines, `end defer` is the longer form. In a loop each round has its own.

## Watching

The heart of the language: a program says what shall happen when something changes, and the compiler sees to it that it does.

| Written | Runs |
|---|---|
| `on change(x)` | each time x gets another value. `on change(x) from old` also gives the value before |
| `when condition` | each time the condition becomes yes, not while it stays so |
| `once condition` | the first time it is yes, also when it already is; then never again |
| `once set(x)` | the first time x is no longer `nothing` |

`on change(x) where condition` runs only when the condition holds, too.

```
var name = ""
var scores: list of int? = [nothing, nothing, nothing]

on change(name) from old
    say "{old} is now {name}"
end on

once name = "Ada" do say "Hello, Ada"

once set(scores[2])
    say "the third score is in"
end once
```

`do` with a statement behind it needs no `end`. x is any value: a variable, a field (`shop.price`), a place in a list or map (`ages["Ann"]`), a whole list or map, a `live` value, or something computed from them, also by functions. `on change(a, b) from (x, y)` watches several as one.

`when` knows three states, because a truth does. Each part runs when the condition changes to its value. Without a part `maybe`, maybe counts as no, as it does with `if`. The state at the beginning runs nothing:

```
when door
    say "open"
maybe
    say "the sensor does not answer"
else
    say "closed"
end when
```

`live total = price * count` is a value that follows others. It is worked out when it is read, so it is never old, and it costs nothing while nobody asks. A `live` in a class is a property. A circle is an error of the compiler, and so is an assignment to a live value.

### When exactly

1. The same value again is no change. Values are compared, not places in memory. Objects are the same when they are the same object.
2. The reaction runs directly after the statement that made the change, also deep inside of a function. If that statement stands in a reaction, the new one waits until the present one is over. Reactions never interrupt each other. What a reaction changes several times counts as one change.
3. No reaction sees a `live` value that is out of date.
4. `together` ... `end together` makes several changes one: reactions run at its end, each at most once, and `old` is the value from before the block. That also holds when the block is left by `return` or a failure.
5. Several reactions to one change run in the order in which they stand in the source.
6. Reactions that set each other off without end are stopped after 1,000 rounds, with an error that names them and their lines.
7. An error in a reaction goes out through the statement that set it off, and `try` around that statement catches it.
8. A place that is not there (`scores[7]`, `ages["Ann"]`) is no mistake for a watch: a condition is `maybe` until it is. `on change` runs when the place comes into being, with `nothing` as the value before, so there `old` is a `T?`. It does not run when the place goes away.

### How long a watch lives

A watch belongs to the block in which it stands and is gone when the block is left, on every way out. Each round of a loop and each call of a function has its own. Outside of all blocks it lives as long as the program. In a class it belongs to the object: it begins when `new` is through, and it does not keep the object alive. A copy made by `with` has watches of its own.

```
on change(x) as w
    if x = 100 then erase        # ends itself
end on
w.pause()                        # what changes until w.resume() is not made up for
erase w                          # a second time is no error
erase change(x)                  # all `on change(x)`, of this call or object
say w.active                     # no
```

The name behind `as` has the type `watch` and can be kept in other variables; that does not make the watch live longer. `return` in a reaction ends the reaction only.

### Names that come later

A watch of the program itself can name variables that are declared further down. Until such a variable has its first value, a condition is `maybe`; the first value counts for `when` and `once`, and it is no change for `on change`. A name that is never declared gives a warning, and the program is made all the same:

```
A.TCT(2): warning: nothing is ever called 'totl'; this watch never runs. Did you mean 'total'?
```

A reaction that uses such a variable before it has a value stops with an error. Inside of a function a watch stands below the local variables that it names.

### The system

The same words work on values of the machine. None of these names is reserved: a program that declares its own `file` has that one.

| Value | Gives | How it is noticed |
|---|---|---|
| `pin[3]` | trit; `pin[3] = 1` makes the pin an output and sets it, and watches of this pin run behind the statement | at once |
| `counter[0]` | int: how often this counter has come to its end | at once |
| `clock.year .month .day .hour .minute .second .weekday` | int | when the second changes |
| `mouse.x .y .button` | int, in cells; in points of the picture inside of `graphics` | every 50 ms |
| `screen.cols .rows` | int | every 250 ms |
| `screen.width .height` | int: the size of the picture in points, 0 without one | every 250 ms |
| `file("A.TXT").exists .size .time .text .bytes` | truth, int?, text?, text?, list of int? | every 500 ms |
| `file("A.TXT")` | a text that is another one whenever the file was written, or nothing | every 500 ms |
| `folder("C:\\IN").files` | list of text; empty when there is no such folder | every 500 ms |
| `memory.free`, `disk("C:").free` | int, int? | every second |
| `network.plugged` | truth | every 500 ms |
| `serial.plugged` | truth: is there a cable in the serial port? | every 500 ms |
| `serial.errors` | int: characters that were damaged on the way or found no room, since the computer was switched on | every 500 ms |
| `program("EDIT").running`, `programs.count` | truth, int | every 250 ms |
| `port[100]` in a `trusted` program | int; can be set, too | every 20 ms |

```
on change(file("C:\\ORDERS.TXT")) every 2 s
    reload()
end on

when memory.free < 50_000 do say "memory is getting short"
once program("BACKUP").running = no do say "the backup is done"

every 500 ms do blink()
after 2 s do say "still there?"
at "12:30" do say "lunch"
```

The three counters U17 have the numbers -1, 0 and 1 and count without the processor. `start_counter(n, period, high)` counts cycles, begins again at each end, and makes the pin OUT of the counter + for `high` of `period` cycles and - for the rest: a dimmer or a tone, and with 0 only a clock. `count_pulses(n, count)` counts the pulses at its pin IN and comes to its end after so many. Both begin with `counter[n]` = 0; for a counter that is running the new period counts from its next end. `stop_counter(n)` stops it, and it is free for other programs. A counter that belongs to another program is an error of the kind `file`. When a program is busy several ends can become one reaction, but `counter[n]` counts them all, if they are 4,000 cycles or more apart (0.8 ms). Those that come faster are partly lost: take a longer period, or a larger count of pulses.

```
on change(counter[1]) do say "another 100 parts"
count_pulses(1, 100)
```

`every` behind the first line sets how often a watch looks. What comes and goes between two looks is not seen. A missing file is `nothing` or `no`, never an error. `every`, `after` and `at` are watches like the others: they end with their block, can have a name, and `erase` ends them. `every` does not make up for rounds that it missed; `at` comes once each day, when the clock shows this time, also when somebody has set it meanwhile. While nothing else is watched, the program sleeps until then, and the alarm of the clock wakes it. Units are `ms`, `s`, `min` and `h`.

`wait 2 s` waits, `wait until x > 5` waits for a condition, and `wait until x > 5 or 2 s` gives yes, or no when the time was over. Reactions go on meanwhile, and also during `ask` and `sleep`.

When the last line is done and something of the system is still watched, the program goes on. `stop` ends it, and so does the end of its last such watch. Watches on variables alone do not keep it: nothing could set them off any more.

### While the program is busy

A watch works in the background: it needs no question in the program, and it runs its reaction in the middle of a long calculation. There are two ways to it, and in neither of them can data be half changed.

- **Data**: the assignment itself sets the reaction off, wherever it stands, also in the library or in a function that is called from an expression.
- **Clock, pins, keys, lines, messages, files**: small threads sleep until something happens and leave a note. The program looks for the note at the end of each round of a loop (`while`, `for`, comprehensions), when a function calls itself, and wherever it waits. No code of yours ever runs in two threads, so there is nothing to lock.

The rules:

1. A reaction runs between two rounds of a loop, never in the middle of a statement of that loop. When the loop belongs to a function that is called in an expression, the rest of the expression goes on afterwards with the values that it has read already.
2. Inside of `together` nothing interrupts. What happened comes when it is over.
3. A reaction is not interrupted by others; they come behind it. One that takes long says so, and lets them in:

   ```
   on start.clicked interruptible
       draw_everything()          # keys, timers and changes have their reactions meanwhile
   end on
   ```

   `interruptible` stands at the end of the first line, before `as name`. No second run of the same reaction begins before the first is over; what it watches and what changed meanwhile sets it off once more then. The statement that set it off still waits for it.
4. Nothing is lost while the program is busy: keys, lines and messages wait in a queue, and so do changes at the pins, up to 80. Each change has its reaction, in which `pin[3]` is the level behind that change, even when the pulse is long over. (An interruptible reaction sees the level of now.) Pulses of 1 ms are seen. Clock and files are looked at when their time has come; `every` does not make up for what it missed.
5. One call of the library is not interrupted. Sorting 2,000 numbers takes 0.7 s.

### All objects of a type

```
on data(o) as Order
    say o.how, o.value.id, o.member, o.old, "->", o.new
end on

when data(o) as Order where o.value.total > 1000 do say "large order", o.value.id
once data(o) as Order where o.how = "made" do say "the first order"
on data(n) as int named width, height do draw()
```

`on data` watches a type, not a variable. It runs when an object of the type, of a child class or with the role is made, when a field of any of them changes, and when a variable, field or place of a list or map gets another object. It does not matter where the objects are, nor whether they existed when the watch began. The event `o` has:

| Part | Is |
|---|---|
| `o.value` | the object or value |
| `o.how` | `"made"`, `"changed"` or `"set"` |
| `o.name` | the first variable of the program that holds the object, or nothing |
| `o.member` | the field that changed, or nothing |
| `o.old`, `o.new` | the field before and now, as `say` writes them; with `named` and a simple type the values themselves |

`named x, y` looks only at these variables of the program. For numbers, texts, truths, lists, maps and pairs it is required, because there are too many of them to watch all. `where` chooses. `when data` needs it, and runs for each object each time the condition becomes yes, `else` when it is no longer so; it is worked out when that object changes. For values that are no objects (a packed record, a number behind `named`) the answer belongs to the variable of the program; in a field or in a list every change with a yes counts. An object is told when `new` is complete, with everything that `new` has set. One change is one reaction: `cart = Order(1)` is `made`, not `set` as well, and two variables with the same object count once. Inside of `together` several changes of one field become one. Objects of the watched type are given back as always when nobody needs them any more.

A list or map in a field counts when it is changed through its object: `cart.items.add(x)`, `cart.rows[2][0] = 1`, and in the methods of the class. Then `old` is nothing. What another variable does to the same list is not seen here; `on change(cart.items)` sees it.

### Kinds of events

`on change(x)` compares values. These words ask for something else, and stand in its place:

| Word | Runs when |
|---|---|
| `read(x)` | a statement has read x |
| `write(x)` | something was assigned to x, also an equal value; for a list or map also `x[2] = 5`, `x.add(5)` ... |
| `access(x)` | read or write |
| `created(x)` | x has a value and had none before |
| `erased(x)` | x had a value and has none any more |
| `ref change(x)` | x holds another object, list or map; what changes inside of it does not count |
| `added(x)`, `removed(x)` | an item came into the list or map x, or went |

```
on write(total) do say "line", event.line, ":", event.old, "->", event.value
on read, write(price) do say event.how, "in line", event.line
once created(file("C:\\GO.TXT")) do begin()
on removed(waiting) where event.place = 0 do say event.value, "is next"
```

Several words stand in one line when they belong to one row of this list: read, write, access; created, erased, ref change; added, removed. `where`, `once`, `interruptible`, `as name`, `erase`, `pause`, `together` and the scope are as with `on change`. Directly behind `on` and `once` these words with a bracket are kinds of events, even if the program has a function of that name. A variable can have such a name anyway.

The reaction knows `event`:

| Part | Is |
|---|---|
| `event.how` | what has happened, see below |
| `event.line` | the line that did it, or 0 when it was none (a file, the collector) |
| `event.value` | the value that was read or written; the first one; the last one; the item |
| `event.old` | with `write` and `ref change` the value before, or nothing when only something inside has changed |
| `event.place` | with `added` and `removed` the place, or the key of a map |

`event.how` is `"read"` or `"write"`; `"created"`; `"ref"`; `"added"` or `"removed"`; and for `erased` it is the cause: `"scope"`, `"removed"`, `"nothing"`, `"end"` or `"collected"`.

**read, write, access** take a variable or a field, `x`, `account.balance` or, in a class, `balance`.

1. The reaction runs after the statement, like all others. The value that was read is the one that the statement got; nothing can change it any more. What the condition of an `if` or `while` has read is told behind the first statement of the block.
2. One statement is one event, even if it reads x three times. More exactly: what waits together, as in `together`, is one event for each line.
3. What the reaction itself reads and writes, also in the functions that it calls, is no event for it. Neither is what a watch looks at to see whether something has changed. Other reactions count.
4. A variable is known by its name only. `let other = rows` and then `other.add(1)` is no `write(rows)`: `on added(rows)` and `on change(rows)` see that, because they compare. A field is found on all ways to its object.
5. `x += 1` reads and writes.

**created, erased, ref change, added, removed** look at the value after each statement that can have changed it, as `on change` does. So they see changes on all ways, also in the library.

6. `created` and `erased` take a variable, a place (`ages["Ann"]`), a value `T?` or a file. A place exists or not; a `T?` has a value or is nothing.
7. `added` and `removed` compare the list with a copy from before. What was there before and is not now was removed, and the other way round; so `rows[2] = 5` removes one item and adds one, and sorting does neither. In a map keys count: another value for a key is neither. Each item is one event. The places of `removed` are those before. This takes time for each change that grows with the list, and with the square of the part that is different.

**The end of a scope.** `on erased(x)` for a variable of the same block runs when the block is left, on every way: at its end, by `return`, `break` or `continue`, and by an error that passes through. `event.how` is `"scope"` and `event.value` the last value.

8. In a loop each round ends the scope of its variables, also of the variable of `for`. Those of a function end with the function, its arguments too.
9. What is to be done at the end of a block is done backwards, `defer` and watches: a `defer` below the first watch of the block runs before the reactions to `erased`, one above it runs after them. All watches of the block are still there when they run, and go behind them.
10. The reaction runs at once, also in another reaction and in `together`: afterwards x would be gone.
11. When the program ends, by its last line, `stop` or an error, all variables that `erased` watches end with `"end"`, those of open blocks too, behind the reactions of `on exit`.
12. When the variable belongs to a block further out than the watch, its scope ends after the watch. The compiler says so when nothing else can happen to it. A function value that has taken x along can still use it afterwards.
13. In a class a field ends with its object; there is `on erased(o) as Type` for that.

**All objects of a type.** `on created(o) as Account`, and `read`, `write`, `access` and `erased` in the same way, is `on data(o) as Account` for this kind only. o is the event, with the parts of `on data` and with `o.line`; `o.how` is as above. `read` and `write` tell of the fields: `o.member`. A write counts also when the value is the same. The type is a class or a role.

14. An object is erased when the collector finds that nobody can reach it. That is not the moment in which the last variable lets go: it can be much later, and it can be never. `o.how` is `"collected"`, `o.line` is 0. For an exact moment take `on erased(x)` for the variable, or `defer`. The compiler does not try to prove that an object never leaves its block.
15. The object is whole in this reaction, with all that it holds; so it can still be written to a file. It is given back at the next collection. If the reaction stores it somewhere it simply stays, and is not told a second time.
16. Only objects count that were made while the watch was there. Objects that still live at the end of the program are not told; the memory goes back as a whole.
17. The reactions run at the next end of a statement that makes such an object, of a loop round, or at the next wait.

### Keys, input, output, the end

```
on key(k)
    if k = "esc" then stop
end on
on input(x) from network(5), file("LOG.TXT") do say x.device, x.text
on output(t) to screen do append("SCREEN.LOG", t + "\n")
on interrupt(break)
    save_all()
    stop
end on
on idle do draw_next_star()
on exit do say "goodbye"
```

`where`, `do`, `as name`, `erase` and `pause` work as everywhere, and all of them end with their block.

`on key(k)`: k is a text, the character itself or `up`, `down`, `left`, `right`, `enter`, `esc`, `tab`, `backspace`, `home`, `end`, `pgup`, `pgdn`, `ins`, `del`, `f1` to `f12`, `ctrl+s`, `alt+x`. While `ask` waits, the keys belong to it. A program that was started with `&` hears no keys, no mouse and no Ctrl+C: they belong to the prompt, and `on key`, `on input` from the keyboard or the mouse and `on interrupt(break)` stay silent.

`held("left")` is yes while that key is down. The names are those of `on key`, and `space`, `shift`, `ctrl` and `alt`; another name is an error. It works with and without `on key`, and is no in a program started with `&`.

`on input(x) from` one or more devices:

| Device | `x` has, besides `x.device` |
|---|---|
| `keyboard` | `x.text`: a whole line, after Enter |
| `input` | `x.text`: a line of the standard input, also from a pipe or file; at its end the watch is over |
| `mouse` | `x.x`, `x.y` in cells, `x.button`, `x.wheel`; every press and release comes, none is lost |
| `network(port)` | `x.text`, `x.station`. At most three ports. `send(text, station, port)` sends; station 0 is everybody |
| `serial` | `x.text`: a line from the serial cable, without its end (LF, or CR LF); a line of more than 243 characters comes in pieces. `send_serial(text)` sends the text as it is, so a line needs its `\n` |
| `file(name)` | `x.text`: each line that was added; looked at every 500 ms, or `every` ... |
| `pin[n]` | `x.pin`, `x.level` |
| `any` | keyboard and mouse |

The serial port has one owner in the computer. The first `on input` from it or the first `send_serial` takes it, and the end of the program gives it back; while another program or `IPCONFIG /SERIAL ON` has it, both are errors of the kind `serial` with the code -5. A character that was damaged on the line is missing in its line, and only `serial.errors` tells. What comes in while the program is busy waits in the kernel, up to 2,187 characters. The other side can send whatever it likes, also characters that move the cursor: look at them before you `say` them, as the sample `TALK.TCT` does.

`on output(t) to screen`, `file(name)`, `network(port)`, `serial`, `pin[n]` or `any` tells what this program itself has written, after it was written, once for each statement. What the reaction writes does not set it off again. Other programs cannot be overheard.

`on interrupt(break)` is Ctrl+C. When the reaction has not run two seconds later, a second Ctrl+C ends the program. `on interrupt(pin(3))` is `on change(pin[3])`. `on interrupt(timer) times n` runs for every n ticks of 10 ms, and unlike `every` makes up for those that it missed. There are no handlers in the vector table: a program that is killed would leave a vector into free memory.

`on idle` runs while the program waits and nothing else happens, every 50 ms. `on exit` runs once at the end, whatever ends the program: the last line, `stop`, an error; only being killed does not. Watches on keys, input and `idle` keep the program running behind its last line; `output`, `interrupt(break)` and `exit` do not.

### on error

```
fun load(name: text)
    var tries = 0
    on error(e) where e.kind = "file"
        tries += 1
        if tries < 3 then retry
        say "no luck with", name, e.text
    end on
    on error(e) do say "line", e.line, e.text
    say file(name).text ?? "nothing"
end fun
```

`on error` takes every error of the statements behind it in its block, also from functions that they call. The block is over then: its `defer` runs and its watches end. The reaction runs, and the program goes on behind the block. `retry` runs the block again from the statement behind the `on error`. An error in the reaction itself goes outward. Several that stand together are looked at in their order, and the first one that fits takes it; when none fits, the error goes outward. One further down in the block comes first for what stands behind it. In the lines of the program itself, `on error` is the last word: the program ends with exit code 1.

`e` has `text`, `line`, `code` (the number of the system for files, network and serial port, else 0) and `kind`: `"own"` (from `fail`), `"number"`, `"place"`, `"nothing"`, `"memory"`, `"file"`, `"network"`, `"unfit"` (drive H refuses a value that a file outside cannot hold) `"damaged"` (a file whose check sum is wrong) or `"serial"`.

An error in a reaction goes to the `on error` of the block where that watch stands, not to whoever happened to change the value. `try` is for one step whose failure is expected, right where it happens; `on error` is for a whole block, and for watches.

### What it costs

The compiler follows each watched value through all functions it uses, and adds code only where one of its variables, fields or lists is changed. An assignment that nobody watches is the same machine code as in a program without watches. What the program does itself was measured in a loop, in cycles beyond those of the bare statement; the reaction is `n += 1`:

| Statement | Watched by | Not watched | No such watch alive | Reaction runs |
|---|---|---|---|---|
| `x = 1`, the same value | `on change(x)` | 0 | 5 | 510 |
| `x = i` | `on change(x)` | 0 | 5 | 1,030 (0.2 ms) |
| `x = i` | `on write(x)` | 0 | 8 | 2,120 |
| `s = x` | `on read(x)` | 0 | 17 | 2,090 |
| `a.n = i` | `on write(o) as A` | 0 | 11 | 2,380 |
| `a.n = i` | `on data(o) as A` | 0 | 11 | 2,430 (0.5 ms) |
| `l[0] = i`, a list with 9 items | `on added(l)` | 0 | 5 | 5,130 |
| a call of a function | `on erased(y)` in it | 0 | | 6,050, with beginning and end of the watch |

Not watched means that no watch in the source asks for it: the machine code is the same as without watches. A watch that is there but does not live (its block was left, it was erased) costs one load and one branch where the value is written, and two where it is read: at the place and at the end of the statement. A read in a tight loop is therefore cheap until somebody listens, and then each round costs 0.4 ms.

In a program that watches the system a loop round costs 5 cycles more (one load and a branch: 23 instead of 18 for `n += 1`), and programs that do not watch it pay nothing. From a change at a pin to the text on the screen it takes about 12,000 cycles (2.4 ms). A program that only waits takes about 0.2 % of the processor for a pin or a timer, and under 1 % for a file.

## Windows

```
window Counter "Counter" size 30 by 8
    var n = 0
    label shown at 2, 1 "Count: {n}"             # live, like every property of a control
    button less at 2, 3 "Less" enabled n > 0
    button more at 12, 3 "More"
    on more.clicked do n += 1
    on less.clicked do n -= 1
end window

show Counter()
```

The same program runs on the desktop WIN and on the text screen, through `<gui.h>` ([11-guest-windows.md](11-guest-windows.md)). Places and sizes are cells.

A window is a class: it has `let`, `var`, `fun`, `prop`, `new` and watches, and in addition controls and a menu. Behind its name stand its title, `size` columns `by` rows, and `grows` when the user may change the size. All of them may be left out. A control is a line `kind name at x, y size columns by rows` and its properties; the name, the size and all properties may be left out.

| Control | Properties | Happens |
|---|---|---|
| `label` | `text` | |
| `button` | `text`, `enabled` | `clicked` |
| `check` | `text`, `enabled`, `checked` | `changed` |
| `choice` | the same; of those that stand one after the other one is checked | `changed` |
| `field` | `text`, `enabled` | `changed`, `entered` (Enter) |
| `list` | `items` (a list of text), `row` (-1: none), `enabled`; `chosen` is the text in the row or nothing | `changed`, `taken` (Enter, double click) |
| `bar` | `value`, 0 to 100 | |
| `canvas` | `width` and `height` in pixels, 6 by 14 in a cell; `clear(colour)`, `line(x1, y1, x2, y2, colour)`, `fill(x, y, width, height, colour)`, `circle(x, y, radius, colour)`, `disc(...)`, `draw(x, y, text, colour)` | `mouse(m)` with `m.x`, `m.y`, `m.button` (left 1, right 3), `m.wheel` |
| the window | `title`, `cols`, `rows`, `closed` | `key(k)`, `menu(m)`, `closing`, `resized` |

A text behind the place needs no word in front of it; the others are named: `check big at 1, 1 "Big" checked yes`. A property is live: when what it is made of changes, the control changes. The other way round, what the user types or chooses is in `name.text`, `big.checked`, `who.row` at once, and `on change(name.text)` and labels that use it follow by themselves. A canvas has three trits as colour: `0t+--` is red, `0t+++` white, `0t---` black. An `&` marks the letter of the key.

`menu "&File\n &Open\tCtrl+O\n -\n &Quit\n"` gives the menu, `on menu(m)` the words of the entry that was taken.

`show w` opens the window and goes on; behind the last line the program runs as long as a window is open. `wait until w.closed` waits for it. `fun opened()` in a window runs when it is there: draw on a canvas there. A window that was closed has ended with all its watches; to show it again, make a new one. With `on closing` the program decides itself and calls `close()`.

All windows have `message(text, title, buttons)`, which gives the number of the button (`"&Yes|&No"`), `question(text, title, answer)` and `choose_file(pattern, title, name)`, `choose_new_file`, which give a text or nothing, and `copy_text(text)`.

The controls themselves are written in Tercet: `C:\LIB\WINDOWS.TCT`.

## The whole screen

```
graphics double
    var x = 0
    var over = no
    on key(k) do over = yes
    while not over
        screen.clear()
        screen.disc(x, 80, 9, screen.rgb(13, 9, -13))
        x = (x + 1) % screen.width
        screen.show()
    end while
end graphics
```

`graphics` ... `end graphics` is a block in which the screen is a picture. However it is left, at its end, by `break`, `return`, `stop` or an error, the text screen is there again with all that was written on it, and a message about an error can be read. What `say` writes in the block goes to the text screen and is seen afterwards. From a terminal of WIN the program gets the whole screen, and WIN has it back at the end.

| | Points | Colours | |
|---|---|---|---|
| `graphics` | 243 by 162 | 19,683, as numbers from -9841 to 9841 | drawing is seen at once |
| `graphics double` | the same | the same | all is drawn in a hidden picture, and `screen.show()` puts it on the screen |
| `graphics fine` | 648 by 486 | 27, from -13 to 13, and what they look like can be changed | seen at once |

| Orders | |
|---|---|
| `screen.clear(colour)` | fills the picture; without a colour it gets black |
| `screen.pixel(x, y, colour)`, `screen.at(x, y)` | sets a point, and gives the colour of one (0 beside the picture) |
| `screen.line(x1, y1, x2, y2, colour)` | |
| `screen.box(x, y, width, height, colour)`, `screen.fill(...)` | a frame, and a full one |
| `screen.circle(x, y, radius, colour)`, `screen.disc(...)` | a ring, and a full one |
| `screen.draw(x, y, text, colour)` | a text; x, y is its left upper corner |
| `screen.art(x, y, picture, plus, minus, zero)` | a small picture that is written as a text: `+`, `-` and `0` are points of three colours, `\n` begins the next row, and a blank leaves what is there. The last two colours may be missing; then `-` or `0` leave what is there, too |
| `screen.rgb(red, green, blue)` | the number of a colour; each part goes from -13 (dark) to 13. In `fine` it is the nearest of the 27 |
| `screen.palette(colour, red, green, blue)` | only in `fine`: from now on this number looks like that |
| `screen.show()` | waits for the next frame, of which there are 60 in a second; with `double` it shows the hidden picture then |

They have the names that a canvas has. What lies beside the picture is cut off. After `show()` with `double` the program draws in the picture from before the last one: draw everything anew. A colour out of range, an order without a picture, and a picture in a picture are errors that `catch` can take. While a program on another screen (Alt+F1 and so on) has two pictures, there is no memory for a third: `graphics` is then an error, "another program shows a picture now".

Keys come as always, with `on key(k)`. `mouse.x`, `mouse.y` and the `x` and `y` of `on input(m) from mouse` count points of the picture. `every frame do ...` is `every 16 ms`: for programs that wait for something else and move a little at each frame. A program that draws all the time has a loop with `screen.show()`, as above.

`graphics` is a word only at the beginning of a line with nothing, `fine` or `double` behind it, `frame` only behind `every`; a program that has its own `screen` keeps that. It needs no new call of the system: it stands on `<graph.h>` ([c-library.md](../os/c-library.md)).

## Data

```
packed Colour                      # three times three trits: one tryte
    red: 3
    green: 3
    blue: 3
end packed

table planets
    name       mass    moons
    "Earth"    1.0     1
    "Mars"     0.107   2
end table

for p in planets where p.moons > 0 sort by p.mass
    say p.name
end for

let names = [p.name for p in planets where p.mass < 1.0]
```

The number behind a field is its size in trits; together at most 18. A packed record is a value like a number: `d = c` copies it, `Colour(13, -13, 1)` makes one, `int(c)` is its number. A field is read and written with shifts and MSK. `table` makes a list of records. A comprehension is `[value for x in list where condition sort by key]`; `sort by -key` turns it round. `sum`, `count`, `least`, `most`, `first`, `any`, `all` take a list or a comprehension.

## Bytes

Files of binary computers hold bytes. Here they are a list of int, each 0 to 255:

```
let data = file("PHOTO.BMP").bytes               # list of int?, nothing when there is no file
if data is not nothing
    say data.int_at(18, "s4"), data.int_at(22, "s4")
end if
save("A.BIN", bytes(4660, "u2") + bytes(2.0, "r4 big") + [7, 255])
```

| Written | What it does |
| --- | --- |
| `list.int_at(place, form)`, `list.real_at(place, form)` | reads the number that begins at this place |
| `bytes(number, form)` | the bytes of an int or a real, as a list |
| `save(name, list)`, `append(name, list)` | writes the numbers of the list as bytes |

A form is a letter and the count of bytes: `u1` to `u8` from 0 up, `s1` to `s8` with a sign (two's complement), `r2`, `r4` and `r8` real numbers (IEEE 754). The lowest byte comes first; `"u4 big"` begins with the highest. What does not fit is an error of the kind `number`: 300 in `u1`, a `u4` above 193,710,244, an item that is no byte. A place outside of the list is one of the kind `place`. A real has base 3 inside: 2.0 is exact, 1.5 is not, and its bytes are those of the number next to it that the machine holds. The work is done by `<binary.h>` ([12](12-binary.md)).

A `u4` of a file may be too large for an int, and a `u8` nearly always is. `list.big_at(place, form)` reads it as a big, and `bytes(b, form)` writes one; the forms are `u1` to `u8` and `s1` to `s8`.

`data.check(name)` gives a check sum of the bytes as a text of small hexadecimal digits: `"crc32"` (8 digits, as in ZIP and PNG), `"sum16"` (4, the sum of the Internet, not yet inverted) and `"sha256"` (64). Another name is an error.

## Tables as text

```
let rows = (file("PLANETS.CSV").text ?? "").from_csv()          # list of list of text
for row in rows
    say row[0]
end for
save("OUT.CSV", [["name", "size"], ["Ada, the first", "3"]].to_csv())
```

One line for each row, commas between the columns. A column with a comma, a quote or the end of a line in it stands in quotes, and a quote in it is written twice. `from_csv(";")` and `to_csv(";")` take another character. Reading never fails: a quote that is not closed goes to the end of the text. Lines that end in CR LF are read, too, and an empty line is a row with one empty column. The rows may have different lengths.

## Other programs

```
let (code, output) = run("DIR C:\\SAMPLES")
if code = 0 then say output.length
let sorted = run("SORT", "pear\napple\n")[1]
```

`run(command)` gives the line to `COMMAND.EXE`, as if it was typed, waits for its end, and gives its exit code and all that it has written, also its messages about mistakes. The second argument is what the program reads; without it there is nothing to read, so a program that asks gets the end of the input and not the keyboard. Reactions wait until the program is over. A command that does not exist is no error: the output says it, and the code is not 0. Is there no shell or no memory for it, that is an error of the kind `file`.

## Pages for the web server

`use web` (`C:\LIB\WEB.TCT`) is for programs that `HTTPD /P` starts to make a page.

| Written | Gives |
|---|---|
| `fields()` | the fields of the address and of a form sent with `POST`, a map of text to text. `+` and `%XX` are undone, UTF-8 becomes characters |
| `posted()` | yes when the form came with `POST` |
| `html(t)` | the text with `&`, `<`, `>` and `"` written so that they are no tags. For everything that a visitor has typed |

## Matrices

`use matrix` brings the class `Matrix`, written in Tercet (`C:\LIB\MATRIX.TCT`): `Matrix([[3, 1], [3, 2]])`, `unit_matrix(size)`, `+`, `-`, `*`, `=`, `rows`, `columns`, `at(row, column)`, `times(factor)`, `on(numbers)` (the matrix times a column of numbers), `turned()`, `det()`, `inverse()` and `solve(numbers)`. Rows and columns count from 0. What does not fit fails with a sentence.

## Dates

`use dates` brings the class `Date`, written in Tercet (`C:\LIB\DATES.TCT`). It goes from the year 1 to 9999, with the calendar of today in all of them.

| Written | Gives |
|---|---|
| `now()`, `today()` | the clock; `today()` at 0:00 |
| `Date(2026, 12, 26)`, `Date(2026, 12, 26, 13, 45, 10)` | this moment. A 30th of February is an error of the kind `own` |
| `date_of("2026-12-26 13:45")` | a `Date?`, nothing when it is none; also only the date, and with seconds |
| `d.year .month .day .hour .minute .second` | int |
| `d.weekday`, `d.day_of_year`, `d.week` | 0 is Sunday, as with `clock.weekday`; 1 to 366; the week from Monday as ISO 8601 counts it |
| `d.plus(days: 3, hours: -1)` | another Date; also `minutes` and `seconds` |
| `d.plus_months(1)` | the same day of another month, or its last one: 31 January becomes 28 February |
| `a.days_since(b)` | int, whole days between the two dates, without their times |
| `a.seconds_since(b)` | int; an error when it is more than a word holds (6 years) |
| `a < b`, `a = b`, `a <=> b` | the earlier one is less |
| `d.format("%d.%m.%Y %H:%M")` | a text: `%Y %m %d %H %M %S`, `%a %A` the day, `%b %B` the month as a word, `%j` the day of the year, `%V` the week, `%%` |
| `say d` | `2026-12-26 13:45:10` |

There are no time zones: the clock of the machine has none.

## Pointers

`@x` is a pointer to a variable that may change, `@list[i]` to an item of a list, `@object.field` to a field that may change. `@p.value` is p, and `@p[i]` is `p + i`. The sign takes a whole operand: `@a[1].b` is a pointer to the field b.

A pointer is a value that never changes: the thing it shows into, a place there, and how many places there are. So

- the thing stays as long as the pointer does. A local variable with a pointer to it lives on when its function is over, as with a function value; each round of a loop makes a new one;
- a list keeps its pointers when it grows. When it gets shorter, a pointer behind its end is an error where it is used, not before;
- `p + n` may leave the thing. Only `p.value` and `p[i]` ask whether there is a place, and fail with the kind `place`. Of two things there is no `p - q`: that fails, too;
- `=`, `<` and `<=>` compare addresses.

Types: a `pointer to T` fits only a `pointer to T`, also when T is a child of a class. Operators: `+` and `-` with an int behind the pointer.

Watches: the compiler does not know to what a pointer shows. So all variables, fields and lists of T to which `@` stands somewhere count as one with all that is read through a `pointer to T`. `on change`, `when`, `once` and `live` compare values and are right, only looked at more often. For `on read`, `on write`, `on access` and `on data` the compiler writes a table of all variables and fields that are watched and have an `@`; what goes through a `pointer to T` looks up its address there. Around a call of C these places are compared.

`on write(p[a..b])`, `on write(p[a])` and `on write(p.value)` are watches of another kind: places in memory, with the chip U26 ([reference](../toolchain/tercet.md#places-in-memory)). `event` has `how`, `line`, `value`, `place`, `by` and `more`. What the reaction itself writes there is not told. When the list of p grows, the chip gets its new address.

What `is not nothing`, `is Circle` and an assignment tell of a variable is not used when `@` and its name stand anywhere in the program.

## Functions in C and assembly

`use "NAME.C"`, `use "NAME.ASM"`, `use "NAME.H"`: which functions are taken and how the types are translated stands in the [reference](../toolchain/tercet.md#functions-in-c-and-assembly). `TERCET` writes a first line `/* with C:\T\NAME.C */` into its C program for each `.C` and `.ASM`; `TCT` reads these lines, starts `CC -S -N name` for each C file, and gives all to `ASM`. `-N` ends the labels that only one file knows with its name, so that two files may have a `static` of the same name. `TCT /S` refuses to write a `NAME.C` that belongs to the program.

Of a C file the compiler reads functions, `struct`, `union`, `typedef`, `enum` and `#define` with a number, also in the headers that it includes; those in `<...>` only when a struct is missing. Conditions of the preprocessor are not looked at.

| In C | How it is done |
|---|---|
| a struct | a block of the collector or any other memory; the value is its address, and the fields lie as C has them |
| a function value | the address of one of 81 stubs (`tercet_call.asm`), which knows the function value and a small function that translates arguments and result. When all are taken, those whose address is nowhere in the memory of the program are free again |
| a function of the program that C announces | a C function with this name that translates and calls it |
| what C keeps | the collector asks the kernel for the memory of the program (system call 114) and takes each word in it, at any tryte, for an address |

## Close to the machine

| Written | Compiles to |
|---|---|
| `port[101]`, `port[100] = 5` | IN, OUT; only with the word `trusted` as the first line |
| `pointer(address, count)` | a pointer to trytes at this address; only with `trusted` |
| `min(a, b)` and `max` | on trits `&` and `\|`; on numbers CMP and BR3 |
| `agree(a, b)` | CNS, consensus |
| `decimal` + and - | ADD, DAA, ADC, DAA |
| `list.copy()`, `list.fill(x)` | the block mover, when it is long enough |
| `cycles()` | MFS CYC |

## Limits of version 1

A list has up to 500,000 items, a text up to 999,997 characters, a map up to 118,098 entries, and no program has more than about 700,000 trytes. What does not fit is an error at run time that can be caught. When the memory is full because of many small values and not one large one, the message can be without a line. A width in a text goes up to 243.

A program with windows takes 20 to 30 seconds to compile at 5 MHz, nearly all of it for the assembly of the library for windows. A window has at most 60 controls and no parent, and at most 5 windows are open. `say` while a window is open on the text screen writes over it.

Reactions that become due together run in the order in which they stand in the source.

`on output` sees `say`, `write`, `save`, `append`, `send`, `send_serial` and pins, not text from `clear_screen`.

What a file or program did between two looks is not seen. When more than 80 changes at the pins wait, those behind them are lost, but not the level at the end. `network.stations` is not there: asking all stations takes too long for a watch.

A watch does not see through a function value that is called in its condition, and it does not see memory that something else than Tercet changes. All lists of the same type count as one when the compiler decides where to look, so many changes to other lists of that type cost a comparison.

No threads of its own (events instead), no lines of assembly inside a program (a file of it can be [used](#functions-in-c-and-assembly)), no methods added to a type from outside. A series is no value, and `yield` stands only in the function that gives the series ([Series](#series)). A set has ints or texts, as the keys of a map. A big has no trits to look at.

What is left out of the newer parts, and why:

- Only a class has an `of`, no role, choice or packed record: one way to leave a type open is enough for the programs that this machine can hold.
- `x is Stack` cannot ask for a class with an open type, because at run time each `Stack of int` is a class of its own. A child with its own name can be asked for.
- A class with an open type that nobody uses is only read, not checked: nothing says what its T would be.
- `(Stack of int)?` needs its brackets; `Stack of int?` is a stack of values that may be nothing.
- No set comprehension: `[x * x for x in l].to_set()` does it.
- `big` has no literal of its own, no `/` and no way to `decimal`: write `big("...")`, `//`, or `real(b)`.
- `run` gives the output when the program is over, not while it runs, and reactions wait so long.
- No time zones and no summer time, because the clock of the machine knows none.
- Base64, hexadecimal and other codings of bytes are not there; they are a few lines in Tercet.
- `at` follows a clock that is set. Only when it is set back by more than a day while the program sleeps, the program still waits for the old day.

A comprehension has one `for`. A function cannot stand inside a block, and a watch in a function stands below the local variables that it names.

A module is one file, and its names are those of the program. The compiler refuses what it cannot do; it never makes a wrong program quietly.
