# Quiz 2: weeks 3 and 4

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. How is a word stored in memory? (1 point)
   - a) high tryte first
   - b) low tryte first
   - c) in one tryte
   - d) as nine separate cells
2. What does `LD C, [X]+` do? (1 point)
   - a) loads a word from the address in `X`, then adds 2 to `X`
   - b) adds 2 to `X`, then loads
   - c) loads two words
   - d) loads one tryte
3. Which instruction loads one tryte (a character)? (1 point)
   - a) `LD`
   - b) `LDT`
   - c) `MOV`
   - d) `CALL`
4. Where does `CALL` put the return address? (1 point)
   - a) in register `A`
   - b) on the stack, at the new top
   - c) in `EPC`
   - d) in `FP`
5. A function `f(a, b, c)` is called. In which order does the caller push the arguments? (1 point)
   - a) `a`, `b`, `c`
   - b) `c`, `b`, `a`
   - c) any order
   - d) only `b`
6. Which registers must a function give back as it found them? (1 point)
   - a) `A` and `B`
   - b) `X`, `Y`, `FP`, `SP`
   - c) all of them
   - d) only `SP`
7. At the deepest point of `fact(4)` (see lab 4), how many words are on the stack? (1 point)
   - a) 4
   - b) 7
   - c) 8
   - d) 3
8. `LD A, [SP+2]` at the first instruction of a function reads (1 point)
   - a) the return address
   - b) the first argument
   - c) the second argument
   - d) the saved `FP`
