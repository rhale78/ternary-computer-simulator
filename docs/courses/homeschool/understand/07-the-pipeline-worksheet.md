# Worksheet 7: The pipeline

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

Use the `SPEED` table of the unit (cycles for one round).

1. How many times faster is the *empty loop* with everything on (4.1) than with nothing (21.4)? Round to one place. ______

2. Which row gains most from forwarding? ______

3. In the row *an if, by chance*, why do the cycles stay higher than in *an if, always true* once prediction is on?

   ______

4. A machine does 5 stages. Without a pipeline it takes 5 steps for one instruction. How many steps for 10 instructions with a pipeline that starts one every step and never stalls? Without? ______

5. Draw the 5 stages for 3 instructions.

   *Room to draw: 6 cm*

## Check-up

6. What is a hazard? ______

7. What does a cache keep? ______

8. Is the pipeline a ternary invention? ______

## Answers

1. 21.4 ÷ 4.1 = 5.2: five times faster.
2. *A chain of sums*: from 17.2 down to 9.1, a drop of 8.1 cycles. The other rows drop by 1.1 to 3.0.
3. A guess is right only about half of the time when the outcome is by chance, and each wrong guess throws away the work done on the wrong path.
4. With a pipeline: 5 + 9 = 14 steps. Without: 50.
5. Three rows, each starting one step after the one before; each row has Fetch, Decode, Execute, Memory, Write back.
6. An instruction that needs a result which an earlier instruction has not yet finished.
7. What the program has used recently: instructions and data.
8. No. It works the same in binary machines.
