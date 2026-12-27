# Week 3: The parser

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

Tokens are a flat list. `2 + 3 * 4` must become something that says: multiply first. The parser builds a **tree**. The tree is what the rest of the compiler works on.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Phases 3 and 4: the syntax tree". Lab: [Lab 3](../labs/03-the-parser.md). Quiz 1 is this week or next, on weeks 1 to 3.

## Try it first

What is `2 + 3 * 4`? Fourteen, not twenty. Why, when you read from the left? Now ask the parser for the tree of the line:

```text
H:\>mini -p tiny.mini
block
  declare a
  assign a
    operator +
      number 2
      operator *
        number 3
        number 4
  print
    variable a
H:\>
```

Where in the tree is the `*`, and what is below it?

> **Notes.** The program is `var a; a = 2 + 3 * 4; print a;`. The tree has `operator +` with a number 2 and `operator *` below it. The deeper an operation, the earlier it is done.

## A grammar

A **grammar** says which token lists are programs. It is written as rules; each rule gives a name to a shape:

```text
statement  = "var" name { "," name } ";"
           | name [ "[" expr "]" ] "=" expr ";"
           | "print" expr ";"
           | "while" "(" expr ")" block
           | "if" "(" expr ")" block [ "else" block ]
block      = "{" { statement } "}"
expr       = sum [ ( "<" | ">" | "<=" | ">=" | "==" | "!=" ) sum ]
sum        = term { ( "+" | "-" ) term }
term       = unary { ( "*" | "/" | "%" ) unary }
unary      = "-" unary | primary
primary    = number | name [ "[" expr "]" ] | "(" expr ")"
```

`{ x }` means any number of x, `[ x ]` means none or one. The order of the rules **is** the precedence: `term` is deeper than `sum`, so `*` binds tighter than `+`.

## One rule, one function

```text
int parse_term(void)
{
    int left = parse_unary();
    int op;

    while (tk[pos] == T_STAR || tk[pos] == T_SLASH || tk[pos] == T_PERCENT) {
        op = tk[pos];
        pos++;
        left = new_node(N_BIN, op, left, parse_unary(), -1);
    }
    return left;
}

int parse_sum(void)
{
    int left = parse_term();
    int op;

    while (tk[pos] == T_PLUS || tk[pos] == T_MINUS) {
        op = tk[pos];
        pos++;
        left = new_node(N_BIN, op, left, parse_term(), -1);
    }
    return left;
}
```

This is **recursive descent**: each rule of the grammar is a function that calls the functions of the rules below it. `parse_sum` calls `parse_term` for both sides. The loop `while (...)` is the `{ }` of the rule.

> **Notes.** Walk through `2 + 3 * 4` on the board: `parse_sum` calls `parse_term` which reads `2` and returns; the loop sees `+`, calls `parse_term`, which reads `3`, sees `*`, reads `4`, makes `3 * 4`; back in `parse_sum`, `2 + (3 * 4)`.

## The tree

```text
int new_node(int kind, int value, int a, int b, int c)
{
    if (nnode >= MAXNODE) {
        fail(tl[pos], "the program is too big");
    }
    nk[nnode] = kind;
    nv[nnode] = value;
    na[nnode] = a;
    nb[nnode] = b;
    nc[nnode] = c;
    nn[nnode] = -1;
    nl[nnode] = tl[pos];
    nnode++;
    return nnode - 1;
}
```

A node has a **kind**, a **value**, up to three **children** and a **next** (the following statement). They are stored in parallel arrays, and a node is a number. No pointers, no `malloc`: the whole tree is six arrays.

| Kind | Meaning |
|---|---|
| number, variable | a leaf |
| operator | two children, the sign in the value |
| assign, print | the value to assign or print below |
| while, if | condition, body, and for `if` also the `else` part |
| block | a list: the first statement, the rest by `next` |

## The same numbers, other brackets

```text
H:\>mini -p brack.mini
block
  declare a
  assign a
    operator *
      operator +
        number 2
        number 3
      number 4
  print
    variable a
H:\>
```

Brackets change the tree. The tree has no brackets: they are only the way to say which node goes where.

## Errors

```text
H:\>mini -c bad2.mini
bad2.mini line 3: I expected ; here
H:\>
```

`expect(T_SEMI)` looks at the next token and stops with a message if it is not a `;`. The line is the line of the token **after** the place where the `;` is missing: the parser only knows it is wrong when it sees something else. That is why the message of a real compiler often points one line late.

> **Compare with binary.** The parser is the same for any target. The famous problem of the **dangling else** (which `if` does an `else` belong to?) is solved in Mini by putting every body in braces; C solves it with a rule. Nothing here depends on the number system.

## What you can do now

- write a grammar for a small language
- turn one rule into one function
- draw the tree of an expression, and say why `*` is deeper than `+`
- say where the line of an error message comes from

Next week: the tree is the right shape; is it a good program?
