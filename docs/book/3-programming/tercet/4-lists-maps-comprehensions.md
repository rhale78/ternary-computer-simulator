# Tercet 4: lists, maps, tuples and comprehensions

**Level:** School to College.
**You need:** chapters [1](1-first-steps.md) to [3](3-choices-and-loops.md).
**You will have:** the data structures of Tercet and what each costs; questions put to a *table* in one line; and a clear picture of what is the same as in Python, what is stricter, and what is missing.

Every program was run on the machine, every Python program with Python 3.12.

## 1. Lists

A list is a row of values of **one type**. Places count from 0; negative places count from the end; `a..b` is a part, with both ends.

```tercet
let items = [5, 3, 9]
items.add(1)
say items, items.length
items.sort()
say items, items[0], items[-1], items[1..2]
items.reverse()
say items, 9 in items, 4 in items, items.find(3), items.find(7)
items.insert(1, 100)
say items
let gone = items.pop()
say gone, items.remove(0), items
let empty: list of text = []
say empty.length, sum(items), least(items), most(items)
say [1..9 by 2], list(5, 0)
```

```text
[5, 3, 9, 1] 4
[1, 3, 5, 9] 1 9 [3, 5]
[9, 5, 3, 1] yes no 2 nothing
[9, 100, 5, 3, 1]
1 9 [100, 5, 3]
0 108 3 100
[1, 3, 5, 7, 9] [0, 0, 0, 0, 0]
```

`items.pop()` takes off the last and gives it back; `items.remove(0)` takes out the first and gives it back. `items.find(3)` is the place of 3, or `nothing`. `list(5, 0)` is five zeros. An *empty* list has to say what it will hold (`list of text`), since the translator has nothing to look at.

```python
items = [5, 3, 9]
items.append(1)
print(items, len(items))
items.sort()
print(items, items[0], items[-1], items[1:3])
items.reverse()
print(items, 9 in items, 4 in items, items.index(3))
try:
    items.index(7)
except ValueError as e:
    print("ValueError:", e)
items.insert(1, 100)
print(items)
gone = items.pop()
print(gone, items.pop(0), items)
empty = []
print(len(empty), sum(items), min(items), max(items))
print(list(range(1, 10, 2)), [0] * 5)
```

```text
[5, 3, 9, 1] 4
[1, 3, 5, 9] 1 9 [3, 5]
[9, 5, 3, 1] True False 2
ValueError: 7 is not in list
[9, 100, 5, 3, 1]
1 9 [100, 5, 3]
0 108 3 100
[1, 3, 5, 7, 9] [0, 0, 0, 0, 0]
```

The same, with two differences. `index(7)` in Python is an **error** when 7 is not there; Tercet's `find` gives `nothing`, which you handle with `??` as in chapter 3. And Python's `items[1:3]` stops before the 3, while `items[1..2]` has both ends.

The mistakes that Tercet finds *before the program runs*:

```tercet
let mixed = [1, "two", 3]
```

```text
LISTERR.TCT(1): error: the items of a list have one type: int and text do not fit together
```

```tercet
let l = [1, 2]
l.push(3)
```

```text
LISTERR2.TCT(2): error: list of int has no push
```

```tercet
let l = []
```

```text
LISTERR3.TCT(1): error: the type of l is not known: nothing says what is in it; write l: list of int, or whatever it is
```

In Python a list can hold anything. That is flexible, and it gives mistakes at a later time:

```python
mixed = [1, "two", 3]
print(sum(x for x in mixed))
```

```text
TypeError: unsupported operand type(s) for +: 'int' and 'str'
```

### A list is one thing with two names

If you write `let b = a`, you get **the same list**, not a copy. Both languages do this, and it surprises everyone once. `copy()` makes a new one. A function that gets a list can change it:

```tercet
let a = [1, 2, 3]
let b = a
b.add(4)
say a, b
let c = a.copy()
c.add(5)
say a, c
fun grow(l: list of int)
    l.add(99)
end fun
grow(a)
say a
```

```text
[1, 2, 3, 4] [1, 2, 3, 4]
[1, 2, 3, 4] [1, 2, 3, 4, 5]
[1, 2, 3, 4, 99]
```

```python
a = [1, 2, 3]
b = a
b.append(4)
print(a, b)
c = a.copy()
c.append(5)
print(a, c)

def grow(l):
    l.append(99)

grow(a)
print(a)
```

```text
[1, 2, 3, 4] [1, 2, 3, 4]
[1, 2, 3, 4] [1, 2, 3, 4, 5]
[1, 2, 3, 4, 99]
```

(The `let` makes the *name* fixed, not the list. `let a = [1, 2, 3]` and then `a.add(4)` is allowed.)

### Places that are not there

A place outside of the list is a mistake **at run time**. The program can catch it ([chapter 5](5-functions-and-errors.md)), and it names the places that do exist:

```tercet
let list = [10, 20, 30]
try
    say list[5]
catch e
    say "Caught:", e
end try
let ages = {"Ada": 36}
try
    say ages["Zed"]
catch e
    say "Caught:", e
end try
say ages.get("Zed"), "Zed" in ages
```

```text
Caught: place 5 is outside of 0..2
Caught: "Zed" is not in this map
nothing no
```

```python
items = [10, 20, 30]
try:
    print(items[5])
except IndexError as e:
    print("IndexError:", e)
ages = {"Ada": 36}
try:
    print(ages["Zed"])
except KeyError as e:
    print("KeyError:", e)
print(ages.get("Zed"), "Zed" in ages)
```

```text
IndexError: list index out of range
KeyError: 'Zed'
None False
```

## 2. Maps

A map holds values under **keys**. The keys are ints or texts, the values are of one type. A map keeps the order in which its keys came. (A Python 3.7 `dict` does too.)

```tercet
let ages = {"Ada": 36, "Bert": 41}
ages["Cleo"] = 7
ages["Ada"] = 37
say ages, ages.length
for (name, age) in ages
    write "{name} is {age}; "
end for
say
say ages.keys(), ages.values()
say ages.get("Dora"), ages.get("Ada") ?? 0, "Bert" in ages
ages.remove("Bert")
say ages
let sizes = {1: "one", 2: "two"}
say sizes[2], sizes
```

```text
{"Ada": 37, "Bert": 41, "Cleo": 7} 3
Ada is 37; Bert is 41; Cleo is 7;
["Ada", "Bert", "Cleo"] [37, 41, 7]
nothing 37 yes
{"Ada": 37, "Cleo": 7}
two {1: "one", 2: "two"}
```

`ages.get("Dora")` gives `nothing` when the key is missing, and `"Bert" in ages` asks. A key that is not there, read with `ages["Zed"]`, is a mistake (see above).

```python
ages = {"Ada": 36, "Bert": 41}
ages["Cleo"] = 7
ages["Ada"] = 37
print(ages, len(ages))
for name, age in ages.items():
    print(f"{name} is {age}; ", end="")
print()
print(list(ages.keys()), list(ages.values()))
print(ages.get("Dora"), ages.get("Ada", 0), "Bert" in ages)
del ages["Bert"]
print(ages)
```

```text
{'Ada': 37, 'Bert': 41, 'Cleo': 7} 3
Ada is 37; Bert is 41; Cleo is 7;
['Ada', 'Bert', 'Cleo'] [37, 41, 7]
None 37 True
{'Ada': 37, 'Cleo': 7}
```

Python's `get` takes a second argument (`ages.get("Ada", 0)`); Tercet uses `??`. Python's keys can be anything that cannot change (tuples, numbers, texts); Tercet's only ints and texts. A map holds up to 118,098 entries.

A map is the way to count things. This program counts the words of a sentence:

```tercet
let sentence = "the cat and the dog and the bird"
var counts: map of text to int = {}
for word in sentence.split(" ")
    counts[word] = (counts.get(word) ?? 0) + 1
end for
for (word, n) in counts
    say "{word:5}{n}"
end for
```

```text
the  3
cat  1
and  2
dog  1
bird 1
```

```python
from collections import Counter

sentence = "the cat and the dog and the bird"
counts = Counter(sentence.split(" "))
for word, n in counts.items():
    print(f"{word:5}{n}")
```

```text
the  3
cat  1
and  2
dog  1
bird 1
```

Python brings `Counter` along; in Tercet the loop *is* the idiom: `counts[word] = (counts.get(word) ?? 0) + 1`.

## 3. Pairs and triples

A tuple is two or three values together: `(1, "one")`. They are written in the brackets, a function can return them, and a `let (a, b) = ...` takes them apart. `(a, b) = (b, a)` swaps two variables without a third.

```tercet
fun low_high(l: list of int) -> (int, int)
    return (least(l), most(l))
end fun
let (low, high) = low_high([4, 9, 2])
say low, high
var a = 1
var b = 2
(a, b) = (b, a)
say a, b
let pair = (1, "one")
say pair, pair[0], pair[1]
let people = [("Ada", 36), ("Bert", 41)]
for (name, age) in people
    say name, age
end for
```

```text
2 9
2 1
(1, "one") 1 one
Ada 36
Bert 41
```

```python
def low_high(l):
    return (min(l), max(l))

low, high = low_high([4, 9, 2])
print(low, high)
a, b = 1, 2
a, b = b, a
print(a, b)
pair = (1, "one")
print(pair, pair[0], pair[1])
people = [("Ada", 36), ("Bert", 41)]
for name, age in people:
    print(name, age)
```

```text
2 9
2 1
(1, 'one') 1 one
Ada 36
Bert 41
```

Python's tuples are for any length. Tercet's are a pair or a triple, which is what the language needs; for more, make a class ([chapter 6](6-classes-roles-choices.md)).

## 4. Comprehensions

A comprehension makes a list from a list: `[value for x in list where condition sort by key]`. `sort by -key` turns the order round. These work on every list: `sum`, `count`, `least` (the smallest), `most` (the largest), `first`, `any` and `all`.

```tercet
let n = [x * x for x in 1..5 where x <> 3]
say n, sum(n), count(n), least(n), most(n)
say any([x > 15 for x in n]), all([x > 15 for x in n]), first(n)
say [w.upper() for w in "c a b".split(" ") sort by w]
say [x for x in 1..6 sort by -x]
let words = ["pear", "fig", "apple", "kiwi"]
say [w for w in words sort by w.length]
say [w.length for w in words]
```

```text
[1, 4, 16, 25] 46 4 1 25
yes no 1
["A", "B", "C"]
[6, 5, 4, 3, 2, 1]
["fig", "pear", "kiwi", "apple"]
[4, 3, 5, 4]
```

```python
n = [x * x for x in range(1, 6) if x != 3]
print(n, sum(n), len(n), min(n), max(n))
print(any(x > 15 for x in n), all(x > 15 for x in n), n[0])
print(sorted(w.upper() for w in "c a b".split(" ")))
print(sorted(range(1, 7), key=lambda x: -x))
words = ["pear", "fig", "apple", "kiwi"]
print(sorted(words, key=len))
print([len(w) for w in words])
```

```text
[1, 4, 16, 25] 46 4 1 25
True False 1
['A', 'B', 'C']
[6, 5, 4, 3, 2, 1]
['fig', 'pear', 'kiwi', 'apple']
[4, 3, 5, 4]
```

Python's sorting needs a function (`key=len`, or `lambda`). In Tercet `sort by` is part of the form, it is **stable** (equal keys keep their order: `pear` before `kiwi`), and it can be written next to `where`.

*Python is stronger here:* a comprehension in Python can have several `for`s, can make sets and dictionaries, and is lazy as a generator expression. A Tercet comprehension has **one** `for`, and makes a list; for values that are made one at a time there is [`yield`](5-functions-and-errors.md#functions-that-give-one-value-after-the-other). There is no set type in Tercet; use a map with keys that you ignore.

## 5. A table is a list of records

A `table` is written as rows and columns, and is a list of records. You can ask it the way you would ask a small database:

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
```

```text
Mars 2
Earth 1
["Venus", "Mars"]
3 yes
```

`for p in planets where p.moons > 0 sort by p.mass` runs for those rows only, in that order. The second line makes a list of names; the third adds up a column and asks whether any row has no moon. In Python the same takes a list of dictionaries (or a class, or a `namedtuple`) and three functions:

```python
planets = [
    {"name": "Earth", "mass": 1.0, "moons": 1},
    {"name": "Mars", "mass": 0.107, "moons": 2},
    {"name": "Venus", "mass": 0.815, "moons": 0},
]
for p in sorted((p for p in planets if p["moons"] > 0), key=lambda p: p["mass"]):
    print(p["name"], p["moons"])
print([p["name"] for p in sorted(planets, key=lambda p: -p["mass"]) if p["mass"] < 1.0])
print(sum(p["moons"] for p in planets), any(p["moons"] == 0 for p in planets))
```

```text
Mars 2
Earth 1
['Venus', 'Mars']
3 True
```

The sample `PLANETS.TCT` in `C:\SAMPLES` is a larger table, asks your age, and says how old you would be on each planet:

```text
H:\>TCT /R PLANETS.TCT
From the lightest to the heaviest:
  Mercury       0.055
  Mars          0.107
  Venus         0.815
  Earth         1.000
  Uranus       14.500
  Neptune      17.100
  Saturn       95.200
  Jupiter     317.800
Without a moon: Mercury and Venus
Moons of all planets: 288
How old are you? 10
On Mars you would be 5.3.
On Jupiter you would be 0.8.
On Saturn you would be 0.3.
On Uranus you would be 0.1.
On Neptune you would be 0.1.
H:\>
```

## 6. Records in one tryte

A `packed` record is a **number with fields**. Each field has a size in trits, and all together are at most 18 (one word). `Colour` takes three times three trits, one tryte. (The graphics of [chapter 9](9-windows-and-graphics.md) use a colour of three trits, one for each of red, green and blue; that is a different, smaller thing.)

```tercet
packed Colour
    red: 3
    green: 3
    blue: 3
end packed

var c = Colour(13, 0, -13)
c.green = c.red
say c, int(c), c.blue
let d = c with (red: 0)
say d, c = d
say Colour(13, 0, -13) = Colour(13, 0, -13)
```

```text
Colour(13, 13, -13) 9815 -13
Colour(0, 13, -13) no
yes
```

`c.green = c.red` changes one field, `int(c)` is the whole as one number, and `c with (red: 0)` is a copy with one field changed. Two packed records are equal when all fields are. A value that does not fit into the field is a mistake, found early when it is a constant, and at run time when it is not:

```tercet
packed Colour
    red: 3
    green: 3
    blue: 3
end packed
let c = Colour(13, 0, 14)
```

```text
EX6.TCT(6): error: 14 does not fit into blue, which goes from -13 to 13
```

```tercet
packed Colour
    red: 3
    green: 3
    blue: 3
end packed
var amount = 14
try
    let c = Colour(13, 0, amount)
    say c
catch e
    say "Caught:", e
end try
```

```text
Caught: 14 does not fit into -13 to 13
```

Python's way is the `struct` module with bytes, or a class. A packed record uses no memory beyond the one word, and a field is read with a shift and a mask.

## Exercises

1. *(School)* What do `say [x * 2 for x in 1..4]` and the count of the words longer than three letters in `"a tree is a big plant"` give?
2. *(School)* Write the word count so that the **most frequent word comes first**.
3. *(School)* After `let l = [3, 1, 2]` and `let m = l` and `m.sort()`, what is `l`?
4. *(College)* Write `second_largest(l)` that gives the second largest number of a list, or `nothing` when the list has fewer than two.
5. *(College)* The planets table has the column `year`. Write one line that gives the names of the planets with a year longer than the earth's, shortest year first.
6. *(Advanced)* Why must a `packed` record be at most 18 trits? What happens to `Colour(13, 0, 14)`?
7. *(Advanced)* A list of one type, in Python, can be any mixture. Name one thing Tercet gains from the rule and one thing it loses.

**Answers**

**1.**

```tercet
say [x * 2 for x in 1..4]
say count([w for w in "a tree is a big plant".split(" ") where w.length > 3])
```

```text
[2, 4, 6, 8]
2
```

**2.** Sort the keys by `-counts[w]`:

```tercet
let sentence = "the cat and the dog and the bird"
var counts: map of text to int = {}
for word in sentence.split(" ")
    counts[word] = (counts.get(word) ?? 0) + 1
end for
for word in [w for w in counts.keys() sort by -counts[w]]
    say word, counts[word]
end for
```

```text
the 3
and 2
cat 1
dog 1
bird 1
```

(Equal counts keep the order of the map: `cat`, `dog` and `bird` came in this order.)

**3.** `[1, 2, 3]`: `m` is `l`.

```tercet
let l = [3, 1, 2]
let m = l
m.sort()
say l
```

```text
[1, 2, 3]
```

**4.**

```tercet
fun second_largest(l: list of int) -> int?
    if l.length < 2 then return nothing
    let copy = l.copy()
    copy.sort()
    return copy[-2]
end fun
say second_largest([4, 9, 2, 7]), second_largest([5]), second_largest([5]) ?? -1
```

```text
7 nothing -1
```

The function returns an `int?`; the caller handles the missing value with `??`. The work copies the list first, because `sort` changes a list in place and the caller would be surprised.

**5.** With the columns `name` and `year` of the sample table, the one line is the last line below; the line before it turns the order round:

```tercet
table planets
    name        year
    "Mercury"   0.241
    "Venus"     0.615
    "Earth"     1.0
    "Mars"      1.881
    "Jupiter"   11.86
    "Saturn"    29.45
    "Uranus"    84.02
    "Neptune"   164.8
end table
say [p.name for p in planets where p.year > 1.0 sort by -p.year]
say [p.name for p in planets where p.year > 1.0 sort by p.year]
```

```text
["Neptune", "Uranus", "Saturn", "Jupiter", "Mars"]
["Mars", "Jupiter", "Saturn", "Uranus", "Neptune"]
```

**6.** A packed record is a number, and the processor's word has 18 trits. A field of 3 trits goes from -13 to 13, so 14 does not fit. The translator says: `14 does not fit into blue, which goes from -13 to 13`; with a value found at run time, the same is a mistake that `try` can catch (second program of section 6).

**7.** Gained: the translator knows the type of every element, so `sum(items)` and `items[0] + 1` are checked before the program runs, and no element needs a label of its type in memory (all values are one word). Lost: a list of mixed things, such as a row of a table with texts and numbers, has to be a record or a tuple. Python's `listerr` above fails in the middle of `sum`.

Next: [Tercet 5: functions and errors](5-functions-and-errors.md).
