# Week 4: Names and kinds

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

The tree has the right shape, but `b = a + 1;` may use a name that nobody declared, and `t = 5;` may treat an array as a number. This step looks for such mistakes before any code is made.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Phases 3 and 4" (scopes and types). Lab: [Lab 4](../labs/04-names-and-kinds.md).

## Try it first

Three small Mini programs, each with a mistake that the parser does not see. Can you find it in each?

```text
var a;
a = 3;
b = a + 1;
```

```text
var t[4];
t = 5;
```

```text
H:\>mini -c bad1.mini
bad1.mini line 3: this name has not been declared
H:\>mini -c bad3.mini
bad3.mini line 2: this is an array: it needs an index in [ ]
H:\>
```

> **Notes.** Both programs are grammatically right. The mistakes are about **meaning**: an unknown name, and a use of an array as a single number.

## Syntax and meaning

| Step | Asks | Example of a mistake |
|---|---|---|
| scanner | is this a word of the language? | `@` |
| parser | are the words in an order that the grammar allows? | `a = 3` with no `;` |
| checks | does it **mean** something? | `b = 1;` when `b` was never declared |

The first two look at the shape. This one looks at **names**.

## The table of names

For each name the check keeps one number:

| Value | Meaning |
|---|---|
| -1 | not declared |
| 0 | a single number |
| n above 0 | an array of n numbers |

```text
int size_of[MAXNAME];               /* -1 not declared, 0 a single number, above 0 an array of that size */
```

The check walks the tree. At a `var` it fills the table. At every use it asks the table.

## Kinds

A **kind** (or **type**) says what you may do with a name. Mini has two kinds: a number and an array. The rules:

- a number is used without brackets
- an array is used with `[ index ]`, and only so
- a name is declared once, before its use

```text
void check_expr(int n)
{
    if (nk[n] == N_VAR) {
        if (size_of[nv[n]] < 0) {
            fail(nl[n], "this name has not been declared");
        }
        if (size_of[nv[n]] > 0) {
            fail(nl[n], "this is an array: it needs an index in [ ]");
        }
    } else if (nk[n] == N_ELEM) {
        if (size_of[nv[n]] < 0) {
            fail(nl[n], "this name has not been declared");
        }
        if (size_of[nv[n]] == 0) {
            fail(nl[n], "this is a single number: it has no index");
        }
        check_expr(na[n]);
    } else if (nk[n] == N_BIN) {
        ...
```

> **Compare with binary.** Types in a binary language also tell the size and the way numbers wrap (`unsigned`, 32 bits, 64 bits). Mini and Tern C have one number type, a word of 18 trits, which wraps around zero. Tern C has no `unsigned`, and says so in a message that explains why. A check here is the same work as for a binary machine; only the table of types is smaller.

## What the real compiler says

The same three kinds of mistake in a C program:

```text
int main(void)
{
    int a = 3;
    int t[4];

    b = a + 1;
    t = 5;
    unsigned int u = 7;
    return a;
}
```

```text
$ tern cc undecl.c -S
undecl.c(7): error: 'b' is not declared
undecl.c(8): error: = does not work on a whole array; copy it element by element or with memcpy
undecl.c(9): error: there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int
undecl.c(9): warning: variable 'u' is never used
```

Note two things. **Tern C reports all the mistakes**, Mini only the first (`fail` ends the program). And the message about `unsigned` is a message about the number system.

> **Notes.** Ask: how would you make Mini carry on after a mistake? (Keep a count, set the name to "declared" after the first complaint, and carry on; it is a theme of the project.) Do not claim that the real compiler's recovery is simple: it is a large part of its code.

## Static and dynamic

Everything in this lesson happens **before** the program runs. The check cannot know the **value** of `i` in `t[i]`. That is for week 9.

| | Static (compile time) | Dynamic (run time) |
|---|---|---|
| a name that is not declared | yes | |
| an array used as a number | yes | |
| `t[10]` with a size of 4 (a constant) | could be, Mini does not | |
| `t[i]` with `i` = 10 | no | yes, if you made the code check |
| division by zero | `a / 0` could be | the processor traps |

## What you can do now

- say what the checks look at that the parser does not
- say what the table of names holds and how the check uses it
- list three mistakes that the check finds, and one it cannot find
- compare Mini's errors with the ones of Tern C

Next week: the first code, through the stack.
