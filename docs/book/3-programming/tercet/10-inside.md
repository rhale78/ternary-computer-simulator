# Tercet 10: how it works inside

**Level:** Advanced to Research. The last section is for graduate students and is full of open questions.
**You need:** chapters [3](3-choices-and-loops.md) to [7](7-programs-that-watch.md); for the C parts, [Tern C 1 and 2](../c-1-first-programs.md) and [Part 5, chapter 9, the compiler](../../5-inside/09-compiler.md).
**You will have:** what the compiler writes for each idea of Tercet; how memory is given back; what a watch costs, with a measurement; the laws of the three-valued logic checked by a program; and a map of where Tercet stands among reactive, dataflow and constraint systems.

Marks as in the rest of the book: a statement is **read** in the repository (and linked), **measured** by running the machine (the program is shown), or **recalled** from the literature (and marked so). Where nothing is known, it says so.

## 1. From a text to a program

`TCT.EXE` is a small starter. It runs three programs one after the other, because together they would not fit into the memory of the machine ([the contract](../../../spec/10-tercet.md#tools)):

| Step | Program | Reads | Writes |
|---|---|---|---|
| 1 | `TERCET.EXE` | the `.TCT` source | Tern C, `NAME.C`; finds all types first |
| 2 | `CC.EXE` | that C | assembly |
| 3 | `ASM.EXE` | that assembly and the parts of the library the program uses | `NAME.EXE` |

`TCT /S NAME.TCT` keeps the C, so you can read what Tercet made. All values are **one word**: a number, or the address of something that belongs to the collector. No value carries its type around, because the compiler knows every type. The library is `os/lib/tercet.h` and `tercet*.c`.

Python makes a similar journey (source, bytecode, interpreter), and shows it with the `dis` module:

```python
import dis

def sign(a, b):
    if a < b:
        return "less"
    elif a == b:
        return "equal"
    return "more"

dis.dis(sign)
```

```text
  3           0 RESUME                   0

  4           2 LOAD_FAST                0 (a)
              4 LOAD_FAST                1 (b)
              6 COMPARE_OP               2 (<)
             10 POP_JUMP_IF_FALSE        1 (to 14)

  5          12 RETURN_CONST             1 ('less')

  6     >>   14 LOAD_FAST                0 (a)
             16 LOAD_FAST                1 (b)
             18 COMPARE_OP              40 (==)
             22 POP_JUMP_IF_FALSE        1 (to 26)

  7          24 RETURN_CONST             2 ('equal')

  8     >>   26 RETURN_CONST             3 ('more')
```

The Python bytecode keeps the types out of the *program* too, but every value in the interpreter carries a type, and `COMPARE_OP` has to look at it each time. In Tercet the translator had the types already, and the C has none of that.

## 2. What the compiler wrote

These five listings were produced by `TCT /S` on this machine, and shown **without the declarations at the beginning** of each file.

### Text and numbers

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

A text in the program is a string with its length in front (`s1`, `s2`, ...). `t_start` tells the collector where the variables with addresses are (`t_roots`). `say` with several values collects them (`t_open`, `t_put`, `t_putc`) and writes them at once with `t_say`. The product `6 * 7` is still written as a product in the C: Tercet leaves it to the C compiler (Part 5 describes its optimiser) and does not work it out itself.

### Three ways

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

`<=>` is the comparison of Tern C that makes one `CMP`, and the chain of `?:` makes jumps on `t1`. With statements in the arms instead of values, Tercet writes the `branch` of Tern C, which is one `BR3`. The jump on three signs is the instruction of the T18 that this language was made around ([Part 4, chapter 9](../../4-machine/09-instructions-flow-memory-ports.md)).

### Maybe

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

`branch` has a part for each sign (`pos`, `zero`, and the third is the `neg` that is left out here). `and` is `&`, the smaller of two trits, and its right side is worked out only when the left one is not `no`: `(t1 = g_door) < 0 ? -1 : t1 & ((g_price > 2) ? 1 : -1)`. The comparison `g_price > 2` is turned into a trit, 1 or -1, by `? 1 : -1`.

### A class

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

An object is a struct whose first word is the **table of its class**: name, parent, roles, how it is printed and compared, size, and behind that the methods that a child replaces. `t_object` makes it (and gives it to the collector), `i_Counter` sets the fields, and `m_Counter_more` is the method. **No class replaces `more`**, so `main` calls it directly. A method that some child replaces is called through the table.

### A reaction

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

`v1` works out the watched value (`x`), `v2` is the reaction. `x1` is a small array, the *site* of the watch (`struct t_site` in `tercet.h`): its word 0 says which line changed something, its word 1 is the list of watches that live at this site. **Behind the assignment to `x`** stands `if (x1[1]) { x1[0] = 4; t_react(); }`: when no watch lives, that is one load and one branch (the column "no such watch alive" of section 4); otherwise the line (here 4) is noted and `t_react` compares and runs what is due. `quiet` is watched by nobody, so its assignment is **only the assignment**. That one idea is why watches cost nothing where there are none.

## 3. The collector

All memory is given back by one mark-and-sweep collector ([the contract](../../../spec/10-tercet.md#classes-and-roles)): it looks through the stack, the globals (the roots, `t_roots`) and the heap, marks what it can reach, and frees the rest. Cycles are no problem, as `COLLECT` in [chapter 6](6-classes-roles-choices.md) showed. `collect()` runs it at once and gives the number of words in use. A watch does not keep its object alive (chapter 7).

```tercet
trusted
var junk: list of text = []
let base = collect()
for i in 1..2000
    junk.add("item number {i}")
end for
let full = collect()
junk = []
let after = collect()
say "words in use at the start:        ", base
say "with 2000 texts in a list:        ", full
say "after the list was let go:        ", after
```

```text
words in use at the start:         243
with 2000 texts in a list:         48843
after the list was let go:         729
```

At the start 243 words were in use (the library's own). Two thousand texts in a list took about 48,600 words, and when the list was let go, all but a few hundred came back. The few hundred are the rest of the run: the list's own structure, and what `say` and the loop left.

What this chapter *cannot* tell you, because it was not measured: how long a collection takes for a large heap, and whether the heap can be fragmented by many small texts. The contract says that "when the memory is full because of many small values and not one large one, the message can be without a line". That is the one known sign.

## 4. What a watch costs

The compiler follows each watched value through all the functions it uses and adds code **only where one of its variables, fields or lists is changed** (or read, for `read`). The contract gives this table: cycles beyond those of the bare statement, measured in a loop with the reaction `n += 1`.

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

"No such watch alive" is a watch that is in the source but does not live now (its block was left, or it was erased): one load and one branch where the value is written, two where it is read. At 5 MHz one cycle is 0.2 microseconds.

**I measured two of the rows myself.** A trusted program reads the cycle counter with `cycles()` around a loop of 200 rounds, once with a variable that nobody watches (the bare statement) and once with the watched one:

```tercet
trusted
let rounds = 200
var n = 0
var u = 0
var x = 0
var w = 0
var y = 0
var s = 0
on change(x) do n += 1
on read(y) do n += 1

var start = cycles()
for i in 1..rounds
    u = i
end for
let bare_write = (cycles() - start) // rounds

start = cycles()
for i in 1..rounds
    x = i
end for
let watched_write = (cycles() - start) // rounds

start = cycles()
for i in 1..rounds
    s = w
end for
let bare_read = (cycles() - start) // rounds

start = cycles()
for i in 1..rounds
    s = y
end for
let watched_read = (cycles() - start) // rounds

say "u = i, nobody watches u:       ", bare_write, "cycles a round"
say "x = i, on change(x) with n += 1:", watched_write, "cycles; beyond the bare one:", watched_write - bare_write
say "s = w, nobody watches w:       ", bare_read, "cycles a round"
say "s = y, on read(y) with n += 1: ", watched_read, "cycles; beyond the bare one:", watched_read - bare_read
say "reactions:", n
```

```text
u = i, nobody watches u:        16 cycles a round
x = i, on change(x) with n += 1: 1148 cycles; beyond the bare one: 1132
s = w, nobody watches w:        16 cycles a round
s = y, on read(y) with n += 1:  2087 cycles; beyond the bare one: 2071
reactions: 400
```

| Row | Contract | Measured here (beyond the bare statement) |
|---|---|---|
| `x = i`, `on change(x)`, reaction runs | 1,030 | 1,132 |
| `s = y`, `on read(y)`, reaction runs | 2,090 | 2,071 |

The read row agrees within 1 %. The write row is 10 % higher here; the program above had two other watches alive (`n` is shared) and ran on a whole system with its timer, which the contract does not say about its own measure. The order of magnitude and the shape are the same.

**An assignment that nobody watches is the same as in C.** The test: two programs that differ by one `on change` for a *different* variable, translated with `TCT /S`. The loop `plain = i` is the same in both:

```tercet
var watched = 0
var plain = 0
on change(watched) do say "w", watched
for i in 1..3
    plain = i
end for
watched = 1
```

```tercet
var watched = 0
var plain = 0
for i in 1..3
    plain = i
end for
watched = 1
```

```c
    for (i_ = 1, t2 = 3; i_ <= t2; i_ += 1) {       // in the first, as in the second
        g_plain = i_;
    }
```

(The C of the first program has more around it: `t_watches`, `t_watch_new`, `t_watch_start`, and behind `watched = 1` the lines `if (x1[1]) { x1[0] = 7; t_react(); }`; the second has none of that.) Only the watched variable carries code.

In a program that watches the system a loop round costs about 5 cycles more (one load and a branch), and a program that does not watch it pays nothing. From a change at a pin to the text on the screen it takes about 12,000 cycles (2.4 ms), and a program that only waits takes about 0.2 % of the processor for a pin or a timer and under 1 % for a file (contract; not measured again here).

What the table shows is a shape: an unwatched assignment costs nothing; a watched one costs hundreds of cycles for the check and a thousand for a short reaction; the kinds that must compare a whole list (`added`, `removed`) cost the most, and more the longer the list is.

## 5. The laws of three values

`and` is the smaller and `or` the larger of two trits, `not` turns the sign: Kleene's strong three-valued logic (K3). Instead of asserting its laws, ask the machine. This program tries every one of the 27 triples of `yes`, `maybe` and `no`:

```tercet
let all = [yes, maybe, no]
var commutes = 0
var associates = 0
var distributes = 0
var de_morgan = 0
var absorbs = 0
var middle = 0
var contradiction = 0
var cases = 0
for a in all
    for b in all
        for c in all
            cases += 1
            if (a and b) = (b and a) and (a or b) = (b or a) then commutes += 1
            if ((a and b) and c) = (a and (b and c)) and ((a or b) or c) = (a or (b or c)) then associates += 1
            if (a and (b or c)) = ((a and b) or (a and c)) and (a or (b and c)) = ((a or b) and (a or c)) then distributes += 1
            if (not (a and b)) = ((not a) or (not b)) and (not (a or b)) = ((not a) and (not b)) then de_morgan += 1
            if (a and (a or b)) = a and (a or (a and b)) = a then absorbs += 1
            if (a or not a) = yes then middle += 1
            if (a and not a) = no then contradiction += 1
        end for
    end for
end for
say "cases:", cases
say "commutative:      ", commutes
say "associative:      ", associates
say "distributive:     ", distributes
say "De Morgan:        ", de_morgan
say "absorption:       ", absorbs
say "a or not a = yes: ", middle
say "a and not a = no: ", contradiction
```

```text
cases: 27
commutative:       27
associative:       27
distributive:      27
De Morgan:         27
absorption:        27
a or not a = yes:  18
a and not a = no:  18
```

All 27 satisfy commutativity, associativity, distributivity (both ways), De Morgan's laws, and absorption. Only 18 of 27 satisfy `a or not a = yes`, and 18 of 27 `a and not a = no`: they fail exactly where `a` is `maybe` (9 triples).

Together this says (recalled, and easy to prove from these facts): `yes`, `maybe`, `no` with `and`, `or`, `not` form a **De Morgan algebra** (a distributive lattice with an order-reversing negation) and **not a Boolean algebra**, because the complement laws fail. Two consequences:

1. **No formula built from `and`, `or` and `not` is always `yes`**: give every variable the value `maybe`, and every such formula is `maybe`, since `and`, `or` and `not` of `maybe` are `maybe`. K3 has **no tautologies**. The law of the excluded middle is not one. What *is* true is monotony: if you replace a `maybe` by a `yes` or a `no`, an answer that was `yes` or `no` does not change. A program that is correct for `maybe` stays correct when more is known.
2. The set `{and, or, not}` cannot make the constant `yes` out of nothing but `maybe`. It is **not functionally complete** on three values. In Tercet the constants are literals, so they are available, but the missing operation matters for hardware: [Part 6, chapter 3](../../6-deep/03-three-valued-logics.md) and [chapter 4](../../6-deep/04-median-and-consensus.md) treat what needs to be added (and why `agree` and the median are there).

**What the language does with it.** An `if` has a part for each value (the order is fixed: `if`, `elif`, `maybe`, `else`), `while` goes on only for `yes`, `when` has a part for each *change to* a value, and a comparison with `nothing` is `maybe`. `??` replaces `nothing` **and** `maybe`. Is that all that is needed? Many three-valued systems add an implication. The two usual ones differ at `maybe → maybe`: in Kleene's it is `maybe`, in Łukasiewicz's it is `yes` (recalled). Tercet has none; a program defines the one it wants as `not a or b` (Kleene's).

## 6. Where watches stand among other ideas

All of the following are *recalled* from the literature; the names are given so that you can look them up.

| Idea | A change of x causes... | Time | A cycle is... | Where Tercet differs |
|---|---|---|---|---|
| a spreadsheet | the cells that read x are worked out again | pull or push, no time | an error | `live` is the same idea, but reactions with effects (say, write a file) are also allowed |
| reactive streams (Rx) | a value is *pushed* through operators | events in time | possible, by design | no operators or streams: a watch is a place in the program, not an object in a graph |
| signals (Vue, Solid, MobX, Svelte `$:`) | the effects that read x run again | push, batched | detected or limited | `together` is the batch; a watch has the **lifetime of its block** |
| functional reactive programming (Fran, Elm) | a behavior is a function of time | continuous or discrete | not allowed | no time-varying values as such: `every` is a clock, not a stream |
| synchronous languages (Esterel, Lustre) | one reaction per instant, all at once | logical time, proven bounded | rejected at compile time | a cycle is only found **at run time**, after 1,000 rounds |
| constraint systems (ThingLab, Cassowary) | the system is solved so that the constraint holds | solver | solved or an error | `live` cannot be assigned to: it is one-way, not a constraint |
| the observer pattern | a list of callbacks is called | immediately | yours to prevent | the compiler adds the calls, only where a watched value changes |

The features that Tercet has *together*, as far as the contract says: reactions run **to completion** and never interrupt each other (rule 2); several reactions to one change run in the order of the source (rule 5), which makes a program deterministic whatever the order the compiler found; a `live` value is worked out **when read**, so no reaction sees one that is out of date (rule 3); reactions can be batched with `together` (rule 4); watches have lifetimes of blocks, objects and loop rounds; a watch is **three-valued** (`when` with `maybe`), and it can watch what is not the program's (pins, files, the clock) with the same words.

Honest list of what it lacks that others have: no operators to combine streams of events; no proof of termination (the 1,000 rounds are a guard, not a guarantee); no real-time bound for system events (12,000 cycles from a pin to the screen is a measurement, not a promise); a `watch` does not see through a function value called in its condition, and does not see memory that something other than Tercet changes ([contract](../../../spec/10-tercet.md#limits-of-version-1)).

## Exercises

*(Levels as in the book. The last four are **open**: no answer is given because none is known to the author.)*

1. *(Advanced)* Read the C of `HELLO`. Which function writes the 42, and where was `6 * 7` worked out?
2. *(Advanced)* In the cost table the row `x = 1` (same value, watch alive) costs 510 cycles and an unwatched assignment 0. List what a watched assignment has to do that an unwatched one does not (use the C of `REACT`).
3. *(Advanced)* Prove that no formula built from `and`, `or` and `not` is always `yes`. Why does a *constant* `yes` in the formula make the proof fail?
4. *(Advanced)* Write in Tercet Łukasiewicz's implication and print its table. Where does it differ from `not a or b`?
5. *(Research, open)* The contract guards against reactions that set each other off with a limit of 1,000 rounds. Is there a static condition (on the source) that is **sufficient** for termination of all reactions, and is a useful one, which allows `a` to change `b` and `b` to change `c` but not a cycle? What would it have to reject that real programs do?
6. *(Research, open)* Rule 5 says reactions run in the order of the source. Rules 2 and 4 make them run to completion and in batches. Define a formal semantics (operational) for `on change`, `when`, `once`, `live` and `together` that makes the claim "a program is deterministic" precise, including when a reaction is added or erased by another one. Is the language **confluent**? Would it be if the order of the source were not used?
7. *(Research, open)* Is a *watch that does not keep its object alive* a weak reference, an ephemeron, or something new? State the property the collector must have for a watch on `size` of an unreachable object to run **never**, and one for it to run *at most once more*.
8. *(Research, open)* A compiler that follows a watched value through all functions may be able to move the checks: instead of testing after each assignment, test at the end of the loop round (when no reaction in between could tell the difference). When is that **observably** the same? What does it do to rule 2?
9. *(Research, open)* The T18 has Kleene's min and max as single instructions. Does a hardware **edge detector** for `when` (a trit that remembers its last value) give the language a cheaper `when`? Estimate the gain from the cost table.
10. *(Research, open)* The comparison table sorts systems by what a *cycle* means. Where would a three-valued variant of a synchronous language (a signal that can be `maybe` in an instant) put its **causality analysis**? Is Kleene's logic the logic that Berry's constructive semantics uses? (Recalled: it is closely related; the exact relation is the exercise.)

**Answers** (for 1 to 4)

**1.** `t_put_int` writes the 42, as the last item of the `t_open ... t_say` row. The C has `(6 * 7)`: the translator did not work the product out. Whether CC does is not visible in this listing (it shows the C, not the assembly).

**2.** In the listing: the test `if (x1[1])`, a store that notes the line (`x1[0] = 4`) and a call of `t_react()`. `t_react` (in `os/lib/tercet_watch.c`) runs *rounds* until nothing is due: in each round it works out the watched values that were marked, compares them with the last ones, and calls the reactions of those that differ; it stops a chain of rounds at `MOST_ROUNDS` (the 1,000 of the contract). A reaction may also change something that is watched, which is what makes the next round. All of this is code that an unwatched assignment does not have. How the 510 cycles divide among these steps was not measured.

**3.** Give every variable the value `maybe`. By induction on the formula: a variable is `maybe`; `not maybe` is `maybe`; `maybe and maybe` and `maybe or maybe` are `maybe`. So every formula is `maybe`, which is not `yes`. If the formula may contain the constant `yes`, then `yes` is a formula and it is `yes`; the induction step fails for it, because the base case is no longer "only `maybe`".

**4.**

```tercet
fun kleene(a: truth, b: truth) -> truth = not a or b
fun lukasiewicz(a: truth, b: truth) -> truth
    if a = yes and b = no then return no
    if a = yes and b = maybe then return maybe
    if a = maybe and b = no then return maybe
    return yes
end fun
let all = [yes, maybe, no]
for a in all
    for b in all
        say a, "->", b, ":", kleene(a, b), lukasiewicz(a, b), if kleene(a, b) = lukasiewicz(a, b) then "" else "  <- differs"
    end for
end for
```

```text
yes -> yes : yes yes
yes -> maybe : maybe maybe
yes -> no : no no
maybe -> yes : yes yes
maybe -> maybe : maybe yes   <- differs
maybe -> no : maybe maybe
no -> yes : yes yes
no -> maybe : yes yes
no -> no : yes yes
```

They differ in one place only, `maybe -> maybe`: Kleene's `not a or b` is `maybe`, Łukasiewicz's is `yes`.

Next: the [cheat sheet](11-cheat-sheet.md).
