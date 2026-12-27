# Quiz 4: weeks 9 and 10

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. `t[4] = 1;` with `var t[4];` and a variable index that is 4 at run time. Without `-B` the program... (1 point)
   - a) stops with a message
   - b) goes on and writes past the array
   - c) does not compile
   - d) restarts the machine
2. A bounds check on an index in Mini uses... (1 point)
   - a) two compares and two jumps
   - b) one `BR3`
   - c) a trap by the processor
   - d) a table lookup
3. Why are two tests needed for an index? (1 point)
   - a) there is no unsigned number, so "below 0" and "not below the size" are tested separately
   - b) a word is two trytes
   - c) arrays begin at 1
   - d) the stack is small
4. A division by zero in Mini is found by... (1 point)
   - a) the processor, at run time (trap -2)
   - b) the scanner
   - c) the parser
   - d) a check in every program
5. What does `fc r1.txt r2.txt` tell you in a compiler test? (1 point)
   - a) whether the two programs gave the same output
   - b) how fast they ran
   - c) how large they are
   - d) whether the compiler has a bug in the scanner
6. Tercet is compiled to... (1 point)
   - a) C, which Tern C compiles
   - b) assembly directly
   - c) BASIC
   - d) the instructions of a binary machine
7. Which is in the real compiler of Tern C and not in Mini? (1 point)
   - a) a linear form with virtual registers
   - b) a scanner
   - c) a parser
   - d) assembly output
8. Which is a good test of the optimiser? (1 point)
   - a) the same program with and without `-O` must give the same output
   - b) `-O` must always be faster
   - c) no test is needed if the code is short
   - d) the output of `-O` must be longer
