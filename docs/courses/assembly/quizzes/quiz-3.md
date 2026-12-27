# Quiz 3: weeks 5 and 6

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. What is the cheapest way to multiply `A` by 27? (1 point)
   - a) `MUL A, 27`
   - b) `SHL A, 3`
   - c) `ADD A, A` 27 times
   - d) `DIV A, 27`
2. How do you measure the cycles of one instruction? (1 point)
   - a) read the counter `CYC` before and after, subtract, and take away the cost of the two reads
   - b) count the instructions in the trace
   - c) read `PC`
   - d) it cannot be measured
3. What does `ADC B, D` compute? (1 point)
   - a) `B + D`
   - b) `B + D + C` (the carry)
   - c) `B - D`
   - d) `B + D + S`
4. To add two numbers of two words, the low words are added with `ADD` and the high words with (1 point)
   - a) `ADD`
   - b) `ADC`
   - c) `SBB`
   - d) `DAA`
5. Under TernDOS a program makes a system call. The number goes into (1 point)
   - a) `A`
   - b) `B`
   - c) `SP`
   - d) a port
6. An ordinary program under TernDOS uses `DI`. What happens? (1 point)
   - a) it works
   - b) the program is stopped with the message "forbidden instruction"
   - c) the machine halts
   - d) interrupts are held off for the program
7. A system call returns -13. What is that? (1 point)
   - a) a result: the 13th file
   - b) `E_INVALID`, a bad argument
   - c) `E_NOTFOUND`
   - d) the time
8. `WRITE` needs three arguments in `B`, `C`, `D`. They are (1 point)
   - a) handle, address, length in trytes
   - b) address, length, handle
   - c) handle, length, address
   - d) length, handle, address
