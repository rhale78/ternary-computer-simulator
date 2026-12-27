# Unit 16: Review of units 13 to 15, and the project

**Level:** School (11 to 14).
**Time:** the review 60 minutes; the project 3 to 5 sittings of about 50 minutes.
**You need:** the machine, the Lab, worksheets 13 to 15.
**You will have:** a teenager who has finished Build: a test, a built adder, a program, and a short report.

```mermaid
flowchart LR
    R[Review and test] --> P[Project: plan]
    P --> H[Hardware: the adder in the Lab]
    P --> S[Software: ADD3.BAS made better]
    H --> C[Compare: do they agree?]
    S --> C
    C --> W[Write the report]
    W --> X[Diploma]
```

*Figure 1: The last unit of Build.*

## Part 1: the review (60 minutes)

| Game | How | What it checks |
|---|---|---|
| **Name the chip** | You say what a chip does; your teenager gives its U number | unit 13 |
| **Read the listing** | Give the listing of `HI.ASM` and ask where the text and the stop are | unit 14 |
| **Command race** | You name a job ("a folder called X with a file in it"); your teenager types the commands | unit 15 |

Then [test 4](16-review-4-test.md): 20 points, 30 minutes. Scores as before: 16 or more, go on.

## Part 2: the project, "An adder, twice"

Your teenager builds the **same adder two ways** and compares them:

1. **In hardware.** In the Lab, build the 3-trit ripple adder from full adders (you may start from the example **3-trit ripple adder** and then rebuild it without looking). Test **nine** pairs of numbers by setting the switches. Write a table of inputs and outputs.
2. **In software.** Change `ADD3.BAS` so that it prints a table for a list of at least five sums (use a `FOR` loop) and shows the answer of the program and of the machine side by side.
3. **Compare.** For every pair the three must agree: the Lab, the program, and `CALC`. Where they disagree, find out why (hint: the number of places).
4. **Report.** One page, written or typed (`EDIT REPORT.TXT`): what you built, what you tried, what surprised you, and **one thing where binary would be better and one where ternary would**. Honest answers are better than loud ones.

The [rubric](project-rubric.md) has four rows and 12 points. It helps you to see where your teenager is strong. When it is done, fill in the [diploma](diploma.md).

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| The Lab adder gives odd answers | A wire is missing | The notes on the board say what is open |
| The program and the Lab disagree | A different number of places | Count the places of each |
| A report with only good things | Pride | Ask: "what would a skeptic say?" |

## How to see that it was understood

The report. If the teenager can say why the adder works and where it stops working (too many places), it is understood.

**Next:** Stage 3, [Understand](../understand/README.md), for about 14 to 18. Or read [Part 4 of the book](../../../book/4-machine/01-electricity-and-three-levels.md), the machine from transistors up.
