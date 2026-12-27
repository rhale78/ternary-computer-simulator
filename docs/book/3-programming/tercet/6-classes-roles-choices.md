# Tercet 6: classes, roles and choices

**Level:** College (School readers can stop after section 2).
**You need:** chapters [1](1-first-steps.md) to [5](5-functions-and-errors.md).
**You will have:** classes with fields, methods, properties and inheritance; roles (what Python calls abstract base classes or protocols); operators for your own types; *choices* (sum types) with a `match` that the translator checks for completeness; and a picture of how memory is given back.

Every program was run on the machine, every Python program with Python 3.12.

## 1. A class

A class has fields (`let` fixed, `var` changing), methods (`fun`), and a `new` that builds it. A `new(name)` with no body sets the field of the same name. Inside a method you write the fields without a prefix. A `prop` is a value worked out from the others each time it is asked.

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

Python needs `self` in every line and an `__init__` with all assignments written out. In Tercet `new(name)` is one line. In Python a class is open (`c.anything = 3` works); in Tercet the translator knows every field, so a typo in a field name is a mistake before the program runs.

## 2. Parents, roles and a copy with a difference

`class Bird is Animal with Sounds` says: a Bird **is** an Animal (one parent only) and **has the role** Sounds (any number of roles). A role is a promise of methods, written like a class without bodies; a class that takes a role has to supply every method, and the translator checks it.

`super.new(name)` calls the parent; `super.describe()` calls a parent's method that the child replaced. Every method may be replaced. `b with (legs: 1)` makes a copy of the object with one field different.

```tercet
role Sounds
    fun sound() -> text
end role

class Animal
    let name: text
    var legs = 4
    new(name)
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
let pets: list of Animal = [Animal("Rex"), Bird("Tweety")]
for p in pets
    say p.describe(), p is Bird, p is Sounds
end for
```

```text
Robin has 2 legs TWEET
1 2 yes
Rex has 4 legs no no
Tweety has 2 legs yes yes
```

```python
from abc import ABC, abstractmethod
from dataclasses import dataclass, replace

class Sounds(ABC):
    @abstractmethod
    def sound(self) -> str: ...

class Animal:
    def __init__(self, name):
        self.name = name
        self.legs = 4
    def describe(self):
        return f"{self.name} has {self.legs} legs"

class Bird(Animal, Sounds):
    def __init__(self, name):
        super().__init__(name)
        self.legs = 2
    def sound(self):
        return "tweet"
    @property
    def loud(self):
        return self.sound().upper()

b = Bird("Robin")
print(b.describe(), b.loud)
import copy
c = copy.copy(b)
c.legs = 1
print(c.legs, b.legs, isinstance(b, Sounds))
for p in [Animal("Rex"), Bird("Tweety")]:
    print(p.describe(), isinstance(p, Bird), isinstance(p, Sounds))
```

```text
Robin has 2 legs TWEET
1 2 True
Rex has 4 legs False False
Tweety has 2 legs True True
```

The Python version needs `abc`, `@abstractmethod`, `@property` and `copy`. Python can inherit from several parents (and does, here); Tercet has one parent and many roles, and that is deliberate, so that the question "which `describe` is called" has one answer.

A role is also a type. A list of `Speaks` can hold anything that has the role, and a call goes to the right method:

```tercet
role Speaks
    fun speak() -> text
end role
class Dog with Speaks
    new()
    fun speak() -> text = "Woof"
end class
class Cat with Speaks
    new()
    fun speak() -> text = "Meow"
end class
let zoo: list of Speaks = [Dog(), Cat(), Dog()]
for animal in zoo
    say animal.speak()
end for
```

```text
Woof
Meow
Woof
```

The mistakes about roles and hidden members:

```tercet
role R
    fun draw()
end role
class P with R
    new()
end class
```

```text
ROLEERR.TCT(4): error: P has the role R, and so it needs fun draw
```

`hidden` in front of a member keeps it **inside** of the class:

```tercet
class P
    hidden var secret = 1
    var open = 2
    new()
end class
let p = P()
say p.open
say p.secret
```

```text
HIDDEN.TCT(8): error: secret is hidden inside of P
```

Python's way is a habit (`_name`); nothing stops the access. And a question that can never be yes is caught:

```tercet
class A
    new()
end class
class B
    new()
end class
let a = A()
say a is B
```

```text
ISERR.TCT(8): error: A can never be B: B is no child of it
```

## 3. A sample, and operators

`SHAPES.TCT` in `C:\SAMPLES` has a parent `Shape` with a method `area()` that children replace, and a list of shapes sorted by `area()`:

```tercet
# SHAPES.TCT - classes: what all shapes have in common stands in Shape.

class Shape
    let name: text
    new(name)
    fun area() -> real = 0.0
    fun describe() = "{name} with an area of {area()}"
end class

class Circle is Shape
    let radius: real
    new(radius) do
        super.new("a circle")
    end new
    fun area() -> real = 3.14159 * radius ** 2
end class

class Box is Shape
    let width: real
    let height: real
    new(width, height) do
        super.new(if width = height then "a square" else "a box")
    end new
    fun area() -> real = width * height
end class

let shapes: list of Shape = [Circle(2.0), Box(3.0, 4.0), Box(1.5, 1.5)]
for s in shapes sort by s.area()
    say s.describe()
end for
say "together:", sum([s.area() for s in shapes])
```

```text
a square with an area of 2.25
a box with an area of 12
a circle with an area of 12.5664
together: 26.8164
```

`for s in shapes sort by s.area()` called the right `area` for each object, whatever its class. Your own types can have the operators too. `fun +(o: V) -> V` gives `+` a meaning, and `fun <=>(o: V) -> trit` gives **all** comparisons (`<`, `=`, `<>`, ...) and sorting at once, because the three answers of `<=>` are all that they need.

```tercet
class V
    let x: int
    let y: int
    new(x, y)
    fun +(o: V) -> V = V(x + o.x, y + o.y)
    fun *(k: int) -> V = V(x * k, y * k)
    fun <=>(o: V) -> trit = x * x + y * y <=> o.x * o.x + o.y * o.y
    fun text() -> text = "({x}, {y})"
end class
let a = V(1, 2)
let b = V(3, 4)
say a + b, a * 3, a < b, a = V(1, 2), a <> b
var l = [b, a]
l.sort()
say l, most(l)
```

```text
(4, 6) (3, 6) yes yes yes
[(1, 2), (3, 4)] (3, 4)
```

```python
from dataclasses import dataclass
from functools import total_ordering

@total_ordering
@dataclass(frozen=True)
class V:
    x: int
    y: int
    def __add__(self, o): return V(self.x + o.x, self.y + o.y)
    def __mul__(self, k): return V(self.x * k, self.y * k)
    def _size(self): return self.x ** 2 + self.y ** 2
    def __lt__(self, o): return self._size() < o._size()
    def __str__(self): return f"({self.x}, {self.y})"

a, b = V(1, 2), V(3, 4)
print(a + b, a * 3, a < b, a == V(1, 2), a != b)
l = sorted([b, a])
print([str(v) for v in l], max(l))
```

```text
(4, 6) (3, 6) True True True
['(1, 2)', '(3, 4)'] (3, 4)
```

Python needs `__add__`, `__mul__`, `__lt__` and `total_ordering` for the same, and a dataclass for the equality. One `<=>` is the three-way answer the T18 has as one instruction.

## 4. Choices

A **choice** is a value that is one of several named cases, and each case may carry its own fields. This is what Rust calls an `enum`, Haskell a data type, and Python fakes with several classes. The cases need no parent and no `new`.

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
say Circle(1.0) = Circle(1.0), Circle(1.0) = Circle(2.0)

choice Tree
    Leaf(value: int)
    Node(left: Tree, right: Tree)
end choice
fun total(t: Tree) -> int
    match t
        is Leaf(v) return v
        is Node(l, r) return total(l) + total(r)
    end match
end fun
let t = Node(Leaf(1), Node(Leaf(2), Leaf(3)))
say total(t), t
```

```text
Circle(1) 3.14159
Box(2, 3) 6
Dot 0
yes no
6 Node(Leaf(1), Node(Leaf(2), Leaf(3)))
```

`match s` takes the case apart: `is Circle(r)` names the radius, `is Box b` names the whole box, `is Dot` needs nothing. Two values are equal when they are the same case with equal contents, and they are printed as they are written. A choice can hold itself, so `Tree` is a binary tree in four lines.

The most useful part is what the translator does when a case is forgotten:

```tercet
choice Shape
    Circle(radius: real)
    Box(width: real, height: real)
    Dot
end choice
fun area(s: Shape) -> real = match s
    is Circle(r) 3.0 * r * r
end match
```

```text
CHOICEERR.TCT(6): error: this match has no arm for Box, Dot; add one, or 'else'
```

(When the `match` is a *statement* with an `else` arm, no case has to be named.) In Python:

```python
from dataclasses import dataclass

@dataclass
class Circle:
    radius: float
@dataclass
class Box:
    width: float
    height: float
class Dot:
    def __repr__(self): return "Dot"

def area(s):
    match s:
        case Circle(radius=r): return 3.14159 * r * r
        case Box(width=w, height=h): return w * h
        case Dot(): return 0.0

for s in [Circle(1.0), Box(2.0, 3.0), Dot()]:
    print(s, area(s))
print(Circle(1.0) == Circle(1.0), Circle(1.0) == Circle(2.0))
print(area("forgotten"))
```

```text
Circle(radius=1.0) 3.14159
Box(width=2.0, height=3.0) 6.0
Dot 0.0
True False
None
```

Python's `match` took the dataclasses apart well, and its last line printed `None` for a value that was none of them, **silently**. Python has no check that every case was handled; with a `Dot` forgotten it would return `None` too. A choice is a small thing, and it is the one that lets mistakes of this kind stay out of a large program.

A choice for a traffic light, with a function that gives the next one:

```tercet
choice Light
    Red
    Amber
    Green
end choice
fun next(l: Light) -> Light
    match l
        is Red return Green
        is Green return Amber
        is Amber return Red
    end match
end fun
var l: Light = Red
for i in 1..4
    say l
    l = next(l)
end for
```

```text
Red
Green
Amber
Red
```

### A class for any type

A pile of numbers and a pile of words work in the same way, and it would be a waste to write the class twice. A class can take a **type** as a parameter, written after `of`:

```tercet
class Stack of T
    let items: list of T = []

    fun push(x: T)
        items.add(x)
    end fun

    fun pop() -> T = items.pop()

    prop empty = items.length = 0
end class

let numbers: Stack of int = Stack()
numbers.push(3)
numbers.push(9)
let words = Stack of text()
words.push("minus")
words.push("zero")
words.push("plus")
say numbers.pop(), numbers.pop(), numbers.empty
say words.pop(), words.pop(), words.pop(), words.empty
```

```text
H:\>TCT /R STACKT.TCT
9 3 yes
plus zero minus yes
```

`Stack of T` is made anew for each type it is used with, so it costs no time, and the translator still checks every type: `numbers.push("text")` is an error. The type may stand in the declaration (`let numbers: Stack of int = Stack()`) or after the name (`Stack of text()`). Several types stand in brackets (`class Pair of (A, B)`). The sample `GRAINS` has a `Memory of T` that remembers what was worked out. In Python the same class needs no sign at all, because Python does not look at types before the program runs; in C#, `Stack<T>` is the same idea as here.

## 5. Memory comes back by itself

A program that makes objects does not free them. A **collector** goes through the stack, the variables and the heap, and keeps what can still be reached (mark and sweep). Objects that point at each other, but that nobody else can reach, go too. `collect()` runs it at once and gives a number for what is still in use:

```tercet
class Node
    var value: int
    var next: Node? = nothing
    new(value)
end class
for i in 1..20000
    let a = Node(i)
    let b = Node(-i)
    a.next = b
    b.next = a
end for
say "20000 pairs of nodes that point at each other were made"
say collect() < 20000
```

```text
20000 pairs of nodes that point at each other were made
yes
```

The program made 20,000 pairs that point at each other, and `collect()` found that fewer than 20,000 words are still in use. Python also finds such cycles, with its own collector. To close something that an object holds, use `defer` ([chapter 5](5-functions-and-errors.md)), not the end of the object. How the collector works is in [chapter 10](10-inside.md).

## Exercises

1. *(School)* Write a class `Counter` with a field `n`, starting at 0, and a method `more()` that adds 1. Make one and call `more()` twice.
2. *(College)* Write a role `Speaks` with one method `speak()`, two classes `Dog` and `Cat` with the role, and a list that holds both.
3. *(College)* A traffic light is `Red`, `Amber` or `Green`. Write the type and a function `next` that gives the light after it.
4. *(College)* What does the translator say if the `match` of `area` has no arm for `Box`? What does Python say?
5. *(Advanced)* Why does Tercet have one parent and many roles, and what does it give up compared with Python?
6. *(Advanced)* `p with (x: 5)` makes a copy. Does a change of the copy change the original? What about a list inside it?

**Answers**

**1.**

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

**2.**

```tercet
role Speaks
    fun speak() -> text
end role
class Dog with Speaks
    new()
    fun speak() -> text = "Woof"
end class
class Cat with Speaks
    new()
    fun speak() -> text = "Meow"
end class
let zoo: list of Speaks = [Dog(), Cat(), Dog()]
for animal in zoo
    say animal.speak()
end for
```

```text
Woof
Meow
Woof
```

**3.**

```tercet
choice Light
    Red
    Amber
    Green
end choice
fun next(l: Light) -> Light
    match l
        is Red return Green
        is Green return Amber
        is Amber return Red
    end match
end fun
var l: Light = Red
for i in 1..4
    say l
    l = next(l)
end for
```

```text
Red
Green
Amber
Red
```

**4.** `this match has no arm for Box, Dot; add one, or 'else'` (the `CHOICEERR` program names the cases that are missing). Python says nothing; the function gives `None`.

**5.** With one parent, a method name has exactly one place to look for it, up the line of parents: no diamond problem, and a call can be compiled to a direct jump, unless some child replaces the method. Roles give the shared promises without a shared body. What is given up: a class cannot take two *implementations* from two parents (mixins); the shared code has to go into a function that both call.

**6.** The copy is a new object: setting `q.x` left `p.x` alone. A list that is a field is **one** list: `with` copies the reference, not the list, so `q.tags.add("b")` shows in `p.tags` too (see the aliasing section of [chapter 4](4-lists-maps-comprehensions.md)). The program shows it:

```tercet
class P
    var x: int
    let tags: list of text
    new(x, tags)
end class
let p = P(1, ["a"])
let q = p with (x: 5)
q.x = 6
q.tags.add("b")
say p.x, q.x, p.tags, q.tags
```

```text
1 6 ["a", "b"] ["a", "b"]
```

Next: [Tercet 7: programs that watch](7-programs-that-watch.md).
