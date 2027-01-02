# Final exam: computer architecture

**Kind:** Exam
**Level:** College.
**Time:** 120 minutes
**Points:** 100

Lessons 1 to 14. Closed book. A calculator is allowed. A sheet with the tables of lessons 2, 5, 10 and 12 (instruction forms, registers, switches, port numbers, the guard) is handed out. Show the way to your answer: points are given for it.

1. Performance. (8 points)

   (a) A program runs 12,000,000 instructions at a CPI of 1.25 on a 5 MHz clock. How long does it take? ______ (2 points)

   (b) A change cuts the instructions by 20 % and raises the CPI from 1.25 to 1.5. Is the program faster, and by how much? ______ (3 points)

   (c) 20 % of the time goes to loads. A cache makes the loads 3 times faster. What is the speed-up of the whole program? ______ (3 points)

2. The instruction set. Registers: −4 SP, −3 FP, −2 Y, −1 X, 0 A, 1 B, 2 C, 3 D, 4 E. First tryte = form × 6561 + op × 81 + rd × 9 + rs; ADD = 6, AND = 14, OR = 15. (10 points)

   (a) The first tryte of an instruction is −5345. Give the form, operation, registers and the instruction as it is written. ______ (5 points)

   (b) Write the two instructions that compare A with B and then branch to `less` if A < B and to `greater` if A > B, with one branch instruction. ______ (2 points)

   (c) Why has the T18 no overflow flag? ______ (3 points)

3. The switches. A program has 6,505 instructions. With all switches on it takes 8,533 cycles; without forwarding 14,527; without the predictor 9,531; without the instruction cache 24,020; without the data cache 8,533. (10 points)

   (a) Compute the CPI with all switches on and without the instruction cache. ______ (2 points)

   (b) Rank the worth of the four switches. ______ (3 points)

   (c) The data cache has a worth of 0. Give a possible reason that you can test. ______ (2 points)

   (d) Forwarding is worth more than the predictor, although the program has a jump. What does that tell you about the code? ______ (3 points)

4. Hazards. This loop runs 500 rounds with forwarding and the predictor on and the caches full. A load followed directly by a use costs 1 cycle, a taken loop jump 1 empty slot. (10 points)

   ```text
   loop:  LD   B, [X]
          ADD  A, B
          LD   C, [Y]
          ADD  D, C
          DJNZ E, loop
   ```

   (a) How many stalls does one round have, and why? ______ (2 points)

   (b) How many cycles do 500 rounds take? ______ (3 points)

   (c) Reorder the five instructions so that there are no stalls (the work stays the same). Write the loop. ______ (3 points)

   (d) How many cycles do 500 rounds of your loop take? ______ (2 points)

5. Prediction. A backward jump has the outcomes taken, taken, taken, not taken, taken, taken, not taken, not taken, taken. The counter starts at 0 and moves to the sign of (old + outcome); it guesses taken when it is + or 0, not taken when it is −. A right guess of a taken jump costs 1 empty slot, a right guess of not taken 0, a wrong guess 2. (8 points)

   (a) Write the counter after each outcome. ______ (4 points)

   (b) How many guesses are wrong? ______ (2 points)

   (c) How many empty slots in all? ______ (2 points)

6. Caches. The data cache holds 729 trytes, direct mapped; the place of an address is the address modulo 729; a miss fills three trytes from the missed address. (12 points)

   (a) Do the addresses 2,100 and 3,558 fight for the same place? ______ (2 points)

   (b) Two arrays of 300 trytes each are read together, round after round. The first starts at 1,000. Give a start address of the second, between 2,000 and 3,000, that does not conflict, and one that does. ______ (4 points)

   (c) A tryte array of 3,000 trytes is read once, tryte by tryte, in order. How many misses? ______ (2 points)

   (d) A loop of 10 instructions runs 1,000 rounds. A fetch from the bus costs 3 cycles, a hit 1. About how many cycles does the instruction cache save? ______ (4 points)

7. The bus and the block mover. The mover needs 45 cycles to set up and 1.3 cycles per tryte; a loop of `STT` and `DJNZ` needs 4 cycles per tryte and no set-up. (10 points)

   (a) From which number of trytes is the mover faster? ______ (3 points)

   (b) Register 2 of the disk (device 6) is which port? ______ (2 points)

   (c) A bus transaction takes 1 + W cycles. A program fetches 4,000 instructions from memory (no cache) at W = 1. How many cycles of bus time is that? ______ (2 points)

   (d) The processor works in a loop while the mover fills memory. What did we measure with the caches on, and what without them? What does that say about "DMA is free"? ______ (3 points)

8. Interrupts. (10 points)

   (a) IVEC = 5,832. Where is the slot of the keyboard interrupt (line 1, vector −10 − 1)? ______ (3 points)

   (b) A divide-by-zero handler should let the program go on after the `DIV`. What must it do before `RETI`, and what happens if it forgets? ______ (3 points)

   (c) A timer interrupts every 500 cycles. The handler takes 30 cycles and the entry and exit cost 7. What share of the time does the processor spend on the timer? ______ (2 points)

   (d) Give one reason to prefer polling to an interrupt on this board. ______ (2 points)

9. Protection and virtual memory. (10 points)

   (a) Which page contains the address 50,000, and which value does `MTS CAUSE` take to grant it with read and write? ______ (3 points)

   (b) Pages 10, 19, 28 and 31 are all in use. Which of them share a set of the guard? ______ (2 points)

   (c) A program in mode + loads from four pages of one set, round after round. What happens, and how many entries does a set have? ______ (3 points)

   (d) Name two things that an ordinary program cannot do, and the trap that stops it. ______ (2 points)

10. Floats and counters. (6 points)

    (a) A float has M = 1,000,000 and e = 13. What is its value? (value = M × 3^(e − 13)) ______ (2 points)

    (b) Is one half exact in this format? Why? ______ (2 points)

    (c) Two measurements of the same 100 `MUL`s gave 2,204 and 2,215 cycles. Which is by `MFS CYC` and which by the counter chip, and why do they differ? ______ (2 points)

11. Security and comparison. (6 points)

    (a) An ordinary program loads from page 41, which has no entry. What does the handler read from CAUSE? ______ (3 points)

    (b) Describe the hole of the guard that was found and closed, and one repair. ______ (3 points)
