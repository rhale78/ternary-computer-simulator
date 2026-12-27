# Final exam: digital logic

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

Closed book. A table of the gates and their transistor counts is handed out. A calculator is allowed. Write `T` for the trit −1. In tables, `-`, `0` and `+` are the three levels. Show the way to your answer: points are given for it.

1. Numbers and margins. (8 points)

   (a) Write 100 in balanced ternary. ______

   (b) Write −100 in balanced ternary. ______

   (c) How many trits do you need to reach every whole number from −1,000 to 1,000? ______

   (d) In a window from −5 V to +5 V, what is the noise margin of a design with two levels and of one with three levels? ______

   (e) Why does a design with a smaller margin have to be quieter? One sentence. ______

2. Evaluate. (6 points)

   (a) `MAX(MIN(+, 0), STI(-))` ______

   (b) `CONS(+, -)` ______

   (c) `SUM(-, -)` ______

   (d) `ANY(-, 0)` ______

   (e) `LEAD(0, -)` ______

   (f) `NTI(0)` ______

3. A Karnaugh map. `F(A, B, C, D)` is 1 for the numbers 0, 2, 5, 7, 8, 10, 13 and 15 (A is the highest bit, D the lowest), and 0 otherwise. (10 points)

   (a) Fill in the map. (4 points)

   | AB \ CD | 00 | 01 | 11 | 10 |
   |---|---|---|---|---|
   | **00** | | | | |
   | **01** | | | | |
   | **11** | | | | |
   | **10** | | | | |

   (b) Draw the groups and write the smallest formula for `F`. Name the single gate that does the same job. (4 points) ______

   (c) Compare the transistors of the single gate (use the table) with an AND-OR circuit of the formula you found in the first part of (b), with INV, AND2 and OR2. (2 points) ______

4. Transistors. (8 points)

   (a) NAND2 has four transistors. Are the two pull-up transistors in series or in parallel, and the two pull-down transistors? (2 points) ______

   (b) Build XOR from NAND2 gates alone. How many gates and transistors, and is that more or fewer than the XOR2 cell (12)? (2 points) ______

   (c) MIN has 16 transistors. How many times as many as NAND2, and as AND2 (6)? (2 points) ______

   (d) Why must a binary wire of this machine never rest at `0`? One sentence about the transistors of the inverter. (2 points) ______

5. Adders. (12 points)

   (a) How many transistors has a ternary full adder (two SUM, two CONS, one ANY) and how many a binary one (two XOR2, two AND2, one OR2)? SUM 36, CONS 16, ANY 24, XOR2 12, AND2 6, OR2 6. (2 points) ______

   (b) A trit holds 1.585 bits. How many times as many transistors does the ternary stage need for the same information? (2 points) ______

   (c) Compute 7 − 5 in balanced ternary by flipping and adding: A = `1T1`, B = `1TT`. Show the trits of the carry. (3 points) ______

   (d) A ripple adder of 18 trits is slower than a binary one of 29 bits (the same range). Give the reason, with the two gates of each stage that the carry passes. (3 points) ______

   (e) How many copies of a block does a ternary carry-select adder compute, and how many a binary one? (2 points) ______

6. Memory. (10 points)

   (a) An SR latch of two NOR2 gates has `S = +`, `R = -`. What are Q and NQ? Then S and R both go to `-`. What are they now? (3 points) ______

   (b) Which input is not allowed, and why? (2 points) ______

   (c) What is a flip-flop made of, and why are the two parts never open together? (2 points) ______

   (d) How many transistors have the flip-flops of an 18-trit register, if each is a DFFERZ of 63? (1 point) ______

   (e) In which phase of the clock −, 0, +, 0 does Q change? (2 points) ______

7. A state machine. A circuit counts button presses modulo 3: it has three states (0, 1, 2). The state goes up by one when the button is pressed, and stays when it is not. (12 points)

   (a) Draw the table of the next state: present state and button against next state. (3 points) ______

   (b) How many flip-flops does it need with the state coded in a trit, and how many in bits? (2 points) ______

   (c) Code the states as `-`, `0`, `+`. Which gate adds one to the state with wrap-around, and how many transistors do that gate, the selector that keeps the state when the button is not pressed (MUX2) and the flip-flop (DFF, 48) have together? (3 points) ______

   (d) Is this a Moore or a Mealy machine if the lamp shows the state? Why? (2 points) ______

   (e) Name two things you test. (2 points) ______

8. Timing. (10 points)

   (a) A path has clock-to-Q 2.5 ns, 30 ns of logic and setup 2.5 ns. What is the shortest clock period and the highest clock rate? (3 points) ______

   (b) One flip-flop drives 256 gates. Inserting a layer of 16 buffers made the path five times faster in the course, although it added a cell. Why? (2 points) ______

   (c) Which can you cure by slowing the clock, a setup problem or a hold problem, and why? (3 points) ______

   (d) The simulator says the adder meets 11 MHz. Why is that not a promise about a chip? (2 points) ______

9. Describing circuits. (6 points)

   (a) How does the Verilog export write the trit `+`? (1 point) ______

   (b) What does the line `T3_SUM half_sum (.A(A), .B(B), .Y(half_sum_w));` say? (2 points) ______

   (c) In which language are circuits written in this course? (1 point) ______

   (d) What does the agreement of the exported processor with the simulator show, and what does it not show? (2 points) ______

10. Selectors and decoders. (10 points)

    (a) How many MUX3 and how many transistors does a 27-way ternary selector need (MUX3: 16)? (3 points) ______

    (b) How many MUX2 and how many transistors does a 32-way binary selector need (MUX2: 6)? And per input, for both? (3 points) ______

    (c) How many transistors has the decoder of one trit into three lines (NTI 2, ISZ 6, ISP 4)? (2 points) ______

    (d) In one sentence: why is "per input" fairer than the total here? (2 points) ______

11. Think. A friend says: "A processor of ternary logic would be better than a binary one, because a trit holds more than a bit." Use at least four numbers from this course in your answer, and say where your friend is right and where not. About fifteen lines. (8 points)

    ______

    ______

    ______
