# Final exam: making programs fast

**Kind:** Exam
**Level:** College and Advanced.
**Time:** 120 minutes
**Points:** 100

You may use your lab sheets and the pages of the course. No machine.

1. Name three things that can make a measured time wrong or misleading, and for each one thing you can do about it. (9 points)

   ______

2. A part of a program takes the share `p` of its time and becomes `s` times as fast. Write Amdahl's formula. Work it out for `p` = 0.8 and `s` = 4, and say the largest speed-up possible for this `p`. (10 points)

   ______

3. A program searches a list of 500 names 100 times. It does this one after the other. Name two better methods, say what each must do before the first search, and say when you would keep the simple one. (8 points)

   ______

4. What is the difference between changing the **method** and changing the **form of the data**? Give one example of each from the six levels of the checksum. (8 points)

   ______

5. A table costs 55,085 cycles to make. Without it a byte costs 210.5 cycles, with it 31.2. From how many bytes on does the table pay? Show the calculation. (8 points)

   ______

6. Name three things `tern cc -O2` does that the ordinary level does not. Why can writing small functions into their callers make a program slower? (8 points)

   ______

7. A colleague replaces `numbers[i]` by a hand-made pointer loop "because it is faster". What do you answer? (6 points)

   ______

8. A program writes a report to a file with one system call for each character. It takes too long. Explain why, and describe the fix. (8 points)

   ______

9. The chip takes 2 cycles to add and the request from C takes 271. Explain, and give the rule for when a helper is worth using. (8 points)

   ______

10. On this machine rows and columns of a 90 by 90 table cost 7.5 and 8.2 cycles for each number. On a PC the difference is often much larger. Explain both. (8 points)

    ______

11. A hand-written loop takes 28.3 cycles for each byte. The C version takes 29.2 with `tern cc`, 27.2 with `tern cc -O2` and 58.2 with `CC`. Was it worth writing? Argue. (8 points)

    ______

12. Somebody proposes a new circuit on the board for a job that one command uses. Give five questions that you ask before you agree. (6 points)

    ______

13. Describe one idea from the course that did not get built, although it had a gain, and say why. (5 points)

    ______
