# Quiz 4: week 7, traps and interrupts

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. `IVEC` is 2187. Where is the slot for vector 5? (1 point)
   - a) 2187 + 5
   - b) 2187 + 45
   - c) 2187 - 45
   - d) 2187 + 5 × 729
2. Which vector is a hardware interrupt on line 0 (the timer)? (1 point)
   - a) 0
   - b) -1
   - c) -10
   - d) 33
3. What does `RETI` do? (1 point)
   - a) `PC = EPC` and the flags come back from `EFL`
   - b) it pops the return address from the stack
   - c) it enables interrupts and stays
   - d) it clears the pending lines
4. A handler for the timer does not write to `PENDING`. What happens? (1 point)
   - a) nothing
   - b) the same interrupt is taken again at once, and the main program does not get on
   - c) the timer stops
   - d) the processor traps
5. After a division by zero, `EPC` points at (1 point)
   - a) the next instruction
   - b) the `DIV` itself
   - c) the vector
   - d) the handler
6. After `INT 5`, `EPC` points at (1 point)
   - a) the `INT` itself
   - b) the instruction after the `INT`
   - c) vector 5
   - d) address 0
7. `HLT` with interrupts allowed (`I` = +1) (1 point)
   - a) ends the program
   - b) traps
   - c) sleeps until an interrupt comes, then goes on after the `HLT`
   - d) does nothing
8. Which is a rule of a good handler? (1 point)
   - a) save what you change
   - b) call the main program
   - c) take as long as you need
   - d) never return
