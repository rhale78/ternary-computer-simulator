# Quiz 2: weeks 4 to 6

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. `b = a + 1;` where `b` was never declared. Which step finds it? (1 point)
   - a) the scanner
   - b) the parser
   - c) the checks
   - d) it is found only at run time
2. The table `size_of` holds -1 for a name. It means... (1 point)
   - a) an array of one element
   - b) not declared
   - c) a single number
   - d) an error in the table
3. Tern C reports all the mistakes it finds; Mini reports... (1 point)
   - a) all of them too
   - b) only the first
   - c) only the last
   - d) none
4. In the stack method, `left + right` is made by... (1 point)
   - a) left in `A`, push, right in `A`, move to `X`, pop to `A`, add
   - b) left in `A`, right in `B`, add
   - c) both on the stack, then `ADD`
   - d) `ADD` with two memory places
5. After the code of any part in the stack method, the stack is... (1 point)
   - a) one word deeper
   - b) as it was before
   - c) empty
   - d) full
6. What is a spill? (1 point)
   - a) a value that goes to the stack because there is no free register
   - b) a wrong answer
   - c) an overflow of a number
   - d) a lost variable
7. Registers saved about 30 % over the stack method in `bench.mini`. Why not more? (1 point)
   - a) variables still live in memory and are loaded and stored at every use
   - b) registers are slow
   - c) the program is too short
   - d) the stack is faster
8. With local variables, the real compiler's loop of `bench` has... (1 point)
   - a) no load or store of `i` and `s`
   - b) a load of `i` in every instruction
   - c) a call to `printf`
   - d) a copy of `i` on the stack
