# Midterm exam: digital logic

**Kind:** Exam
**Level:** College.
**Time:** 90 minutes
**Points:** 50

Closed book. A table of the gates is handed out. A calculator is allowed. Write `T` for the trit −1. In tables, `-`, `0` and `+` are the three levels. Show the way to your answer: points are given for it.

1. Numbers. (4 points)

   (a) Write 58 in balanced ternary. ______

   (b) Write −58 in balanced ternary. ______

   (c) Write −100 as an 8-bit two's complement number. ______

   (d) How many trits are needed to reach every whole number from −1,000 to 1,000? ______

2. Noise margins. The supply of a design gives a window from −5 V to +5 V. (4 points)

   (a) What is the noise margin of a design with two levels, of one with three levels and of one with five levels, all evenly spread in the window? ______

   (b) Why does a smaller margin mean that a design must be quieter? One sentence. ______

3. Evaluate. (3 points)

   (a) `MAX(MIN(+, 0), STI(-))` ______

   (b) `MIN(SUM(+, +), CONS(+, +))` ______

   (c) `ANY(+, -)` ______

4. De Morgan with three values. Fill in the table and decide whether `STI(MAX(A, B)) = MIN(STI(A), STI(B))` holds. (5 points)

   | A | B | MAX(A, B) | STI(MAX(A, B)) | STI(A) | STI(B) | MIN(STI(A), STI(B)) |
   |---|---|---|---|---|---|---|
   | `-` | `-` | | | | | |
   | `-` | `0` | | | | | |
   | `-` | `+` | | | | | |
   | `0` | `-` | | | | | |
   | `0` | `0` | | | | | |
   | `0` | `+` | | | | | |
   | `+` | `-` | | | | | |
   | `+` | `0` | | | | | |
   | `+` | `+` | | | | | |

   Does the law hold? ______

5. A Karnaugh map. `F(A, B, C)` is 1 for the numbers 1, 3, 5, 6 and 7 (with A as the highest bit) and 0 otherwise. (6 points)

   (a) Fill in the map.

   | A \ BC | 00 | 01 | 11 | 10 |
   |---|---|---|---|---|
   | **0** | | | | |
   | **1** | | | | |

   (b) Draw the groups and write the smallest formula for `F`. ______

   (c) How many AND2 and OR2 gates does your formula need? ______

6. NAND only. Build the OR function of two inputs from NAND2 gates alone. (3 points)

   (a) Write the formula. ______

   (b) How many gates and how many transistors does it have? ______

   (c) Is that more or fewer than the OR2 cell (6 transistors)? ______

7. The inside of a gate. NOR2 has four transistors. (4 points)

   (a) How are the two transistors of the pull-up network connected, in series or in parallel? ______

   (b) And the two of the pull-down network? ______

   (c) For `A = +` and `B = -`, which network conducts, and what is the output? ______

8. Adders. A ternary full adder is two SUM, two CONS and one ANY. A binary full adder is two XOR2, two AND2 and one OR2. (SUM 36, CONS 16, ANY 24, XOR2 12, AND2 6, OR2 6 transistors.) (3 points)

   (a) How many transistors does each have? ______

   (b) A trit holds 1.585 bits. How many transistors does the ternary adder need for each bit of information, and how many times as many as the binary adder? ______

9. Selectors. A MUX2 has 6 transistors and a MUX3 has 16. (4 points)

   (a) How many MUX2 and how many transistors does a binary 16-way selector need? ______

   (b) How many MUX3 and how many transistors does a ternary 27-way selector need? ______

   (c) Which needs more transistors for each input? ______

10. The half adder. (4 points)

    (a) For A = `+` and B = `+`: what do SUM and CONS give, and is `3 · carry + sum` equal to A + B? ______

    (b) Which gates make the binary half adder, and how many transistors does it have? ______

11. Comparing two numbers of two trits. A = `- +` and B = `- 0` (the left trit counts three times as much). (4 points)

    (a) Compute `LEAD(sign(A1 − B1), sign(A0 − B0))`. ______

    (b) Say what it tells you, and check it with the numbers. ______

    (c) Why does the high trit decide, when it is different? ______

12. Think. A friend says: "Ternary logic is simply better, because a trit holds more than a bit." Answer in about ten lines, with numbers from this course: name at least two points that support your friend and at least two that speak against. (6 points)

    ______

    ______

    ______
