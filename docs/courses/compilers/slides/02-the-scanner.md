# Week 2: The scanner

**Kind:** Slides
**Level:** College.
**Time:** 90 minutes

A program is a long line of characters. The scanner cuts it into words: numbers, names, signs. Everything after it can then forget about spaces, line ends and comments.

> **Notes.** Reading: [How the compiler works](../../../toolchain/compiler-inside.md), "Phase 1: tokens". Lab: [Lab 2](../labs/02-the-scanner.md).

## Try it first

How many words has this line? Count them yourself first.

```text
while (n >= 10) { total = total + n; }   # add up
```

Then ask the scanner:

```text
H:\>mini -t tok.mini
  0  line 1   var
  1  line 1   name    n
  2  line 1   ,
  3  line 1   name    total
  4  line 1   ;
  5  line 2   while
  6  line 2   (
  7  line 2   name    n
  8  line 2   >=
  9  line 2   number  10
 10  line 2   )
 11  line 2   {
 12  line 2   name    total
 13  line 2   =
 14  line 2   name    total
 15  line 2   +
 16  line 2   name    n
 17  line 2   ;
 18  line 2   }
 19  line 3   end
H:\>
```

Did you count the comment? The brackets? Is `>=` one word or two?

> **Notes.** The program in `tok.mini` is the line above, with `var n, total;` in front. Count the tokens together on the board: line 2 has 14 (the comment is not one). The surprise for most: `>=` is one token.

## Tokens

A **token** has a **kind** (number, name, `while`, `+`, ...), sometimes a **value** (the number 10, the name `total`) and the **line** where it was.

| Source | Kind | Value |
|---|---|---|
| `while` | `while` | |
| `total` | `name` | its number in the table of names |
| `10` | `number` | 10 |
| `>=` | `>=` | |
| `# add up` | (no token) | |

The scanner throws away spaces, line ends and comments, but counts the lines, so that a later step can say "line 7".

## How it works

```text
void scan(void)
{
    int i = 0;
    int line = 1;
    int c;
    int n;
    char word[NAMELEN];

    while (src[i] != 0) {
        c = src[i];
        if (c == '\n') {
            line++;
            i++;
        } else if (c == ' ' || c == '\t' || c == '\r') {
            i++;
        } else if (c == '#') {                      /* a comment goes to the end of the line */
            while (src[i] != 0 && src[i] != '\n') {
                i++;
            }
        } else if (isdigit(c)) {
            ...
```

One loop over the characters. Look at the first character and decide:

- a digit: go on while there are digits, and make a number
- a letter: go on while there are letters or digits, and look the word up: `var`? `while`? else a name
- a sign: look at the next character too: `<` or `<=`?
- anything else: an error, with the line

> **Compare with binary.** A scanner is the same for every machine. The one place where ternary shows is the number: a scanner for a ternary language may accept `0t1T0` as a number (Tern C does), and Mini accepts only decimal numbers, which the code generator writes as decimal numbers for the assembler. The assembler makes balanced ternary of them.

## The two-character signs

```text
            } else if (c == '=' && src[i] == '=') {
                i++;
                add_token(T_EQ, 0, line);
            } else if (c == '=') {
                add_token(T_ASSIGN, 0, line);
```

`=` alone is assignment; `==` is compare. The scanner looks **one character ahead**. This rule is called **longest match**: take the longest word that is a token.

What would go wrong if the scanner took `=` first and then `=` again?

## The names

A name is looked up in a table, and the token carries the **number** of the name, not the text:

```text
int intern(char *name)
{
    int i;

    for (i = 0; i < nnames; i++) {
        if (strcmp(names[i], name) == 0) {
            return i;
        }
    }
    if (nnames >= MAXNAME || strlen(name) >= NAMELEN) {
        fail(0, "too many names, or a name that is too long");
    }
    strcpy(names[nnames], name);
    nnames++;
    return nnames - 1;
}
```

Later steps compare two numbers, not two strings. The table has room for 40 names of 11 letters. A 41st name gives a message. A longer name is cut to its first 11 letters without a word, which is a fault of this small scanner: lab 2 shows it.

## Errors

```text
H:\>mini -t badchar.mini
badchar.mini line 2: a character that Mini does not know
H:\>
```

A character that Mini does not know stops the compiler with the **file and line**. Not the column: Mini keeps only the line. A real compiler also gives the column; the compiler of Tern C gives file, line and a message in words.

> **Notes.** Ask what a better scanner would do: carry on and report all the errors. Mini stops at the first, and the book chapter on the compiler says what the real one does. Keep this honest: say that stopping at the first error is a limit of Mini.

## What you can do now

- cut a line of Mini into tokens by hand and check it with `mini -t`
- say what the scanner throws away and what it keeps
- say why the scanner looks one character ahead
- say why names are turned into numbers

Next week: the parser, which gives the tokens a structure.
