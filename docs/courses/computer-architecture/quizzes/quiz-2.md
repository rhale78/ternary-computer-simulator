# Quiz 2: control flow, compiled code and the datapath

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

Lessons 3 and 4. Closed book. A calculator is allowed. Tick one answer for each question. One point each.

1. What does `CALL` push on the stack? (1 point)
   - a) the address of the call itself
   - b) the address of the next instruction
   - c) the flags only

2. `BR3 a, b` jumps on the value of (1 point)
   - a) the carry C
   - b) a register chosen by the instruction
   - c) S: − to the first label, + to the second, 0 falls through

3. `sum(10)` compiled with the default optimisation ran 57 instructions, with `-O0` 145. The optimiser changed mostly the (1 point)
   - a) cycles per instruction
   - b) instruction count
   - c) clock period

4. The control table of the T18 (1 point)
   - a) stores the last instruction
   - b) counts cycles
   - c) has no memory: it turns the instruction into signals

5. Which stage of the T18 has the most gates? (1 point)
   - a) Execute
   - b) Fetch
   - c) Decode

6. A pipeline raises (1 point)
   - a) the number of instructions finished per second
   - b) the speed of one instruction from start to end
   - c) the number of registers

7. Five stages of 30, 50, 80, 40 and 30 ns. The clock of a pipeline is (1 point)
   - a) 230 ns
   - b) 80 ns
   - c) 46 ns

8. `sum10` with no overlap, with a pipeline and with all switches took 169, 107 and 53 cycles (25 instructions). The CPI of the last is (1 point)
   - a) 6.8
   - b) 4.3
   - c) 2.1
