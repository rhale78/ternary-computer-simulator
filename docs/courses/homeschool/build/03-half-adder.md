# Unit 3: The half adder

**Level:** School (11 to 14).
**Time:** about 50 minutes, then 20 minutes for the worksheet.
**You need:** unit 2, the Lab in the page.
**You will have:** a teenager who has built a half adder from two gates in the Lab, tested it, and read the same thing in a table printed by the machine.

```mermaid
flowchart LR
    A[A] --> S[SUM gate]
    B[B] --> S
    A --> C[CONS gate]
    B --> C
    S --> R[S: the trit to write]
    C --> K[C: the carry]
```

*Figure 1: A half adder is two gates that look at the same two trits.*

## The aim

Your teenager adds two trits **with gates**: one gate writes the trit, another finds the carry. This is the first step from tables to a computer.

## What to say and do

1. Write on paper: `1 + 1 = 1T`. Ask: "Which gate gives the `T` and which the `1`?" SUM gives `T`, CONS gives `1`.
2. Ask: "What do we call a part that adds two trits and gives the sum trit and the carry?" A **half adder** ("half" because it cannot take a carry from below).
3. In the Lab, the easiest way in is the menu **Circuit**, then **Open** (the window is called *Open a circuit*): the examples include the **Half adder**. Open it. Set both switches to `+`. The sum S shows `-` and the carry C shows `+`. Together `+-`, which is 3 − 1 = 2. The page says so itself. The side panel has a tab **Truth table** ("9 rows. Click a row to set the switches."); we read it on the real page, and its nine rows are the table of worksheet 3.
4. Now build it yourself. This is the exercise **Add two trits** of the Lab: "Build a half adder. S shows the lower trit of A + B, C shows the carry." Use one SUM gate and one CONS gate, and wire A and B to both. Set the switches to each of the nine cases, and watch the truth table in the side panel.
**5.** Look at what the **machine** says. The program `ADDER` adds two numbers with the same gates as the processor, trit by trit:

```text
C:\>ADDER 1 1
     1 =         1
     1 =         1

place    a  b  carry in    half  c1    sum  carry out
    1    1  1      0       T     1     T    1
    3    0  0      1       0     0     1    0
    9    0  0      0       0     0     0    0
   27    0  0      0       0     0     0    0
   81    0  0      0       0     0     0    0
  243    0  0      0       0     0     0    0
  729    0  0      0       0     0     0    0
 2187    0  0      0       0     0     0    0
 6561    0  0      0       0     0     0    0

The gates say 2, the processor says 2.
```

Read the first row: place 1, both trits `1`. The column **half** is `T` (that is SUM), the column **c1** is `1` (that is CONS), and the sum column is `T` with a carry out of `1`. The second row, place 3, has a **carry in** of `1` and writes it as the sum `1`. 1 + 1 = 2. The line at the bottom says the gates and the processor agree.

> **Compare with binary.** A binary half adder uses XOR for the sum and AND for the carry, two gates as well. The ternary one has nine cases instead of four, and it adds a whole trit (log₂ 3 ≈ 1.58 bits) in one step. The Lab has an example, **Ternary and binary full adder**, that puts both side by side: "SUM matches XOR, CONS matches AND and ANY matches OR. The ternary one tells 7 sums apart, the binary one 4."

## What usually goes wrong

| What you see | Why | What helps |
|---|---|---|
| An open input or two outputs on one wire | The Lab notes it | Read the notes on the board; they say what is wrong |
| S and C swapped | Easy to mix up | S is the trit you write; C is what you carry |
| Switch does not move | You clicked a different part | Click on a **position** of the switch, or select it and press Space |

## How to see that it was understood

Ask: "What do S and C show for `T` and `T`?" S is `+` and C is `-`: −2 is `T1`, written trit `1` with carry `T`.

**Next:** [worksheet 3](03-half-adder-worksheet.md), then [unit 4, the first review](04-review-1.md).
