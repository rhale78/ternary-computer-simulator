# Final exam: compilers

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

You may use the book chapter on the compiler, the page "How the compiler works", and your lab sheets. No machine.

1. Name the five steps of Mini in order. For each, say what it takes and what it gives, in one line. (6 points)

   ______

2. Cut into tokens: `while (i <= 10) { s = s + t[i]; }`. How many tokens are there (without the end marker)? Which sign (not a name, not a number) has two characters? (6 points)

   ______

3. Draw the tree of `a - b * 2 + c` (indent the children). Which operator is done first, and which last? (8 points)

   ______

4. The grammar rule `sum = term { ("+" | "-") term }` becomes a function. Write its body in C (a sketch is enough, with the loop). What changes if the loop is replaced by a recursive call to `parse_sum` on the right? (8 points)

   ______

5. The check keeps a table of names with -1, 0 or n. Say what each value means. Which of these does the check find, and which only the running program? (8 points)
   - a) `b = 1;` with `b` not declared ______
   - b) `t[i]` with `i` = 7 and `var t[4]` ______
   - c) `t = 3;` with `var t[4]` ______
   - d) `x = 5 / y;` with `y` = 0 ______

6. Write the assembly for `a = (b + c) * d;` with the stack method (every left value pushed), for variables at `[v_a]` to `[v_d]`. Then with registers (`A`, `B`, `C`). Count the instructions in each. (8 points)

   ______

7. Explain what a spill is and when Mini's `-R` does it. What did the lab show about the cost? (6 points)

   ______

8. Write the code for `if (x < y) { A } else { B }` with the labels and the inverse jump. For `x == y`, which jump is used? (8 points)

   ______

9. The page on Tern C says that `branch` uses `BR3`. In the measurement, `pick_branch` was cheaper than `pick_if` for "equal" and "greater" and dearer for "less". Give a reason for each of the two statements. (8 points)

   ______

10. Name three optimisations of Mini's `-O` and, for each, say in one sentence why it does not change the answer. Which one is specific to a ternary machine? (8 points)

    ______

11. `x / 3` is proposed to become `SHR A, 1`. Give a value for which the answer is different, and say why. (6 points)

    ______

12. Bounds checks. (6 points)
    - a) Why does a bounds check need two tests in Mini? ______
    - b) What did it cost in the lab, and what does the page on Tern C say it costs in real programs? ______
    - c) Name one thing the check does **not** find. ______

13. Name two things the real compiler of Tern C does that Mini does not, and say how Tercet gets its code made. (8 points)

    ______

14. Binary comparison. Name one place in a compiler where the ternary machine helps, one where it costs, and one where it makes no difference. (6 points)

    ______
