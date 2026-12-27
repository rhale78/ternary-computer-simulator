# Tercet 9: windows and graphics

**Level:** College (the first two sections are School).
**You need:** chapters [1](1-first-steps.md) to [6](6-classes-roles-choices.md).
**You will have:** programs with windows, buttons, fields, lists, bars and a drawing surface; the idea that **every property of a control follows what it is made of**; and a comparison with `tkinter`.

A window in Tercet is a class with controls in it. The same program runs on the desktop **WIN** and on the text screen of the prompt. Below, every program was run on the text screen and the window was copied out of the screen; the text screen draws the box with line characters. Keys were typed for the program (an empty line is the Enter key, which presses the button that has the arrows `► ◄`). A program with a window takes 20 to 30 seconds to translate on the simulated 5 MHz machine, nearly all of it for the library of windows.

## 1. A window with a button

```tercet
window Counter "Counter" size 30 by 8
    var n = 0
    label shown at 2, 1 "Count: {n}"
    button more at 2, 3 "&More"
    button less at 12, 3 "&Less" enabled n > 0
    on more.clicked do n += 1
    on less.clicked do n -= 1
end window

show Counter()
```

Three lines of the program are the whole idea.

- `label shown at 2, 1 "Count: {n}"` is a label at column 2, row 1. Its text has `{n}` inside, so it shows the variable `n`.
- `button less at 12, 3 "&Less" enabled n > 0` is a button that is **enabled only when `n > 0`**. The `&` marks the letter of the key.
- `on more.clicked do n += 1` runs when the button is pressed.

Nobody wrote "when `n` changes, redraw the label and switch the button". That is what *live* means: **every property of a control is a value that follows the values it is made of**. Here is the window after the Enter key was pressed three times on the button `More`:

```text
┌           Counter        [x] ┐
│                              │
│  Count: 3                    │
│                              │
│  ► More  ◄ [ Less  ]         │
│                              │
│                              │
│                              │
│                              │
└──────────────────────────────┘
```

`Count: 3`, and the button `Less`, which was dark at 0, is enabled. `show Counter()` opens the window and the program goes on running as long as a window is open.

The same with `tkinter`, Python's window library:

```python
import tkinter as tk

root = tk.Tk()
root.withdraw()
n = tk.IntVar(value=0)
shown = tk.Label(root)
more = tk.Button(root, text="More", command=lambda: n.set(n.get() + 1))
less = tk.Button(root, text="Less", command=lambda: n.set(n.get() - 1), state="disabled")

def refresh(*args):
    shown.config(text=f"Count: {n.get()}")
    less.config(state="normal" if n.get() > 0 else "disabled")

n.trace_add("write", refresh)
refresh()
for i in range(3):
    more.invoke()
print(shown.cget("text"), less.cget("state"))
root.destroy()
```

```text
Count: 3 normal
```

`tkinter` needs a variable object, a function that updates the label *and* the button, and a `trace` that calls it, and the update has to be written for every property. (The program above was run with the window hidden, and with the buttons pressed by program: it prints the label and the state of `Less`.) Python is better here in one way: `tkinter` is a toolkit for any desktop, with menus, dialogs, images and more; and there are Qt, GTK and the web.

## 2. Controls

| Control | Properties | Happens |
|---|---|---|
| `label` | `text` | |
| `button` | `text`, `enabled` | `clicked` |
| `check` | `text`, `enabled`, `checked` | `changed` |
| `choice` | the same; of those that stand one after the other one is checked | `changed` |
| `field` | `text`, `enabled` | `changed`, `entered` (Enter) |
| `list` | `items` (a list of text), `row` (-1: none), `enabled`; `chosen` is the text in the row or nothing | `changed`, `taken` (Enter, double click) |
| `bar` | `value`, 0 to 100 | |
| `canvas` | `width`, `height` in pixels; drawing functions | `mouse(m)` |
| the window | `title`, `cols`, `rows`, `closed` | `key(k)`, `menu(m)`, `closing`, `resized` |

A control is a line `kind name at x, y size columns by rows` and its properties. Places and sizes are in cells of the text screen. The name, the size and every property may be left out. A text behind the place needs no word in front of it; the other properties are named (`checked no`, `enabled n > 0`, `value level`).

What the user types is in `name.text`, `check.checked`, `list.row` at once, and a label that uses it follows by itself:

```tercet
window Echo "Echo" size 36 by 8
    label at 2, 1 "Type here:"
    field line at 2, 2 size 30 by 1
    label at 2, 4 "In capitals: {line.text.upper()}"
    label at 2, 5 "{line.text.length} letters"
end window

show Echo()
```

```text
┌                Echo            [x] ┐
│                                    │
│  Type here:                        │
│  hello                             │
│                                    │
│  In capitals: HELLO                │
│  5 letters                         │
│                                    │
│                                    │
└────────────────────────────────────┘
```

The word `hello` was typed in the field. Nobody wrote an `on change`. Another example, with a bar, two buttons and a text that all follow `level`:

```tercet
window Bars "Bars" size 36 by 8
    var level = 50
    bar b at 2, 1 size 30 by 1 value level
    label at 2, 3 "Level {level}"
    button up at 2, 5 "More" enabled level < 100
    button down at 12, 5 "Less" enabled level > 0
    on up.clicked do level += 10
    on down.clicked do level -= 10
end window

show Bars()
```

```text
┌                Bars            [x] ┐
│                                    │
│  █████████████████████░░░░░░░░░    │
│                                    │
│  Level 70                          │
│                                    │
│  ► More ◄  [ Less ]                │
│                                    │
│                                    │
└────────────────────────────────────┘
```

Two Enter presses on `More` gave level 70. A larger form with a field, a check box, two round choices, a list that is filled in `opened()`, and a bar whose length follows the row of the list:

```tercet
window Form "Form" size 44 by 14
    label at 2, 1 "Name"
    field who at 10, 1 size 20 by 1 "Ada"
    check loud at 2, 3 "Shout" checked no
    choice small at 2, 5 "small" checked yes
    choice large at 12, 5 "big"
    list pets at 2, 7 size 14 by 4
    label at 20, 3 "Hello, {if loud.checked then who.text.upper() else who.text}!"
    label at 20, 5 "Size: {if large.checked then "large" else "small"}"
    label at 20, 7 "Pet: {pets.chosen ?? "none"}"
    bar level at 20, 9 size 20 by 1 value pets.row * 25 + 25
    fun opened()
        pets.items = ["cat", "dog", "fish", "owl"]
    end fun
end window

show Form()
```

```text
┌                    Form                [x] ┐
│                                            │
│  Name    Ada                               │
│                                            │
│  [ ] Shout         Hello, Ada!             │
│                                            │
│  (•) small ( ) big Size: small             │
│                                            │
│  cat          ░    Pet: none               │
│  dog          ░                            │
│  fish         ░    ░░░░░░░░░░░░░░░░░░░░    │
│  owl          ░                            │
│                                            │
│                                            │
│                                            │
└────────────────────────────────────────────┘
```

(`fun opened()` runs when the window is there. The labels on the right show the greeting, the size and the pet; nothing was chosen yet, so the pet is `none`.)

## 3. A calculator without a key for the result

`SUMS.TCT` is in `C:\SAMPLES`. It has two fields. Its labels use `live a = first.text.trim().to_real()`: a value that is `nothing` while the field is no number, and the labels show `?` then. Nobody presses an equals key:

```text
┌                    Sums                [x] ┐
│                                            │
│  First number    12                        │
│                                            │
│  Second number   0.75                      │
│                                            │
│                                            │
│  Sum          12.75                        │
│  Difference   11.25                        │
│  Product      9                            │
│  Quotient     16                           │
│                                            │
│                                            │
│  [ Swap  ]   [ Close  ]                    │
│                                            │
│                                            │
└────────────────────────────────────────────┘
```

After `5` was typed in the first field:

```text
┌                    Sums                [x] ┐
│                                            │
│  First number    5                         │
│                                            │
│  Second number   0.75                      │
│                                            │
│                                            │
│  Sum          5.75                         │
│  Difference   4.25                         │
│  Product      3.75                         │
│  Quotient     6.66667                      │
│                                            │
│                                            │
│  [ Swap  ]   [ Close  ]                    │
│                                            │
│                                            │
└────────────────────────────────────────────┘
```

Everything that depends on the field followed it, including the quotient `6.66667`. (The button `Swap` is enabled only when the two texts differ.) In Python this would be the same trick as `COUNTER`, repeated for each of the four labels.

## 4. A canvas

`canvas` is a surface of pixels (6 by 14 in a cell). It has `clear(colour)`, `line(x1, y1, x2, y2, colour)`, `fill(x, y, width, height, colour)`, `circle(x, y, radius, colour)`, `disc(...)`, and `draw(x, y, text, colour)`. A colour has **three trits**, one for each of red, green and blue: `0t+--` is red, `0t+++` white, `0t---` black. Draw in `opened()`:

```tercet
window Picture "Picture" size 40 by 12
    canvas c at 1, 1 size 38 by 10
    fun opened()
        c.clear(0t---)
        c.fill(10, 10, 60, 40, 0t+++)
        c.circle(150, 70, 30, 0t+++)
        c.line(0, 0, c.width - 1, c.height - 1, 0t+++)
        c.draw(10, 100, "Tercet", 0t+++)
    end fun
end window

show Picture()
```

On the text screen a canvas is shown with half-block characters, so only the white parts can be seen in a text, and nothing of the colours:

```text
┌                Picture             [x] ┐
│                                        │
│ ▀▀▀▀▀▀▀▀▀▀▀▀                           │
│                                        │
│                                        │
│   ▀▀▀▀▀▀▀▀▀▀▀▀▀      ▀▀▀  ▀▀▀          │
│                ▀▀▀▀                    │
│                    ▀ ▀▀                │
│                      ▀▀▀▀▀▀▀▀          │
│   Tercet                   ▀▀▀▀        │
│                                ▀▀▀▀    │
│                                    ▀▀▀ │
│                                        │
└────────────────────────────────────────┘
```

In WIN the same program draws in colour. The sample `SUNSET.TCT` draws a sky in six bands, a sun and trees, and plants a tree where you click (`on sky.mouse(m) where m.button = 1 ...`); `MOTHS.TCT` is a small game with arrow keys, a timer (`every 150 ms`) and a watch on distances. Read them with `EDIT`; they use only what is in these two chapters and in [chapter 7](7-programs-that-watch.md).

## 5. Windows are classes

A window may have `let`, `var`, `fun`, `prop`, `new` and watches, just like a class, and `show Counter()` makes one object. `close()` closes it, and a window that was closed has ended with all its watches. The window can have a menu (`menu "&File\n &Open\n -\n &Quit\n"` and `on menu(m)`), and `message(text, title, buttons)`, `question(...)` and `choose_file(...)` open the usual dialogs. The reference has the details: [the contract](../../../spec/10-tercet.md#windows). A window has at most 60 controls, and at most five windows are open at once.

## 6. The whole screen

Without a window a program can have the whole screen for a picture, in WIN and at the prompt:

```tercet
graphics double
    var x = 0
    var over = no
    on key(k) do over = yes
    while not over
        screen.clear(screen.rgb(-13, -13, -5))
        screen.disc(x, 80, 9, screen.rgb(13, 9, -13))
        screen.draw(4, 150, "Any key ends", screen.rgb(4, 4, 4))
        x = (x + 1) % screen.width
        screen.show()
    end while
end graphics
```

A sun runs from left to right until a key is pressed. `double` means two pictures: you draw in one that nobody sees, and `screen.show()` puts it on the screen between two frames, so nothing flickers. Plain `graphics` shows every line at once, and `graphics fine` has more and smaller points (648 by 486) but only 27 colours. The text screen comes back behind `end graphics`, and also when the program stops with an error: you can always read the message. `mouse.x` and `mouse.y` count points of the picture there. The sample `LANTERNS.TCT` lets paper lanterns rise over a lake; the [contract](../../../spec/10-tercet.md#the-whole-screen) lists all orders.

## Exercises

1. *(School)* Change `COUNTER` so that it cannot go above 5 and cannot go below 0. How many presses of `More` are needed to disable it?
2. *(School)* Write a window with one field, and a label that tells how many words the text in the field has.
3. *(College)* In `ECHO`, why is there no `on` line?
4. *(College)* Write the Python (`tkinter`) program for `ECHO`. Which line corresponds to the `label` with `{line.text.upper()}`?
5. *(Advanced)* A control with a property `enabled n > 0`: what does the compiler have to know to refresh it when `n` changes? What does it cost when no property uses `n`?

**Answers**

**1.**

```tercet
window Count5 "Up to five" size 30 by 8
    var n = 0
    label at 2, 1 "Count: {n}"
    button more at 2, 3 "&More" enabled n < 5
    button less at 12, 3 "&Less" enabled n > 0
    on more.clicked do n += 1
    on less.clicked do n -= 1
end window

show Count5()
```

Five presses of `More`; the window after five Enter keys:

```text
┌          Up to five      [x] ┐
│                              │
│  Count: 5                    │
│                              │
│  [ More  ] ► Less  ◄         │
│                              │
│                              │
│                              │
│                              │
└──────────────────────────────┘
```

**2.**

```tercet
window Words "Words" size 36 by 6
    field line at 2, 1 size 30 by 1
    label at 2, 3 "{line.text.split(" ").length} words"
end window

show Words()
```

```text
┌               Words            [x] ┐
│                                    │
│  one two three                     │
│                                    │
│  3 words                           │
│                                    │
│                                    │
└────────────────────────────────────┘
```

(`split(" ")` of an empty text gives one empty piece, so an empty field says "1 words". That is the answer of the function and not what a person would like; an exercise for the reader to improve.)

**3.** Because the labels use `line.text`, and a property of a control follows what it is made of. `on` is for something that has to *happen* when a change comes (a file to write, a sound); what only has to be *shown* follows by itself.

**4.** In Python you would make a `StringVar`, a `trace_add("write", ...)` that sets two labels, and the `Entry` with the variable; the line `label.config(text=f"In capitals: {var.get().upper()}")` inside that function corresponds to the label. The Tercet program has no such line.

**5.** The compiler sees which variables and fields the expression reads (`n`) and puts a check after each place where `n` is changed; the check compares the new value with the old and redraws the control only if it is not the same. When no property and no watch uses `n`, an assignment to `n` is the same machine code as in any other program ([chapter 10](10-inside.md) has the numbers).

Next: [Tercet 10: how it works inside](10-inside.md), and, as a summary, [the cheat sheet](11-cheat-sheet.md).
