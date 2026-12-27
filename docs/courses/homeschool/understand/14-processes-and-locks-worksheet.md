# Worksheet 14: Processes

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. A shared number holds 10. Two processes each add 1 and both read before either writes. What is the number afterwards? ______ What should it be? ______

2. In the run of the unit, two processes counted to 18,000 and 6,027 additions were lost. What did the shared number hold at the end?

   ______

3. Why did the lost count change from run to run?

   ______

4. Say in your own words how Peterson's lock works. (Two flags: "I want to go in" and "your turn".)

   ______

5. Why can an ordinary program not simply turn the interrupts off?

   ______

## Check-up

6. What is a process? ______

7. What starts a change from one process to another? ______

8. Is a race specific to ternary computers? ______

## Answers

1. 11; it should be 12.
2. 11,973 (18,000 − 6,027).
3. The clock interrupt comes at different moments. A loss occurs only when it comes between a read and the write.
4. Each process raises its flag ("I want in") and gives the turn to the other. It goes in only if the other does not want in, or if it is its own turn. So only one of them is inside at a time.
5. If any program could, one program could keep the processor and nothing else could run. The system keeps this right for itself.
6. A program that is running (or waiting), with its own memory.
7. An interrupt of the clock, or the process waiting for something.
8. No.
