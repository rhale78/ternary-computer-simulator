# Midterm exam: computer architecture

**Kind:** Exam
**Level:** College.
**Time:** 90 minutes
**Points:** 50

Lessons 1 to 7. Closed book. A calculator is allowed. A sheet with the tables of lessons 2 and 5 (the instruction forms, the registers, the operation numbers of ADD = 6, AND = 14, OR = 15, and the values of the CFG switches) is handed out. Show the way to your answer: points are given for it.

1. The iron law. A program runs 3,000,000 instructions at a CPI of 1.4 on a 5 MHz clock. (6 points)

   (a) How long does it take? ______ (2 points)

   (b) A new design has a CPI of 1.6 and a 6 MHz clock; the program has the same instructions. How long does it take, and is it faster? ______ (2 points)

   (c) Which factors of the iron law changed in (b), and which did not? ______ (2 points)

2. Amdahl. 25 % of the time of a program is spent in multiplications. (4 points)

   (a) A new multiplier is 4 times as fast. What is the speed-up of the whole program? ______ (3 points)

   (b) What is the largest speed-up that any multiplier could give? ______ (1 point)

3. The instruction format. Registers: −4 SP, −3 FP, −2 Y, −1 X, 0 A, 1 B, 2 C, 3 D, 4 E. First tryte = form × 6561 + op × 81 + rd × 9 + rs. (6 points)

   (a) The first tryte of an instruction is 1127. Give the form (R, I or L), the operation, the two registers and the length in trytes. ______ (3 points)

   (b) How many trytes do `SUB A, B`, `ADD A, B, 100` and `MOV A, 1000000` take? ______ (3 points)

4. One at a time and overlapped. A program of 25 instructions took 169 cycles with CFG 0, 107 with CFG 1 and 53 with CFG 121. (8 points)

   (a) Compute the CPI of each. ______ (3 points)

   (b) By what factor is CFG 121 faster than CFG 0? ______ (2 points)

   (c) A student expected a factor of 5 because the pipeline has five stages. Give two reasons from the course why it is less. ______ (3 points)

5. Hazards. This loop runs 100 rounds. Forwarding, the predictor and the caches are on and hold everything. A load followed directly by a use of its register costs one cycle, a taken loop jump one empty slot, a `MUL` occupies Execute for 20 cycles instead of 1. (8 points)

   ```text
   loop:  ADD  A, B
          MUL  B, A
          LD   D, [X]
          ADD  E, D
          DJNZ C, loop
   ```

   (a) Find the load-use pair. ______ (2 points)

   (b) The `ADD A, B` and the `MUL B, A` use each other's results. Does that cost cycles? Why? ______ (2 points)

   (c) How many cycles does one round take, and how many do 100 rounds take (ignore the start)? ______ (4 points)

6. The predictor. A backward jump has the outcomes taken, taken, not taken, taken, not taken, not taken, taken. The counter starts at 0 and moves to the sign of (old + outcome), with taken = +1 and not taken = −1. It guesses taken when it is + or 0 and not taken when it is −. (6 points)

   (a) Write the counter after each outcome. ______ (3 points)

   (b) How many guesses were wrong? ______ (2 points)

   (c) Would this predictor do well on a jump that alternates taken, not taken, taken, not taken? Why? ______ (1 point)

7. The cost of jumps. A relative jump that is guessed taken, and is taken, costs 1 empty slot. A taken jump that is not guessed taken costs 2. A jump that is not taken and not guessed taken costs nothing. The caches hold everything, and nothing else stalls. (8 points)

   (a) A loop has 3 instructions of work and a `DJNZ`. How many cycles does one round take with the predictor, and how many without? ______ (2 points)

   (b) The work is written twice before one `DJNZ`, and the loop runs half as many rounds. How many cycles does it take now for each piece of work, with the predictor? ______ (3 points)

   (c) What does (b) cost? ______ (1 point)

   (d) `RET` is never guessed. Why can Decode not do it? And can a wrong guess ever make the result of a program wrong? ______ (2 points)

8. A design question. A program takes 10,000 cycles with all switches on. With one switch off: no forwarding 11,500; no predictor 10,300; no instruction cache 25,000; no data cache 13,000. (4 points)

   (a) Rank the switches by worth. ______ (2 points)

   (b) Which would you look at first to speed this program up, and why? ______ (1 point)

   (c) Name one thing that you do not know from these five numbers. ______ (1 point)
