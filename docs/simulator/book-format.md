# How to write for the book

The texts in `docs/` are plain Markdown. You can read them on GitHub or in any editor. The program in `tools/book` makes the readable book of them: pages with a contents list, a search, boxes, exercises whose answers open on a click, slides, and worksheets for the printer.

This page shows every form with an example. You need nothing else to write a chapter, a quiz or a whole course.

## Try it

```bash
node tools/book/build.mjs artifacts/me/book
```

Then open `artifacts/me/book/index.html`. No server and no packages are needed. (If `web/node_modules` is missing, the book uses the fonts of your computer.)

| Command | What it does |
|---|---|
| `node tools/book/build.mjs` | makes the book in `web/dist/book`, where the server finds it at `/book/` |
| `node tools/book/build.mjs <folder>` | makes it in another folder. The folder must be empty, or hold a book made before |
| `--strict` | counts every complaint as a failure |
| `--teacher` | makes the book for teachers, with the answer keys, in `teacher-keys/html` |
| `node tools/book-links.mjs docs/book` | checks the links only |

`npm run build` in `web/` and the start scripts make the book, too.

The program tells you about everything it does not understand, with file and line:

- A **complaint** (a link to nothing, an unknown level, an answer without an exercise) does not stop it. The words stay on the page.
- A **refusal** (an address or a tag that could do harm) stops it. No book is made until the text is repaired.

## Which files become pages

| Folder | In the book |
|---|---|
| `docs/start` | first steps |
| `docs/book` | the parts and chapters |
| `docs/courses` | courses: plans, slides, worksheets, quizzes, exams, rubrics |
| the other folders of `docs` | the section Reference |
| `teacher-keys` | never in the public book |

`docs/book/README.md` is the table of contents. A chapter that is in no table there gets a complaint, because nobody would find it.

Give files and folders plain names with small letters, digits and hyphens: `03-carry.md`. Blanks and other signs in a name are refused. A number in front gives the order.

## The top of a page

A page begins with its name. The lines below it are the head. All of them are optional.

````markdown
# 3. Adding with a carry

**Level:** School (12 to 17). The last section is for College.
**Time:** 40 minutes
**You need:** pencil and paper, and the chapter about the balance scale.
**You will learn:**

- to add two numbers in balanced ternary
- to say why a carry can be minus one

The text begins here.
````

| Line | Meaning |
|---|---|
| `**Level:**` | for whom. The words are `Start`, `School`, `College`, `Advanced` and `Research`, or `all`. The first sentence counts; what follows is for the reader |
| `**Time:**` | how long the work takes. The reading time is counted by the program |
| `**You need:**` | what the reader has to know or have. `**Read it with:**` is the same |
| `**You will have:**` | what is there at the end |
| `**You will learn:**` | the goals, as a list or as one sentence |
| `**Kind:**` | for slides, worksheets and so on, see below. A chapter has none |
| `**Points:**`, `**For:**` | for exams, rubrics and answer keys |

## Boxes

A box is a quotation that begins with a bold name and a full stop.

````markdown
> **Try it.** Cut four cards and write 1, 3, 9 and 27 on them.

> **Compare with binary.** Eight bits have 256 values, five trits have 243.

> **Careful.** `1T` is one number and not two: 3 − 1 = 2.

> **For the curious (College).** There are 3ⁿ ways to lay n weights, and each gives another number.

> **For teachers.** Real weights make this chapter last a whole lesson.

> **Stop here if you like.** You know the whole idea now. The rest makes you faster.
````

A box can hold several paragraphs, lists and code; put `>` before each line, also before the empty ones. A level in brackets says for whom a box is. Any other bold name makes a quiet box without a colour.

## Exercises with answers

Write the exercises as a numbered list, and the answers under a heading `Answers` with the same numbers. In the book each answer sits under its exercise and opens on a click. A printed page has only the answers that are open; if none is, it says how to get them.

````markdown
## Exercises

1. What number is `1T0`?
2. (School) Which numbers can two weights weigh?

## Answers

1. `1T0` = 9 − 3 = 6.
2. From −4 to 4: nine numbers.

   Each of them has one way only.
````

A longer answer may also begin with its number in bold, `**2.**`, and go on over several paragraphs.

## Words of the glossary

In the glossary each word is a paragraph of its own: the word in bold, a colon, the meaning.

````markdown
# Glossary

**trit**: one digit with three values: minus, nothing, plus.

**tryte**: nine trits. The smallest piece of memory with an address.
````

The first time such a word stands in a chapter, the reader can touch it, or reach it with the Tab key, and sees the meaning. You do nothing for that. One paragraph for each word is important: a second word in the same paragraph is not found.

You can link to a word like to a heading: `glossary.md#trit`.

## Pictures

The words in the square brackets are for people who cannot see the picture. Say what it shows, not that it is a picture. The line below, in italics and with `Figure` and a colon, is the caption.

````markdown
![A scale with an apple of 2 grams on the left and a weight of 3 grams on the right](scale.svg)

*Figure 1: The apple and the weight of 1 gram balance the weight of 3 grams.*

> **In words.** On the left pan are the apple and the weight 1. On the right pan is the weight 3. The beam is level.
````

"In words" is for a picture that needs more than one sentence. Everybody can open it.

A picture wider than 1,000 points is shown twice: as a whole, and below that in its real size in a pane that scrolls.

Pictures lie beside the texts, as `.svg`, `.png`, `.gif` or `.jpg`. An SVG file is read strictly and written anew: shapes, paths and text are kept. Scripts, links, styles and pictures from elsewhere are not allowed.

## Drawings with arrows

A `mermaid` block becomes a drawing in the colours of the book. Known are the simple forms of `flowchart`, `stateDiagram-v2` and `sequenceDiagram`.

````markdown
```mermaid
flowchart LR
    A[apple] --> S{balanced?}
    S -- yes --> W[write it down]
    S -- no --> A
```
````

A drawing the program does not understand stays as text, with a complaint.

## Code

Say which language it is. With `file=` the reader gets the steps to try it in the machine.

````markdown
```tercet file=APPLE.TCT
let apple = 3 - 1
say "The apple weighs {apple} grams."
```
````

Every block of code has a button that copies it. What the machine prints is `text`.

## Links

Link to the Markdown file, as on GitHub: `[the scale](../1-counting/01-the-balance-scale.md#three-places)`. The book makes the right page of it, and on paper the name of the chapter. Allowed are files of this repository that are there, and addresses with `https:`, `http:` and `mailto:`.

HTML in the text is not needed. A few plain tags such as `<kbd>`, `<sub>`, `<sup>`, `<br>` and `<details>` work, without attributes. All others stop the program.

## Slides

One file for each lesson. Every `##` begins a new slide, and what stands before the first one is the title slide. The notes are for the teacher.

````markdown
# Lesson 1: three places

**Kind:** Slides
**Level:** School (12 to 17).
**Time:** 45 minutes

Four weights, one apple.

> **Notes.** Put a real scale on the table before the lesson begins.

## A weight has three places

- on the left
- on the shelf
- on the right

> **Notes.** Ask first: how many places does a weight have? Most say two.
````

The page shows the slides below each other. The button "Show the slides" fills the screen with one: arrow keys turn them, `N` shows the notes, `Escape` ends it. Printed, each slide has its notes below it. The notes are in the public book, so no answers to an exam belong there.

## Worksheets

A line of underscores is a line to write on. `Room to draw` leaves a space of 1 to 25 cm.

````markdown
# Worksheet 1: weighing

**Kind:** Worksheet
**Level:** School (12 to 17).
**Time:** 20 minutes

1. Write 5 with the signs `1`, `0` and `T`.

   ______

2. Draw the scale for 7 grams.

   *Room to draw: 5 cm*

## Answers

1. `1TT`
2. The apple and the 3 on the left, the 9 and the 1 on the right.
````

It prints with a line for the name and without the answers. The link "The same with answers" leads to a second page that has them.

An empty cell of a table becomes a box to write in, on worksheets, quizzes and exams. The room to draw works on all three as well.

## Diplomas

````markdown
# Diploma of weighing

**Kind:** Diploma
**Level:** Start (8 to 11).

This certifies that

______

has weighed apples with 1, 3 and 9.
````

It prints on one page of its own with a frame, in large letters, without a label and without lines for name and date at the top: write these where they belong.

## Quizzes

Choices are a list with `a)`, `b)` and so on. The answer begins with the right letter, a full stop and the reason.

````markdown
# Quiz 1

**Kind:** Quiz
**Level:** School (12 to 17).

1. What does `T` mean?
   - a) ten
   - b) minus one
   - c) nothing
2. Which numbers do the weights 1, 3 and 9 reach?

## Answers

1. b. The letter looks like a minus sign.
2. −13 to 13.
````

The reader chooses and sees at once whether it was right, and why. Nothing is counted, kept or sent.

## Exams

Every question ends with its points. The program adds them up and compares them with the head.

````markdown
# Exam 1

**Kind:** Exam
**Level:** School (12 to 17).
**Time:** 45 minutes
**Points:** 5

1. Write 8 in balanced ternary. (2 points)

   ______

2. Which of these is 6? (3 points)
   - a) `1T0`
   - b) `110`
````

An exam has no answers. If you write some, they are left out of the public book, with a complaint; but they are in the repository for everybody to read. Write them into an answer key.

## Rubrics

A table: what you look at in the first column, then one column for each step.

````markdown
# Rubric: a report about a program

**Kind:** Rubric
**Points:** 6

| What | Not yet (1) | Good (2) | Very good (3) |
|---|---|---|---|
| The program | does not run | runs | runs, and mistakes of the user do not stop it |
| The text | says what was done | says why | says why, and what else was possible |
````

## Week plans

A table with `Week` as the first column. `3-4` is two weeks. The program complains when a week is missing.

````markdown
# Week plan

**Kind:** Week plan
**Level:** School (12 to 17).
**Time:** 3 weeks, 3 lessons of 45 minutes in each

| Week | Topic | Read | Do |
|---|---|---|---|
| 1 | Weighing | the balance scale | cards |
| 2-3 | Adding | adding with a carry | worksheet 1 |
````

## Answer keys, only for teachers

A key lies in `teacher-keys/` at the top of the repository, in the same folders as the exam it belongs to. Git ignores this folder: **never commit a key**.

````markdown
# Key to exam 1

**Kind:** Answer key
**For:** Exam 1

1. `10T`: 9 − 1 = 8. One point for the number, one for the way.
2. a.
````

`tools/teacher-keys.mjs` knows which exams and quizzes need a key; a test of the book fails when one is missing. It lies outside of `tools/book` on purpose, because nothing in there may open a key.

`node tools/book/build.mjs --teacher` makes a book with the keys on your own computer, inside `teacher-keys/`. The public book never opens a file from there: the program looks at the real place of every file, refuses links in the file system, and checks at the end that nothing came from this folder.

## How it is made

| File in `tools/book` | Task |
|---|---|
| `sources.mjs` | the only place that opens a source file |
| `markdown.mjs`, `forms.mjs` | from text to blocks, and from blocks to the forms of this page |
| `addresses.mjs`, `links.mjs` | the only place that makes addresses; where a link leads |
| `html.mjs`, `render.mjs`, `frame.mjs` | the only place that writes elements; the pages |
| `diagram.mjs`, `drawings.mjs`, `code.mjs` | drawings with arrows, SVG files, coloured code |
| `site.mjs`, `output.mjs`, `build.mjs` | all pages, the search, writing the folder, the command |
| `theme/` | style and the three scripts of the pages |

The same texts always give the same files. The tests are in `tools/book/test`, with a small book that uses every form: `node --test "tools/book/test/*.test.mjs"`. One of them builds every example of this page. What the server allows the pages to do is in [server.md](server.md), and what they store is in [COMPLIANCE.md](../COMPLIANCE.md).
