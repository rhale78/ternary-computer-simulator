# Compilers on the TERN-1

**Level:** College.
**Time:** 10 weeks, one lesson of 90 minutes and one lab of 90 to 120 minutes each week

A first course on how a compiler works, by building a small one. Mini is a language with integers, arrays, `while` and `if`; its compiler, written in Tern C in one file of about a thousand lines, reads a program and writes TERN-1 assembly. Each week adds a step: scanner, parser, checks, code through the stack, code in registers, decisions, optimising, checks at run time. Then you compare it with the two real compilers of the machine, Tern C and Tercet. Every number and every listing in the slides was printed by the machine.

> **For teachers.** Everything you need is in this folder. The answer keys are in a file that opens only with a password: [how teachers get it](../README.md#how-a-teacher-gets-the-keys). The programs of the course are in [code](code/); you can run them without the web page, with the `tern` tool.

## For whom

- computer science and engineering students in a first course on compilers or language processing
- programmers who know C and want to see what lies behind `cc`

## Prerequisites

- the [assembly course](../assembly/README.md), or the same knowledge: registers, the stack, calls, flags and jumps (weeks 1 to 4 of it)
- one programming language, C best: the compiler that you read is in Tern C
- a computer with a web browser; for the command-line parts also the .NET SDK to build `tern` ([the guide](../../guide/start.md))

## What you will be able to do (tested by the quizzes, the exam and the project)

1. say what the steps of a compiler are, and what each takes and gives
2. write a scanner and say why it looks one character ahead
3. write a grammar and turn it into a recursive-descent parser; draw the tree of an expression
4. make the checks that need a table of names, and say what can only be found at run time
5. make code for expressions and statements, through the stack and in registers, and say what a spill is
6. make the code for `if` and `while`, and say what a three-way compare (`BR3`) gives and does not give
7. add a small optimisation, and measure what it gains
8. add a run-time check, and measure what it costs
9. read the output of the real compiler (`tern cc -S`) and say what it does that Mini does not
10. change the compiler of a small language and test the change

## Calendar

| Week | Topic | Slides | Lab |
|---|---|---|---|
| 1 | What a compiler does | [1](slides/01-what-a-compiler-does.md) | [1](labs/01-what-a-compiler-does.md) |
| 2 | The scanner | [2](slides/02-the-scanner.md) | [2](labs/02-the-scanner.md) |
| 3 | The parser | [3](slides/03-the-parser.md) | [3](labs/03-the-parser.md), quiz 1 |
| 4 | Names and kinds | [4](slides/04-names-and-kinds.md) | [4](labs/04-names-and-kinds.md) |
| 5 | Code through the stack | [5](slides/05-code-through-the-stack.md) | [5](labs/05-code-through-the-stack.md) |
| 6 | Registers | [6](slides/06-registers.md) | [6](labs/06-registers.md), quiz 2 |
| 7 | Decisions and loops | [7](slides/07-decisions-and-loops.md) | [7](labs/07-decisions-and-loops.md), project starts |
| 8 | Making the code faster | [8](slides/08-making-code-faster.md) | [8](labs/08-making-code-faster.md), quiz 3 |
| 9 | Checks at run time | [9](slides/09-checks-at-run-time.md) | [9](labs/09-checks-at-run-time.md) |
| 10 | The real compilers | [10](slides/10-the-real-compilers.md) | [10](labs/10-the-real-compilers.md), quiz 4, project due |

The [week plan](week-plan.md) says what to read and do. The quizzes are [1](quizzes/quiz-1.md), [2](quizzes/quiz-2.md), [3](quizzes/quiz-3.md) and [4](quizzes/quiz-4.md). The [final exam](exams/final-exam.md) is in the week after week 10. The [project](project/project.md) has its own [rubric](project/rubric.md).

## Grading (a proposal, change it as you like)

| Part | Share |
|---|---|
| four quizzes | 15 % |
| labs (done or not done) | 20 % |
| project | 30 % |
| final exam | 35 % |

## What to install

For the web page, nothing. For the labs, `tern` (built as the book says) and a folder for the course programs, given to the machine with `--share folder`: inside, it is drive `H:`. Copy the folder `code/` of this course into it. The compiler of Mini is compiled by `cc` on the machine itself.

## What this course does not teach

- **Functions, text, floating point.** Mini has none. The calling convention is in the assembly course; the real compiler is the place to see it.
- **Real optimisation.** Week 8 adds three small optimisations. The page "How the compiler works" has the rest, with a before and after for each.
- **Parser generators and theory.** The grammar is written by hand into functions. Automata, LR parsing and attribute grammars are for a longer course.
- **Speed measurements to the last digit.** Cycle counts on this machine move from run to run, by up to about a tenth. Take the smallest of several runs and read the first digits.

## Binary and ternary, side by side

Most of a compiler is the same for every processor. The course says where it is not.

| Part | Same as binary | Different here | Better or worse |
|---|---|---|---|
| scanner, parser, tree, checks | all of it | numbers `0t...` can be written in the source; no `unsigned` | the same, and one less type to check |
| code through the stack, registers, spills | all of it | nothing | the same |
| decisions | compare and jump | a compare gives three answers; `BR3` and `branch` use them | even cost in the measurement, not always cheaper |
| multiply | `MUL` is slow | `* 3`, `* 9` are shifts; `x * 10` is a shift and an add | good for powers of 3, no help for powers of 2 |
| divide | `DIV` is slow | a shift right rounds, `DIV` truncates: no shortcut | worse than a binary machine, where `x >> 1` works for powers of 2 |
| bounds check | one unsigned compare | no unsigned: two tests | costs a little more |
| the compiler of the compiler | | Tercet compiles into C, Tern C into assembly | the same idea as in any language that stands on another |

## How it fits other curricula

The topics follow the usual order of a first course on compilers (ACM/IEEE computer science curricula list scanning, parsing, semantic analysis, code generation and optimisation under programming languages): scanning, parsing, semantics, code, optimisation. Week 4 and week 7 can be taken together for a shorter course; week 9 can be dropped.

## Licence

The programs are MIT, the texts CC BY-SA 4.0. Use and change them for your teaching, and keep the name of the licence.
