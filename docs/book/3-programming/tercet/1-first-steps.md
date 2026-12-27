# Tercet 1: first steps

**Level:** Start (age 8 to 11). Boxes called "Look closer" are for School (12 to 17) and for readers who already know Python.
**You need:** that you can start the TERN-1, type at the prompt and open the editor ([Part 2, chapter 1](../../2-using/01-start-the-machine.md), [chapter 4](../../2-using/04-the-prompt.md), [chapter 6](../../2-using/06-edit.md)). Nothing else.
**You will have:** written programs that say things, ask questions, choose, repeat, and answer *yes*, *no* and *maybe*.

Tercet is the newest language of the TERN-1, and the one made for it. It reads almost like English, and it has one thing that no ordinary language has: a question can be answered with **maybe**, because the computer itself counts in threes. This chapter shows that in the end. First the basics.

Every program in this chapter was typed into the real machine and run. What stands under a program is what the machine wrote, letter by letter.

## 1. The first program

Type this at the prompt (`C:\>`), and press Enter after each line:

```text
EDIT HELLO.TCT
```

The editor opens. Write one line:

```tercet
say "Hello!"
```

Press **F5**. The computer translates your program and runs it. (At the prompt you can do the same without the editor: `TCT /R HELLO.TCT`. `TCT` is the translator, `/R` means "and run it".) The screen shows:

```text
Hello!
```

There is also an editor that is made for this language: `TIDE HELLO.TCT`. It explains every word with F1, and *Help, Your first program* in its menu is a first lesson. See [TIDE](../../2-using/programs/tide.md). Everything in this chapter works in both.

`say` makes the computer say something. What is between the quotation marks (`"..."`) is written as it is. A piece of text in quotation marks is called a **text**.

The translator is called `TCT` and it makes a real program, `HELLO.EXE`, next to your text. After that, `HELLO` alone runs it again.

## 2. Sums and many things in one `say`

You can `say` several things, one after the other, with commas. Numbers are worked out first.

```tercet
say "Hello!"
say "I am a computer."
say 6 * 7
say "6 times 7 is", 6 * 7
```

```text
Hello!
I am a computer.
42
6 times 7 is 42
```

A comma puts one blank between the things. A number needs no quotation marks, and `6 * 7` is worked out: the star means *times*.

These are the signs for sums:

```tercet
say 5 + 3
say 5 - 8
say 5 * 3
say 17 // 5
say 17 % 5
say 17 / 5
say 2 + 3 * 4
say (2 + 3) * 4
```

```text
8
-3
15
3
2
3.4
14
20
```

| Sign | Means | Example |
|---|---|---|
| `+`, `-`, `*` | plus, minus, times | `5 * 3` is 15 |
| `/` | divided by, with the part behind the point | `17 / 5` is 3.4 |
| `//` | divided by, only the whole part | `17 // 5` is 3 |
| `%` | what is left over | `17 % 5` is 2 |

Times comes before plus, as in school: `2 + 3 * 4` is 14. Brackets say what to do first: `(2 + 3) * 4` is 20.

## 3. Boxes with names

A **variable** is a box with a name, and something inside. There are two kinds of box:

- `let` makes a box that **never changes**.
- `var` makes a box that **may change**.

```tercet
let name = "Ada"
var age = 10
say "{name} is {age} years old."
age = age + 1
say "A year later, {name} is {age}."
say "{name} has {name.length} letters."
```

```text
Ada is 10 years old.
A year later, Ada is 11.
Ada has 3 letters.
```

In a text, what stands inside `{ }` is worked out and put in: `{name}` becomes `Ada`, and `{name.length}` becomes the number of letters. Without braces, the text stays as it is:

```tercet
say 2 + 3 * 4
say 17 // 5, 17 % 5
say "{3 + 4} apples"
say "3 + 4 apples"
```

```text
14
3 2
7 apples
3 + 4 apples
```

The last two lines of that program show it: `{3 + 4}` became 7, and `3 + 4` without braces stayed what it was.

Look closer: if you try to change a `let` box, the translator does not run your program. It tells you why, and in which line:

```tercet
let count = 5
count = 6
say count
```

```text
LETFIX.TCT(2): error: count was made with 'let' in line 1 and does not change; 'var' makes one that does
```

Change `let` to `var` and it works. The computer says it before the program ever runs, so a mistake cannot hide.

## 4. Asking questions

`ask` shows a question, waits, and gives back what the person typed.

```tercet
let name = ask "What is your name? "
say "Hello, {name}!"
let answer = ask "How old are you? "
let age = answer.to_int() ?? 0
say "In ten years you will be {age + 10}."
```

This is what happened when it ran, with `Ada` and `10` typed on the keyboard:

```text
H:\>TCT /R ASKME.TCT
What is your name? Ada
Hello, Ada!
How old are you? 10
In ten years you will be 20.
H:\>
```

What you type is always a **text**, even when it looks like a number. `answer.to_int()` turns the text into a number. If it is no number (say somebody typed `banana`), the answer is `nothing`, and `?? 0` means "or else 0". Read `a ?? b` as "a, or b if there is nothing". So the program never breaks when someone types a wrong thing.

## 5. Choosing

`if` chooses. The parts are `if`, `elif` ("else if") and `else`, and the whole thing ends with `end if`.

```tercet
let answer = ask "How old are you? "
let age = answer.to_int() ?? 0
if age < 13
    say "You are a child."
elif age < 20
    say "You are a teenager."
else
    say "You are grown up."
end if
```

```text
H:\>TCT /R CHOOSE.TCT
How old are you? 15
You are a teenager.
H:\>
```

The computer looks at the first condition. If it is true, it does that part and skips the rest. If not, it looks at the next. `else` is for everything that was not caught before it. Every block ends with `end` and the kind of block: `end if`, `end for`, `end while`.

The blanks at the left of a line (the **indent**) only help *you* to read. The computer ignores them. What it watches is the word `end`. If you forget one, it tells you where the block began:

```tercet
let age = 9
if age < 13
    say "child"
```

```text
FORGOT.TCT(2): error: this 'if' has no 'end'
```

## 6. Doing things again

`for` counts. `1..5` means 1, 2, 3, 4, 5: both ends are in. `while` goes on for as long as something is true.

```tercet
for i in 1..5
    say i, "times 7 is", i * 7
end for

var n = 100
while n > 1
    write n, ""
    n = n // 2
end while
say n
```

```text
1 times 7 is 7
2 times 7 is 14
3 times 7 is 21
4 times 7 is 28
5 times 7 is 35
100 50 25 12 6 3 1
```

`write` is like `say`, but it stays on the same line. In the second part, `n` starts at 100 and is cut in half each time (`//` is the whole part), until it is no longer bigger than 1.

## 7. Yes, no and maybe

In most languages a question has two answers. In Tercet it has three: `yes`, `no` and `maybe`. A box that holds one of them is a **truth**. In the next program the box starts as `maybe`, because nobody has told it anything yet.

```tercet
let reply = ask "Is it raining? (yes, no or dunno) "
var raining = maybe
if reply = "yes"
    raining = yes
elif reply = "no"
    raining = no
end if

if raining
    say "Take an umbrella."
maybe
    say "Look out of the window."
else
    say "Leave the umbrella at home."
end if
```

If the person types `yes`, the box becomes `yes`, if `no`, then `no`. Anything else (here: `dunno`) leaves it `maybe`. The `if` has three parts that can run: the first for `yes`, `maybe` for maybe, and `else` for no:

```text
H:\>TCT /R MAYBE.TCT
Is it raining? (yes, no or dunno) dunno
Look out of the window.
H:\>
```

This is not a trick. The T18 processor works with three values in every wire, and Tercet gives you all three. A computer with only two values has to invent a way to say "I don't know"; here it has a word. [Part 1, chapter 4](../../1-counting/04-yes-maybe-no.md) tells the story of the three answers on paper.

## 8. A game: guess my number

Now put the pieces together. The computer has a secret number (42), and you guess. `<=>` compares two numbers and gives one of *three* answers: less (`-`), equal (`0`), more (`+`). The word `match` has one line for each of the three.

```tercet
let secret = 42
var tries = 0
var guess = 0
while guess <> secret
    guess = (ask "Your guess? ").to_int() ?? 0
    tries += 1
    match guess <=> secret
        - say "Too low."
        0 say "Right, in {tries} tries!"
        + say "Too high."
    end match
end while
```

```text
H:\>TCT /R GUESS.TCT
Your guess? 50
Too high.
Your guess? 30
Too low.
Your guess? 42
Right, in 3 tries!
H:\>
```

In `C:\SAMPLES` is a bigger version, `HILO.TCT`, in which the secret is chosen by chance. The samples are texts: first translate with `TCT /R C:\SAMPLES\HILO.TCT`, or open it with `EDIT`. [A tour of the samples](../samples.md) lists them all.

## 9. The same in Python

Many people who read this book know Python. The ideas are the same, and the differences teach something. Here is every program of this chapter as Python 3.12 would write it, and what it printed when it was run.

**Hello and sums.** Almost the same:

```python
print("Hello!")
print("I am a computer.")
print(6 * 7)
print("6 times 7 is", 6 * 7)
```

```text
Hello!
I am a computer.
42
6 times 7 is 42
```

```python
print(5 + 3)
print(5 - 8)
print(5 * 3)
print(17 // 5)
print(17 % 5)
print(17 / 5)
print(2 + 3 * 4)
print((2 + 3) * 4)
```

```text
8
-3
15
3
2
3.4
14
20
```

For positive numbers `//` and `%` are the same in both languages. For negative numbers they differ; [chapter 2](2-values-text-numbers.md) shows how.

**Boxes.** Python needs no `let` or `var`: any name can change. Tercet's `let` is a promise that the compiler keeps; Python has no word for it (a name written in capitals is only a habit).

```python
name = "Ada"
age = 10
print(f"{name} is {age} years old.")
age = age + 1
print(f"A year later, {name} is {age}.")
print(f"{name} has {len(name)} letters.")
```

```text
Ada is 10 years old.
A year later, Ada is 11.
Ada has 3 letters.
```

**Asking.** `ask` gives text, as `input()` does. `to_int()` with `?? 0` is what Python spells with `try` and `except`:

```python
name = input("What is your name? ")
print(f"Hello, {name}!")
answer = input("How old are you? ")
try:
    age = int(answer)
except ValueError:
    age = 0
print(f"In ten years you will be {age + 10}.")
```

```text
What is your name? Ada
Hello, Ada!
How old are you? 10
In ten years you will be 20.
```

**Choosing and repeating.**

```python
age = int(input("How old are you? "))
if age < 13:
    print("You are a child.")
elif age < 20:
    print("You are a teenager.")
else:
    print("You are grown up.")
```

```text
How old are you? 15
You are a teenager.
```

```python
for i in range(1, 6):
    print(i, "times 7 is", i * 7)

n = 100
while n > 1:
    print(n, end=" ")
    n = n // 2
print(n)
```

```text
1 times 7 is 7
2 times 7 is 14
3 times 7 is 21
4 times 7 is 28
5 times 7 is 35
100 50 25 12 6 3 1
```

Python's `range(1, 6)` stops *before* 6; Tercet's `1..5` includes the 5. In Tercet a loop of `for` over numbers asks for the first and the last, as people do.

**Maybe.** Python has no third truth value. The usual stand-in is `None`, and there is a trap: `if raining:` is false for `None`, so "I don't know" would be handled like "no". The program has to ask for `None` first.

```python
reply = input("Is it raining? (yes, no or dunno) ")
raining = None                  # Python has no third truth value; None is the usual stand-in
if reply == "yes":
    raining = True
elif reply == "no":
    raining = False

if raining is None:            # None must be asked for first: "if raining:" would call it false
    print("Look out of the window.")
elif raining:
    print("Take an umbrella.")
else:
    print("Leave the umbrella at home.")
```

```text
Is it raining? (yes, no or dunno) dunno
Look out of the window.
```

**The guessing game.** Python has no `<=>`. It chooses among three with two comparisons:

```python
secret = 42
tries = 0
guess = 0
while guess != secret:
    guess = int(input("Your guess? "))
    tries += 1
    if guess < secret:
        print("Too low.")
    elif guess == secret:
        print(f"Right, in {tries} tries!")
    else:
        print("Too high.")
```

```text
Your guess? 50
Too high.
Your guess? 30
Too low.
Your guess? 42
Right, in 3 tries!
```

Tercet's `match` with `-`, `0`, `+` becomes one machine instruction (BR3) on the T18. In Python the same choice is two tests. For a game that makes no difference; in a loop that runs a million times it does.

## Exercises

1. *(Start)* What does `say 2 + 3 * 4` print? And `say 17 // 5, 17 % 5`?
2. *(Start)* Write a program that says `Ada` three times, with `for`.
3. *(Start)* Write a program that asks for a number and says its double.
4. *(Start)* Write a program that asks for two numbers and says which is larger, or that they are the same. Use `match` and `<=>`.
5. *(School)* Change the guessing game so that it gives up after 5 wrong guesses and says what the secret was.
6. *(School)* What is the difference between `let` and `var`? Which one does the translator check, and when?
7. *(School)* In the raining program, what would happen if the `if` had no part `maybe`? (Try it.)

**Answers**

**1.** `14`, and `3 2`. The star comes before the plus; `//` gives the whole part (3) and `%` what is left over (2). The programs in sections 2 and 3 show both.

**2.**

```tercet
for i in 1..3
    say "Ada"
end for
```

```text
Ada
Ada
Ada
```

**3.**

```tercet
let n = (ask "A number? ").to_int() ?? 0
say "Double:", n * 2
```

With 21 typed:

```text
H:\>TCT /R EX2.TCT
A number? 21
Double: 42
H:\>
```

**4.**

```tercet
let a = (ask "First number? ").to_int() ?? 0
let b = (ask "Second number? ").to_int() ?? 0
match a <=> b
    - say "{b} is larger."
    0 say "They are the same."
    + say "{a} is larger."
end match
```

With 8 and 5 typed:

```text
H:\>TCT /R EX3.TCT
First number? 8
Second number? 5
8 is larger.
H:\>
```

**5.** Count the tries, look at the count before each question, and let `stop` end the program:

```tercet
let secret = 42
var tries = 0
var guess = 0
while guess <> secret
    if tries = 5
        say "No more tries. It was {secret}."
        stop
    end if
    guess = (ask "Your guess? ").to_int() ?? 0
    tries += 1
    match guess <=> secret
        - say "Too low."
        0 say "Right, in {tries} tries!"
        + say "Too high."
    end match
end while
```

With the guesses 1, 2, 3, 4, 5:

```text
H:\>TCT /R EX4.TCT
Your guess? 1
Too low.
Your guess? 2
Too low.
Your guess? 3
Too low.
Your guess? 4
Too low.
Your guess? 5
Too low.
No more tries. It was 42.
H:\>
```

**6.** A `let` box never changes, a `var` box may. The translator checks it before the program runs, and says which line tried to change a `let`. Python has no such check.

**7.** Without a part `maybe`, the value `maybe` goes to `else`, so for "dunno" the program would say "Leave the umbrella at home." That is a wrong answer to "I don't know"; the part `maybe` is what the three values are for. (The rule is in [the reference](../../../toolchain/tercet.md#three-valued-truth).)

Next: [Tercet 2: values, text and numbers](2-values-text-numbers.md).
