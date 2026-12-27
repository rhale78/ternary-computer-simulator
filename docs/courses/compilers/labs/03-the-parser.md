# Lab 3: The parser

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes

Files: `code/mini.c`, `code/tiny.mini`, `code/brack.mini`. Work in a copy of `mini.c`.

## 1. Trees by hand

Draw the tree of each (a node and its children, indented):

1. `1 + 2 * 3 - 4` ______
2. `-a * b` ______
3. `x < y + 1` ______

Check each with `mini -p` (put it in `print ...;` with `var x, y, a, b;`).

4. Which were right? ______ What did you get wrong? ______

## 2. Left or right

Put `print 8 - 3 - 2;` in a file.

5. The tree from `mini -p`: ______
6. The output when you run it: ______ (is that what school taught you?)
7. In `parse_sum`, replace the `while` loop by this, so that the right side is another sum:

```c
if (tk[pos] == T_PLUS || tk[pos] == T_MINUS) {
    op = tk[pos];
    pos++;
    left = new_node(N_BIN, op, left, parse_sum(), -1);
}
```

   The new tree: ______ The new output: ______
8. Which is "left associative" and which "right associative"? ______ Which does the grammar of week 3 describe? ______

## 3. Precedence

9. Which function would you change to make `<` bind tighter than `+`? ______ (Do not do it; say what you would do.)

## 4. Errors

10. The message for `print 3 +;`: ______
11. The message for `while (a < 3) print a;` (a body without braces): ______ Why that message? ______
12. A `}` too many at the end: ______ A `{` without `}`: ______

## Hand in

The sheet.
