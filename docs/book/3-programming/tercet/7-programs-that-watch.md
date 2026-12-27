# Tercet 7: programs that watch

**Level:** College to Advanced. Sections 1 to 3 can be read at School level; sections 10 and 11 are Advanced.
**You need:** chapters [1](1-first-steps.md) to [6](6-classes-roles-choices.md).
**You will have:** `live` values, `on change`, `when` and `once`, `together`, named watches and how long a watch lives, watching all objects of a type with `on data`, the exact rules for the order in which reactions run, and the same ideas in Python written by hand.

This is the heart of Tercet. In most languages a program says **how** to do things, in order, and *you* remember to update the label when the number changes. In Tercet a program also says **what shall happen when something changes**, and the compiler sees to it that it does. The rules are in [the contract](../../../spec/10-tercet.md#watching); this chapter teaches them with programs. Every program was run on the machine, and every Python program with Python 3.12.

## 1. The idea

```tercet
var price = 10
var count = 2
live total = price * count

on change(total) from old do say "total: {old} -> {total}"
when total > 50 do say "a large order"
once count = 0 do say "nothing left"

count = 3
price = 10
price = 20
together
    price = 1
    count = 0
end together
```

```text
total: 20 -> 30
total: 30 -> 60
a large order
total: 60 -> 0
nothing left
```

Nothing in the last lines of this program says "now print the total" or "now check whether the order is large". They only change `price` and `count`. Look at the first four lines:

- `live total = price * count` is a value that **follows others**. It is worked out when it is read, so it is never old, and it costs nothing while nobody asks.
- `on change(total) from old do ...` runs **each time `total` gets another value**, with the value from before in `old`.
- `when total > 50 do ...` runs **each time the condition becomes true** (not while it stays true).
- `once count = 0 do ...` runs **once**, the first time it is true.

Then the changes. `count = 3` makes `total` 30, and the first reaction runs. `price = 10` changes nothing (the same value again is **no change**), so nothing is printed. `price = 20` makes 60: the reaction runs, and so does `when`. The block `together ... end together` makes two changes into **one**: the total went from 60 to 0 in one step, so `60 -> 0` was said once, and the `once` ran. If the two changes were seen one by one, there would be a `60 -> 3` first, a total that no one chose.

### In Python, by hand

In Python, `live` is a `@property` that is worked out when read. What is missing is the call to the reaction: every setter has to check, and tell. This is `INTRO` written that way, without `when` and `once` and without `together`:

```python
class Order:
    def __init__(self):
        self._price = 10
        self._count = 2
        self.on_total = []

    @property
    def total(self):                      # worked out when it is read, like 'live'
        return self._price * self._count

    def _set(self, field, value):
        old = self.total
        setattr(self, field, value)
        if self.total != old:             # and the program has to look, after every setter
            for watcher in self.on_total:
                watcher(old, self.total)

    price = property(lambda self: self._price, lambda self, v: self._set("_price", v))
    count = property(lambda self: self._count, lambda self, v: self._set("_count", v))

order = Order()
order.on_total.append(lambda old, new: print(f"total: {old} -> {new}"))
order.count = 3
order.price = 10
order.price = 20
order.price = 1
order.count = 0
```

```text
total: 20 -> 30
total: 30 -> 60
total: 60 -> 3
total: 3 -> 0
```

Two changes (`price = 1`, then `count = 0`) gave **two** reactions, and the class had to be written for this one purpose. Python has libraries for it (`traitlets`, `reactivex` and others), but none in the standard library, and none that the language checks. Tercet has the idea built into assignment.

## 2. `on change`

The same value is **no change**. Values are compared, not places in memory. For objects, "the same" means the same object.

```tercet
var name = ""
var scores: list of int? = [nothing, nothing, nothing]
on change(name) from old
    say "{old} is now {name}"
end on
once name = "Ada" do say "Hello, Ada"
once set(scores[2])
    say "the third score is in"
end once
name = "Bob"
name = "Bob"
name = "Ada"
name = "Cid"
name = "Ada"
scores[1] = 5
scores[2] = 7
scores[2] = 8
```

```text
 is now Bob
Bob is now Ada
Hello, Ada
Ada is now Cid
Cid is now Ada
the third score is in
```

In the output, the first line begins with a space: the old value of `name` was the empty text. `name = "Bob"` the second time changes nothing and says nothing. `once name = "Ada"` ran at the first `Ada`, and never again. `once set(scores[2])` waited until the third score was *there* (not `nothing`), and ran when it came. The place `scores[2]` is a place in a list, and a watch on a place works as on a variable.

```tercet
var a = 1.5
var l = [1, 2]
var t = "x"
on change(a) do say "a"
on change(l) do say "l"
on change(t) do say "t"
a = 1.5
a = a + 0.0
l = [1, 2]
l[0] = 1
t = "x" + ""
say "nothing until here"
a = 2.5
l[0] = 2
l.add(5)
l.pop()
t = "y"
```

```text
nothing until here
a
l
l
l
t
```

For a real, a list and a text the same rule holds: the changes to `a` and `t` that do not change the value are silent; `l[0] = 2` is a change, and so are `l.add(5)` and `l.pop()` (each changes the list).

The by-hand version of `FIRST` in Python is a class that compares and calls (see below); it works, and it is written once for each thing that you wish to watch.

```python
class Var:
    """What 'on change(x) from old' does, written by hand."""
    def __init__(self, value):
        self.value = value
        self.watchers = []

    def set(self, value):
        if value != self.value:
            old, self.value = self.value, value
            for watcher in self.watchers:
                watcher(old, value)

name = Var("")
name.watchers.append(lambda old, new: print(f"{old} is now {new}"))
for value in ["Bob", "Bob", "Ada", "Cid", "Ada"]:
    name.set(value)
```

```text
 is now Bob
Bob is now Ada
Ada is now Cid
Cid is now Ada
```

## 3. `live`

A `live` value is a **name for a calculation**. `live total = price * count` is not stored: each time `total` is read, `price * count` is worked out again. It is therefore never out of date, and reactions can watch it as any variable (`on change(total)`). In a class it is a property. A `live` cannot be assigned to, and a circle (`live a = b`, `live b = a`) is a mistake of the compiler.

```tercet
var price = 10
var count = 3
live total = price * count
live text = "{total} coins"
on change(total) from old do say old, "->", total, text
on change(price) do say "price", price, total
price = 11
count = 4
say total, text
together
    price = 22
    count = 2
end together
```

```text
30 -> 33 33 coins
price 11 33
33 -> 44 44 coins
44 44 coins
price 22 44
```

The rule shown here is: **no reaction sees a live value that is out of date**. When `price` became 11, the reaction to `total` said `30 -> 33 33 coins`, with `text` (another live value that uses `total`) already new; then came the reaction to `price` (it stands second in the source). `count = 4` gave `33 -> 44`. In the `together` block `price` became 22 and `count` 2, so `total` was 44 again: it did **not** change, and only the reaction to `price` ran.

## 4. `when` and `once`

`when condition` runs each time the condition **becomes** `yes`. Because a truth has three values, it may have parts for the other two: `maybe` and `else`. Each part runs when the condition *changes to* its value. The state at the beginning runs nothing.

```tercet
var n = 0
when n > 2
    say "large"
else
    say "small"
end when
when n % 2 = 1 do say "odd", n
n = 1
n = 3
n = 5
n = 4
n = 0
```

```text
odd 1
large
small
```

At the start `n` is 0, so `n > 2` is `no`, and nothing is said. When `n` went to 1, `n % 2 = 1` became true: `odd 1`. At 3: `large` (the condition `n > 2` became true) but `n % 2 = 1` stayed true, so no second `odd`. At 5 nothing changes in either. At 4: `n > 2` stays true, odd goes false. At 0 the large condition went to `no`, and the part `else` ran: `small`.

```tercet
var door = maybe
when door
    say "open"
maybe
    say "the sensor does not answer"
else
    say "closed"
end when
door = yes
door = yes
door = maybe
door = no
door = yes
var level: int? = nothing
when level > 5
    say "high"
else
    say "not high"
end when
level = 3
level = 7
level = nothing
```

```text
open
the sensor does not answer
closed
open
high
not high
```

A condition about a missing value is `maybe`, not an error: `level > 5` is `maybe` while `level` is `nothing`, and `maybe` goes to `else` when `when` has no part for it (the second `when`; see [chapter 3](3-choices-and-loops.md)). So `level = 3` (from `maybe` to `no`) said nothing: both go to `else`. `level = 7` said `high`, and `level = nothing` went back to `else`. The first `when` has three parts, and a sensor that goes `yes`, `maybe`, `no`, `yes` runs each in turn.

`once` is for what happens a **first time**. If the condition is true when `once` is reached, the reaction runs at once.

```tercet
var n = 5
once n = 5 do say "at once"
once n > 7
    say "later", n
end once
n = 6
n = 8
n = 1
n = 9
say "end"
```

```text
at once
later 8
end
```

`once n = 5` was true from the start and ran at once. `once n > 7` ran when `n` went to 8; at 9 nothing, because `once` ended.

The three, side by side:

| | Runs | The condition is already true at the start |
|---|---|---|
| `on change(x)` | each time `x` gets another value | not a change: nothing |
| `when c` | each time `c` becomes `yes` (parts for `maybe` and `else`) | nothing: the state at the beginning runs nothing |
| `once c` | the first time `c` is `yes`, then never | runs at once |

## 5. When exactly

The contract has eight rules. Here they are with a program for each.

**1. The same value is no change.** (`SAME` above.)

**2. A reaction to a change of data runs directly after the statement that made the change**, also deep inside a function. If that statement stands in a reaction, the new one **waits** until the present one is over. Reactions never interrupt each other (unless one says `interruptible`, section 11). A reaction to the clock, pins, keys and files runs between two rounds of a loop.

```tercet
var x = 0
var y = 0
on change(x)
    say "x begins", x
    y = x * 10
    say "x ends", y
end on
on change(y) do say "y is", y
x = 1
say "after"
x = 2
```

```text
x begins 1
x ends 10
y is 10
after
x begins 2
x ends 20
y is 20
```

`x begins 1` and `x ends 10` come together; only then, `y is 10`. The reaction to `y` could not run in the middle of the reaction to `x`. That is why a reaction can change several things and **never sees another reaction half done**.

**5. Several reactions to one change run in the order in which they stand in the source.**

```tercet
var x = 0
on change(x) do say "first"
when x > 0 do say "second"
on change(x) do say "third"
x = 1
```

```text
first
second
third
```

**4. `together`** makes several changes one: the reactions run at its end, each at most once, and `old` is the value from before the block. That also holds when the block is left by `return` or a failure.

```tercet
var a = 1
var b = 1
on change(a, b) from (x, y) do say x, y, "->", a, b
on change(a) from old do say "a", old, a
together
    a = 2
    b = 2
    a = 3
    say "inside"
    together
        b = 5
    end together
    say "still inside"
end together
together
    a = 9
    a = 3
end together
say "no change"
fun f() -> int
    together
        a = 4
        return a + 1
    end together
end fun
say f()
try
    together
        b = 6
        fail "out"
    end together
catch e
    say e
end try
```

```text
inside
still inside
1 1 -> 3 5
a 1 3
no change
3 5 -> 4 5
a 3 4
5
4 5 -> 4 6
out
```

`inside` and `still inside` came first; the reactions ran at the end of the outer block: one for the pair `(a, b)` (`1 1 -> 3 5`) and one for `a` (`1 -> 3`), though `a` was set twice, and the inner `together` ran none of its own. In the second block `a = 9`, then `a = 3` put `a` back to what it was, so there was **no change** at its end. At the end, `f()` leaves a `together` by `return` and the reactions still run (`3 5 -> 4 5`), and a `fail` in the last block does not stop `4 5 -> 4 6` from being said before `out`.

**6. Reactions that set each other off without end are stopped after 1,000 rounds**, with an error that names them and their lines:

```tercet
var a = 0
var b = 0
on change(a) do b += 1
on change(b)
    a += 1
end on
say "start"
a = 1
```

```text
start
ENDLESS.TCT(3): error: these reactions set each other off without end: on change(a) in line 3, on change(b) in line 4
```

**7. An error in a reaction goes out through the statement that set it off**, and `try` around that statement catches it:

```tercet
var x = 0
on change(x)
    if x = 2 then fail "two"
    say "good", x
end on
try
    x = 1
    x = 2
    say "not here"
catch e
    say e
end try
x = 3
x = 2
```

```text
good 1
two
good 3
ERRORR.TCT(3): error: two
```

The first `x = 2` stands in the `try`, so the `fail` of the reaction (line 3) is caught there: `two`. Then `x = 3` is fine. The last `x = 2` stands outside any `try`, and the program ends with the line of the `fail`. (Compare [chapter 5](5-functions-and-errors.md), where `on error` is also described. An error in a reaction goes to the `on error` of the **block in which that watch stands**.)

**3. No reaction sees a live value that is out of date** (`LIVE` above), and **8.** a place that is not there is no mistake for a watch: a condition is `maybe` until it is. `on change` runs when the place comes into being, with `nothing` as the value before.

## 6. What a watch can look at

`on change(x)` takes any value: a variable, a **field** (`shop.price`), a place in a list or map (`ages["Ann"]`), a whole list or a whole map, a `live` value, or something computed from them, also by functions.

```tercet
class Shop
    var price = 1
    var name = "a"
    fun raise()
        price += 1
        deeper()
    end fun
    fun deeper()
        name = name + "!"
    end fun
end class
let shop = Shop()
let other = Shop()
on change(shop.price) from old do say "price", old, shop.price
on change(shop.name) do say "name", shop.name
other.price = 7
shop.raise()
shop.price = 9
other.raise()
var current = shop
on change(current.price) do say "current", current.price
current = other
shop.price = 10
other.price = 20
```

```text
price 1 2
name a!
price 2 9
current 8
price 9 10
current 20
```

The watch on `shop.price` followed the field **through the methods** (`raise` changed the price and called `deeper`, which changed the name), and said nothing for `other`. `on change(current.price)` follows the variable `current` too: when `current = other` made it point at another object, its price (8) was a change (`current 8`), and from then on the watch looked at `other`: `shop.price = 10` gave only the first watch, `other.price = 20` the second.

```tercet
var ages = {"Bob": 1}
var l = [1, 2]
var grid = [[1, 2], [3, 4]]
on change(ages["Ann"]) from old do say "Ann", old, ages["Ann"]
on change(l[2]) from old do say "third", old, l[2]
on change(grid) from old do say old, "->", grid
on change(ages) do say ages
let alias = grid[1]
ages["Bob"] = 2
ages["Ann"] = 5
ages["Ann"] = 6
ages.remove("Ann")
l[0] = 9
l.add(3)
l[2] = 4
alias[0] = 7
l.sort()
l.reverse()
l.fill(1)
l.insert(0, 5)
l.clear()
```

```text
{"Bob": 2}
Ann nothing 5
{"Bob": 2, "Ann": 5}
Ann 5 6
{"Bob": 2, "Ann": 6}
{"Bob": 2}
third nothing 3
third 3 4
[[1, 2], [3, 4]] -> [[1, 2], [7, 4]]
third 4 9
third 9 2
third 2 1
```

A map or list that is watched whole (`on change(ages)`) is told about every change to it, also through `add`, `sort` and `remove`. A place is watched by its key or number. `grid[1]` has an alias, and a change through the alias is seen by the watch on `grid`, because it is the same list.

## 7. How long a watch lives

A watch belongs to **the block in which it stands** and is gone when the block is left, in every way. Each round of a loop and each call of a function has its own. Outside of all blocks it lives as long as the program. In a class it belongs to the object: it begins when `new` is through, and it does not keep the object alive. A copy made by `with` has watches of its own.

```tercet
var x = 0
fun look()
    on change(x) do say "in look", x
    x += 1
end fun
fun early(n: int) -> int
    on change(x) do say "in early", x
    x += 1
    if n = 1 then return 5
    if n = 2 then fail "early"
    x += 1
    return 6
end fun
look()
x += 1
say early(1)
x += 1
try
    say early(2)
catch e
    say e
end try
x += 1
say early(3)
x += 1
for i in 1..3
    on change(x) do say "round", i
    if i = 2 then continue
    x += 1
    if i = 3 then break
end for
x += 1
if x > 0
    on change(x) do say "if", x
    x += 1
end if
x += 1
say "end"
```

```text
in look 1
in early 3
5
in early 5
early
in early 7
in early 8
6
round 1
round 3
if 13
end
```

`in look 1`: the watch in `look` lived during that call only, so the next `x += 1` outside said nothing. `early(1)` left by `return`, `early(2)` by a failure, `early(3)` by its end: each had its watch for exactly as long as it ran. In the loop, the watch of each round was gone at the end of the round, and in round 2 `continue` left it; the output shows `round 1` and `round 3`. And the same for `if`.

```tercet
var turn = 0
fun count(n: int)
    var hits = 0
    let own = n * 10
    on change(turn)
        hits += 1
        say "call {n}: {hits}, {own}"
        return
    end on
    turn += 1
    if n > 0 then count(n - 1)
    var local = 1
    on change(local) from old do say "local", old, local
    local = n + 2
end fun
count(1)
turn += 1
```

```text
call 1: 1, 10
call 1: 2, 10
call 0: 1, 0
local 1 2
local 1 3
```

Each call of `count` has its own watch, with its own `hits` and its own `own`. A watch in a function stands below the local variables that it names.

### Names, pause and erase

`on change(x) as w` gives the watch a name. `w.active` says whether it lives; `w.pause()` and `w.resume()` stop and start it (what changed in between is **not** made up for); `erase w` ends it, a second time is no error; `erase` alone, inside a reaction, ends its own watch; `erase change(x)` ends every `on change(x)` of the call or object.

```tercet
var x = 0
on change(x) as first do say "first", x
on change(x) as second
    say "second", x
    if x = 3 then erase
    say "goes on"
end on
once x = 100 as third do say "never"
say first.active, second.active, third.active
x = 1
erase first
erase first
x = 2
x = 3
x = 4
say first.active, second.active, third.active
erase third
x = 100
var kept: watch? = nothing
if x = 100
    on change(x) as inner do say "inner", x
    kept = inner
    x = 101
end if
x = 102
if kept is not nothing then say kept.active
once x = 103 as last do say "once"
x = 103
say last.active
```

```text
yes yes yes
first 1
second 1
goes on
second 2
goes on
second 3
goes on
no no yes
inner 101
no
once
no
```

```tercet
var x = 0
on change(x) from old as w do say old, x
x = 1
w.pause()
say w.active
x = 2
x = 3
w.resume()
x = 4
once x = 6 as o do say "six"
o.pause()
x = 6
x = 7
o.resume()
x = 8
x = 6
```

```text
0 1
yes
3 4
4 6
6 7
7 8
8 6
six
```

The name has the type `watch` and can be kept in another variable (`kept`), and that does not make the watch live longer: `kept.active` was `no`, because the block was over.

### In a class

```tercet
class A
    var x = 0
    on change(x) do say "A", x
end class
class B is A
    var y = 0
    on change(x) do say "B", x
    live both = x + y
    when both > 5 do say "both", both
end class
let a = A()
let b = B()
a.x = 1
b.x = 2
b.y = 9
let c = b with (x: 7)
c.x = 8
```

```text
A 1
A 2
B 2
both 11
A 8
B 8
```

A child class has the watches of its parent (the `A x` lines come with `B`'s), and a copy has watches of its own (`c.x = 8` ran both).

```tercet
var made = 0
class Part
    var size = 0
    let filling: list of int
    new() do
        self.filling = list(100, 1)
        made += 1
    end new
    on change(size) from old do say "size", old, size
    when size > 5 do say "large"
end class
let p = Part()
p.size = 3
p.size = 7
fun many()
    for i in 1..500
        let q = Part()
    end for
end fun
let before = collect()
many()
say made, collect() - before < 30_000
p.size = 1
```

```text
size 0 3
size 3 7
large
501 yes
size 7 1
```

The object `p` has a watch on `size`, and so did 500 objects that were made and thrown away. A watch does **not** keep its object alive: the collector took the 500, and `collect() - before < 30_000` says so. (Their words are free for other use.)

## 8. All objects of a type: `on data`

So far a watch looked at a place that you named. `on data(o) as Order` watches a **type**: it runs when an object of that type (or of a child class, or with that role) is made, when a field of **any** of them changes, and when a variable, field or place gets another one. It does not matter where the objects are, and not whether they existed when the watch began.

```tercet
class Order
    var total = 0
    var who = "nobody"
    var items: list of text = []
    new(who: text) do
        self.who = who
    end new
    fun pay(n: int)
        total -= n
    end fun
end class
on data(o) as Order
    say o.how, o.name, o.member, o.old, "->", o.new, "|", o.value.who
end on
var cart = Order("Ann")
cart.total = 5
cart.total = 5
cart.pay(2)
cart.items.add("tea")
cart.items[0] = "milk"
let first = cart
cart = Order("Bob")
first.who = "Eve"
cart = first
var all = [first]
all.add(cart)
```

```text
made cart nothing nothing -> nothing | Ann
changed cart total 0 -> 5 | Ann
changed cart total 5 -> 3 | Ann
changed cart items nothing -> ["tea"] | Ann
changed cart items nothing -> ["milk"] | Ann
made cart nothing nothing -> nothing | Bob
changed first who Ann -> Eve | Eve
set cart nothing Order -> Order | Eve
set cart nothing nothing -> Order | Eve
```

The event `o` has `o.value` (the object), `o.how` (`made`, `changed` or `set`), `o.name` (the first variable of the program that holds it, or nothing), `o.member` (the field that changed), and `o.old` and `o.new` (as `say` writes them). Look at the lines: `cart = Order("Bob")` is **one** change (`made`, not `set` as well); changing `first.who` is `changed` for an object that now has the name `first`; and `cart = first` is `set`, from an `Order` to an `Order`. `cart.items.add("tea")` is a change of `items`, found because it went **through the object**. (A list changed by another variable is seen by `on change(cart.items)` and not here.)

Three more things:

- `named a, c` looks only at these variables of the program. For numbers, texts, lists and so on it is **required**: there are too many of them to watch.
- `where` chooses, and `when data(o) as T where ...` and `once data` work as for variables.
- Inside `together`, several changes of one field are one.

```tercet
class Dog
    var age = 1
end class
on data(d) as Dog named a, c do say d.name, d.how, d.value.age
var a = Dog()
var b = Dog()
var c = Dog()
b.age = 9
c.age = 5
a.age = 4
b = c
b.age = 6
a = b
```

```text
a made 1
c made 1
c changed 5
a changed 4
c changed 6
a set 6
```

Only the variables `a` and `c` were named, so the events of `b` were not seen, until `b = c` made it hold the same object as `c` (it is then `c` that the event names).

```tercet
class Order
    let id: int
    var total = 0
    new(id: int) do
        self.id = id
    end new
end class
once data(o) as Order where o.value.total > 1000 do say "large", o.value.id
when data(o) as Order where o.value.total > 10
    say "over", o.value.id
else
    say "under", o.value.id
end when
let a = Order(1)
let b = Order(2)
a.total = 5
a.total = 11
b.total = 2000
b.total = 3000
a.total = 12
a.total = 3
a.total = 50
```

```text
over 1
large 2
over 2
under 1
over 1
```

In the last program every order has its own state: the `when` ran for `a` the moment its total went over 10 (`over 1`), for `b` at 2000 (`over 2`, and the `once` said `large 2` first, because it stands first in the source), and the `else` for `a` when it fell to 3 (`under 1`). `a.total = 50` was `over 1` again: a **new** crossing.

The sample `BANK.TCT` in `C:\SAMPLES` uses `on data`, `when data`, `live` and `together` in 43 lines. The money is `decimal`, so no sum is rounded. Run `TCT /R C:\SAMPLES\BANK.TCT`:

```tercet
# BANK.TCT - money in decimal numbers, and a bank that watches itself.

class Account
    let owner: text
    var balance = 0.00d
    new(owner)
    fun pay(amount: decimal)
        if amount > balance then fail "{owner} has only {balance}"
        balance -= amount
    end fun
end class

let ada = Account("Ada")
let bert = Account("Bert")
var grown = 0.00d

# These four run by themselves, wherever an account changes.
on data(a) as Account do say "  {a.value.owner}: {a.old} -> {a.new}"
when data(a) as Account where a.value.balance > 1000.00d do say "  {a.value.owner} is rich now"
live total = ada.balance + bert.balance
on change(total) from before
    say "  the bank holds {total}"
    grown += total - before
end on

say "Ada brings 1200.50"
ada.balance += 1200.50d

say "Ada gives Bert 300.25"
together                                   # nobody sees the moment in between
    ada.pay(300.25d)
    bert.balance += 300.25d
end together

say "Bert wants to pay 999.99"
try
    bert.pay(999.99d)
catch e
    say "  No:", e
end try

say "Ten times ten cents are exactly", sum([0.10d for i in 1..10])
say "The bank has grown by", grown
```

```text
Ada brings 1200.50
  Ada: 0.00 -> 1200.50
  Ada is rich now
  the bank holds 1200.50
Ada gives Bert 300.25
  Ada: 1200.50 -> 900.25
  Bert: 0.00 -> 300.25
Bert wants to pay 999.99
  No: Bert has only 300.25
Ten times ten cents are exactly 1.00
The bank has grown by 1200.50
```

Each line starting with two blanks was written by a watch. Nobody calls them: they run **wherever an account changes**. The `together` block moved 300.25 from Ada to Bert, and the total of the bank (a `live` sum) did not change in between, so no `the bank holds` line was said for it. The second reaction `Ada is rich now` comes from `when data(a) as Account where a.value.balance > 1000.00d`.

## 9. Names that come later

A watch of the program itself can name variables that are declared **further down**. Until the variable has its first value, a condition is `maybe`; the first value counts for `when` and `once`, and it is no change for `on change`:

```tercet
once x = 5 do say "five"
once set(who) do say "who is", who
on change(x) from old do say old, "->", x
when double > 11 do say "double", double
when both() > 100 do say "both"
live double = x * 2
fun both() -> int = x * y
erase change(z)
on change(z) do say "z", z
say "nothing yet"
var x = 5
var who = "Ann"
x = 6
var y = 50
x = 7
var (z, last) = (1, 2)
z = 3
```

```text
nothing yet
five
who is Ann
5 -> 6
double 12
both
6 -> 7
z 3
```

The watches in the first lines named `x`, `who`, `double` and `z` before they were made. `nothing yet` was said before any of them ran. Then `var x = 5` gave `once x = 5` its chance: `five`. And so on.

A name that **never** exists gives a warning, and the program is made all the same:

```tercet
var total = 1
on change(totl) from old do say old
on change(total) do say "total", total
when missing > 1
    say "never"
end when
fun f()
    var secret = 1
    secret += 1
end fun
once secret = 2 as s do say "never"
total = 2
say s.active
erase change(tota)
erase s
```

```text
WARN.TCT(2): warning: nothing is ever called 'totl'; this watch never runs. Did you mean 'total'?
WARN.TCT(4): warning: nothing is ever called 'missing'; this watch never runs
WARN.TCT(11): warning: 'secret' exists only inside of the function f, line 8, and cannot be seen here; this watch never runs
WARN.TCT(14): warning: nothing is ever called 'tota'; this erases nothing
total 2
no
```

The messages say which watch never runs, and offer the name that was probably meant. `secret` is a variable inside of a function, and cannot be seen from outside.

## 10. Kinds of events

`on change(x)` compares values. Other words ask for something else, and stand in its place:

| Word | Runs when |
|---|---|
| `read(x)` | a statement has read `x` |
| `write(x)` | something was assigned to `x`, also an equal value |
| `access(x)` | read or write |
| `created(x)`, `erased(x)` | `x` has a value and had none; it had one and has none any more |
| `ref change(x)` | `x` holds another object, list or map (not: its content changed) |
| `added(x)`, `removed(x)` | an item came into the list or map `x`, or went |

Words of one row can stand together (`on read, write(x)`). `where`, `once`, `as name`, `interruptible` and `erase` work as with `on change`. The reaction knows `event`:

| Part | Is |
|---|---|
| `event.how` | `"read"`, `"write"`, `"created"`, `"ref"`, `"added"`, `"removed"`; for `erased` the cause |
| `event.line` | the line that did it, or 0 when no line did (a file, the collector) |
| `event.value`, `event.old` | the value, and with `write` the one before |
| `event.place` | with `added` and `removed` the place, or the key of a map |

### Which line did it?

The sample `JAR.TCT` finds out who has been at the biscuits. It watches its own variable `jar`: every write that makes it smaller is booked on the line that did it. It also counts the reads of `prices`, and says goodbye to each guest when his variable ends.

```tercet
# JAR.TCT - who has been at the biscuits? The program watches its own variables, and names the line.

var jar = 20
var prices = {"tea": 3, "milk": 2, "jam": 5}
var looks = 0
var taken: map of int to int = {}                   # line -> biscuits

on write(jar) where event.value < (event.old ?? 0)
    let line = event.line
    taken[line] = (taken.get(line) ?? 0) + (event.old ?? 0) - event.value
end on

on read(prices) do looks += 1                       # nothing in the shop has to know that we count

fun breakfast()
    let guest = "Bert"
    on erased(guest) do say guest, "goes home. In the jar:", jar
    jar -= 2
    say "breakfast costs", prices["tea"] + prices["milk"]
end fun

fun cleaning()
    let maid = "Mrs Dust"
    on erased(maid) do say maid, "goes home. In the jar:", jar
    for shelf in 1..3
        say "shelf", shelf, "is clean"
        if jar > 10 then jar -= shelf               # so it was her
    end for
end fun

breakfast()
cleaning()
jar += 5                                            # new ones: nobody asks who brought them
breakfast()

say
say "Somebody looked at the prices {looks} times."
for (line, count) in taken
    say "Line {line} has taken {count} biscuits."
end for
```

```text
breakfast costs 5
Bert goes home. In the jar: 18
shelf 1 is clean
shelf 2 is clean
shelf 3 is clean
Mrs Dust goes home. In the jar: 12
breakfast costs 5
Bert goes home. In the jar: 15

Somebody looked at the prices 2 times.
Line 18 has taken 4 biscuits.
Line 27 has taken 6 biscuits.
```

`event.line` is the line of the statement that wrote: 18 is `jar -= 2` in `breakfast` (called twice, 2 biscuits each), 27 is `jar -= shelf` in `cleaning`. The line `jar += 5` is not booked, because the `where` asks only for smaller values. Nobody in `breakfast` had to call the counter: the watch stands outside.

In Python the line is the frame of the caller. Written by hand, for one variable:

```python
import sys

class Watched:
    """What `on write(x)` tells, written by hand: the value, the one before, the line."""
    def __init__(self, value):
        self.value = value
        self.on_write = []

    def set(self, value):
        old, self.value = self.value, value
        line = sys._getframe(1).f_lineno          # the line of the caller
        for reaction in self.on_write:
            reaction(old, value, line)

jar = Watched(20)
jar.on_write.append(lambda old, new, line: print(f"line {line}: {old} -> {new}"))
jar.set(17)
jar.set(17)
```

```text
line 17: 20 -> 17
line 18: 17 -> 17
```

Python needs every assignment to go through `set`. With a property or `__setattr__` this can be hidden, but `sys._getframe` is a trick of one interpreter, not a language feature.

### The end of a scope

`on erased(x)` for a variable runs when its block is left, **on every way**: the end, `return`, `break`, `continue`, an error that passes. `event.how` is `"scope"`. A `defer` below the watch runs before the reaction, one above it after.

```tercet
fun f(way: int) -> int
    var x = way
    on erased(x) do say event.how, event.value
    on change(x) do say "x", x
    defer x += 100
    if way = 1 then return x
    x = 20
    if way = 2 then fail "no"
    x = 30
    return x
end fun
say "gives", f(1)
try
    say f(2)
catch e
    say e
end try
say "gives", f(3)
for i in 1..3
    on erased(i) do say "round", event.value
    if i = 2 then break
end for
```

```text
x 101
scope 101
gives 1
x 20
x 120
scope 120
no
x 20
x 30
x 130
scope 130
gives 30
round 1
round 2
```

The function `f` has its own `x` in each call. In the first call `defer x += 100` ran first (`x 101`), then the reaction (`scope 101`). The error in `f(2)` and the `break` in the loop end the scope too. In a loop each round has its own variable. When the program ends, all variables of the watches that are still alive end with `"end"`.

### A waiting list

`added` and `removed` compare a list or a map with a copy from before. What was there before and is not now was removed, and the other way round. `event.place` is the place (the key in a map):

```tercet
var waiting: list of text = []
on added(waiting) do say event.value, "joins at place", event.place
on removed(waiting) where event.place = 0 do say event.value, "is next"
on removed(waiting) where event.place > 0 do say event.value, "gave up"

waiting.add("Ann")
waiting.add("Bert")
waiting.add("Cleo")
waiting.remove(1)
waiting.remove(0)
say "in the line:", waiting
```

```text
Ann joins at place 0
Bert joins at place 1
Cleo joins at place 2
Bert gave up
Ann is next
in the line: ["Cleo"]
```

`waiting.remove(1)` took Bert out of the line, which is a place greater than 0: `gave up`. Then Ann at place 0: `is next`. The two `on removed` words stand together with a `where` each. Because the lists are compared, a change costs more the longer the list is.

### What may surprise you

A **second name** for a list is no `write(x)`. A variable is known by its name only:

```tercet
var rows = [1]
on write(rows) do say "write(rows) in line", event.line
on change(rows) do say "change(rows): now", rows
on added(rows) do say "added", event.value, "in line", event.line
let other = rows
other.add(2)
rows.add(3)
rows = [7]
```

```text
change(rows): now [1, 2]
added 2 in line 6
write(rows) in line 7
change(rows): now [1, 2, 3]
added 3 in line 7
write(rows) in line 8
change(rows): now [7]
added 7 in line 8
```

`other.add(2)` (line 6) was seen by `change` and `added`, because they look at the list, and not by `write(rows)`, which watches the name `rows`. Line 7 (`rows.add(3)`) is a write to `rows`, and so is line 8.

An **object is erased when the collector finds it**, not when the last variable lets go:

```tercet
class Account
    let owner: text
    new(owner)
end class
on erased(o) as Account do say o.how, "line", o.line, o.value.owner
var a: Account? = Account("Ann")
a = nothing
say "Ann let go"
fun waste()
    var many = [0]
    for i in 1..500
        many = list(300, i)
    end for
end fun
waste()
say "end"
```

```text
Ann let go
collected line 0 Ann
end
```

`a = nothing` printed nothing. `collected` came later, when `waste()` filled the memory and the collector ran; `event.line` is 0 because no line did it. If you need the exact moment, use `on erased(x)` for the variable, or `defer`. Objects that are still alive at the end of the program are not told.

`on created(o) as Account`, and `read`, `write`, `access` and `erased` in the same way, is `on data(o) as Account` for one kind only. `o.line` is the line, and `o.member` the field.

### Python

Python has `__getattr__`, `__setattr__` and `__delattr__` for these (and `weakref.finalize` for the collector, with the same surprise: it runs when the interpreter wants). They work on **attributes of objects**, never on a plain variable, and they know no line unless you ask the frame.

## 11. While the program is busy

A watch of data runs behind the statement, wherever it stands. A watch of the clock, a pin, a key or a file works in the background, and its reaction runs **between two rounds of a loop**, never in the middle of a statement. The rule 2 of section 5 is therefore: *a reaction to data runs directly after the statement; a reaction to the outside runs at the next end of a loop round, at a call of a function that calls itself, or where the program waits*. Inside `together` nothing interrupts. No code of yours runs in two threads, so there is nothing to lock.

```tercet
var ticks = 0
every 50 ms do ticks += 1

fun slow() -> int
    var sum = 0
    for i in 1..20000
        sum += i % 7
    end for
    return sum
end fun

let before = ticks
let answer = slow()
say answer, "- the clock ticked meanwhile:", ticks > before
stop
```

```text
59998 - the clock ticked meanwhile: yes
```

The loop does not look at the clock, and `ticks` was counted all the same: the reaction ran between two rounds. A reaction is **not** interrupted by others. A reaction that takes long and says so with `interruptible` lets them in:

```tercet
var ticks = 0
var go = 0
every 20 ms do ticks += 1

on change(go)
    var sum = 0
    for i in 1..20000
        sum += i % 7
    end for
    say "plain reaction, ticks meanwhile:", ticks
end on

go = 1
stop
```

```text
plain reaction, ticks meanwhile: 0
```

```tercet
var ticks = 0
var go = 0
every 20 ms do ticks += 1

on change(go) interruptible
    var sum = 0
    for i in 1..20000
        sum += i % 7
    end for
    say "interruptible reaction, ticks meanwhile:", ticks
end on

go = 1
stop
```

```text
interruptible reaction, ticks meanwhile: 7
```

The only difference between the two programs is the word `interruptible` at the end of the first line of the reaction. In the first, the timer has to wait until the reaction is over (0 ticks seen); in the second, the timer ran meanwhile (7 ticks in this run; the number varies). Changes at the pins and keys are not lost either: they wait in a queue (80 changes at most), and each has its reaction. A call of the library is one step: sorting 2,000 numbers takes 0.7 s without a look at the clock.

## 12. What it costs

The compiler follows each watched value through all the functions it uses, and **adds code only where one of its variables, fields or lists is changed**. An assignment that nobody watches is the same machine code as in a program without watches. The table of the numbers and a measurement are in [chapter 10](10-inside.md).

## Exercises

1. *(School)* In `INTRO`, what would be printed if the `together` block were left out, and `price = 1` and `count = 0` stood by themselves? (Work it out first.)
2. *(School)* Write a program with `var n = 0` and `on change(n) from old`, then `n = 1`, `n = 1`, `n = 2`. What is printed?
3. *(College)* Write a `when` with three parts for a sensor `truth` that starts `maybe`, and change it to `no`, `maybe` and `yes`.
4. *(College)* Write a watch that ends itself after the third change of `x`, and say whether the watch is still active at the end of the program.
5. *(College)* Why were the reactions of `ENDLESS` stopped, and after how many rounds? What would a program need so that they do not set each other off?
6. *(Advanced)* Why must reactions never interrupt each other? Give a small example of what would go wrong if they could.
7. *(Advanced)* `on change(x)` does not run at the start when `x` already has a value, but `once x = 5` does run if it is already 5. Is that inconsistent?
8. *(Advanced)* After `let other = rows` and `other.add(2)`, which of `write(rows)`, `change(rows)` and `added(rows)` runs?
9. *(Advanced)* What does the word `interruptible` change for a slow reaction?

**Answers**

**1.** Without `together`, `price = 1` makes `total` 3 (one reaction: `60 -> 3`) and `count = 0` makes it 0 (`3 -> 0`, and the `once`): one more line than the program printed. The Python program above does just that.

**2.**

```tercet
var n = 0
on change(n) from old do say "n:", old, "->", n
n = 1
n = 1
n = 2
```

```text
n: 0 -> 1
n: 1 -> 2
```

`n = 1` the second time is no change. A reaction says the value before and the value now.

**3.**

```tercet
var sensor: truth = maybe
when sensor
    say "the door is open"
maybe
    say "no answer from the sensor"
else
    say "the door is shut"
end when
sensor = no
sensor = maybe
sensor = yes
```

```text
the door is shut
no answer from the sensor
the door is open
```

The sensor starts as `maybe`, and the state at the beginning runs nothing. `no` runs the part `else`; `maybe` runs its part; `yes` runs the first.

**4.**

```tercet
var x = 0
on change(x) as w
    say "x is now", x
    if x = 3 then erase
end on
for i in 1..5
    x = i
end for
say w.active
```

```text
x is now 1
x is now 2
x is now 3
no
```

`erase` inside the reaction ends its own watch, so `x = 4` and `x = 5` said nothing, and `w.active` is `no`.

**5.** Each reaction changes what the other watches (`a` changes `b`, `b` changes `a`). After 1,000 rounds the program stops with the names and lines of both. A program needs a condition that ends the chain (`when a < 100`, say), or one of them must not change what the other watches.

**6.** A reaction may change several values one after the other. If another reaction could run after the first of them, it would see a state that never exists in the program: `x` is new and `y` is old, and the sum `x + y` that it reads would be wrong. In `ORDER` the line `y is 10` can only be said **after** `x ends 10`.

**7.** No: a watch of change watches *changes*, and a program that begins with `x = 0` has not changed anything. A condition is a **state**: when the program starts, `once x = 5` asks whether the state holds, and if it does, the answer is yes now. `when` is in between: it runs when a state *becomes* true, and so it does not run for a state that was true from the start.

**8.** `change(rows)` and `added(rows)`, but not `write(rows)`: see `TWONAMES` above, line 6.

**9.** Other reactions (a timer, a key) may run while it is still busy. Without the word they wait until it is over: 0 ticks in `WAITS`, some in `LETSIN`.

Next: [Tercet 8: the machine](8-the-machine.md).
