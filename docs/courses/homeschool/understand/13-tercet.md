# Unit 13: Tercet, a language made for three values

**Level:** School (14 to 18).
**Time:** about 60 minutes, then 25 minutes for the worksheet.
**You need:** unit 3 (logic), unit 11.
**You will have:** a student who writes a short program in Tercet with a three-way `match`, lists and a default value, and who can say what a language gains from having *maybe* built in.

```mermaid
flowchart TD
    N[a number n] --> M{match n compared with 0}
    M -- minus --> A[below zero]
    M -- zero --> B[zero]
    M -- plus --> C[above zero]
```

*Figure 1: The `match` in `SIGNS.TCT`. One branch for each of three results.*

## The aim

Tern C added a few ternary features to C. **Tercet** starts from the other end: a small, readable language in which *yes, maybe, no* and the three-way compare are part of the design. The student sees what that looks like, and whether it is worth it.

## What to say and do

**1.** Type `SIGNS.TCT`:

```text
fun sign_word(n: int) -> text
    match n <=> 0
        - return "below zero"
        0 return "zero"
        + return "above zero"
    end match
end fun

let numbers = [5, -3, 0, 12, -7, 0, 0, 9, -1, -20]
var below = 0
for n in numbers
    if n < 0 then below += 1
end for
say "{below} of {numbers.length} numbers are below zero."
say sign_word(numbers[1]), sign_word(numbers[2]), sign_word(numbers[0])
say "the largest is", most(numbers), "and the sum is", sum(numbers)
say "twelve".to_int() ?? -1
```

| Part | What it does |
|---|---|
| `fun ... end fun` | a function; `-> text` says what it gives back |
| `match n <=> 0` | compare with zero and choose by the result, `-`, `0` or `+` |
| `let` and `var` | a name that does not change, and one that does |
| `for n in numbers` | go through a list |
| `say` | print |
| `?? -1` | a default if the left side fails (`"twelve"` is no number) |

**2.** Run it with `TCT /R SIGNS.TCT`:

```text
H:\>TCT /R SIGNS.TCT
4 of 10 numbers are below zero.
below zero zero above zero
the largest is 12 and the sum is -5
-1
```

3. Ask: "Which line shows a three-way choice?" The `match`. Compare with the BASIC `BRANCH` of Stage 2 and the `BR3` of unit 10: the same idea in three languages.
4. The `maybe` branch of `if` in `MAYBE.TCT` (Discover unit 6) is the language's own third answer. Ask: "When is it wrong to have `maybe` in a language?" When the program must be sure: a lock, a payment. There `maybe` must be turned into yes or no on purpose.
5. Let the student write a small program of their own: a list of five temperatures, how many are below 0, and the warmest. Run it. The book chapter [Tercet 1](../../../book/3-programming/tercet/1-first-steps.md) has more.

> **Compare with binary.** Many languages have a three-way compare: `<=>` in some, `cmp` in others, and `Comparable` interfaces. The built-in *maybe* is rarer: SQL has `NULL`, with its own three-valued logic, and it is a famous source of mistakes. A third truth value is easy to add to a language, and hard to use well.

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| `match` has no branch for one result | A case was forgotten | Write all three |
| Indentation mistakes | `end` words close blocks | Match each `end` with its opener |
| A number from text fails | `"twelve"` is not a number | Use `?? default` |

## How to see that it was understood

Ask: "What would `say 'abc'.to_int() ?? 0` print?" `0`, because the left side cannot be a number.

**Next:** [worksheet 13](13-tercet-worksheet.md), then [unit 14](14-processes-and-locks.md).
