# Quiz 3: weeks 6 and 7

**Kind:** Exam
**Level:** College and Advanced.
**Time:** 15 minutes
**Points:** 8

1. Rows against columns differ little on the TERN-1 mainly because... (1 point)
   - a) there is no cache
   - b) a cache line holds only three trytes
   - c) the table fits in the cache
   - d) the compiler swaps the loops
2. Adding the same row 90 times is cheaper because... (1 point)
   - a) the row stays in the data cache
   - b) the numbers are zero
   - c) the loop is shorter
   - d) the processor remembers the answer
3. Growing both caches to 2,187 trytes gave `CC`... (1 point)
   - a) 1.20 times the speed
   - b) 3 times the speed
   - c) nothing
   - d) a slower speed
4. One cycle is lost after a load when... (1 point)
   - a) the next instruction needs the loaded value
   - b) the address is even
   - c) the instruction is a store
   - d) always
5. Against `tern cc -O2`, the hand-written checksum loop was... (1 point)
   - a) twice as fast
   - b) slower
   - c) 3 % faster
   - d) wrong
6. Against `CC`, the hand-written loop was... (1 point)
   - a) about twice as fast as level 4
   - b) slower
   - c) the same
   - d) 246 times as fast
7. The new `atoi`... (1 point)
   - a) dropped all cases but decimal numbers
   - b) handles plain decimal numbers fast and gives the rest to the old code
   - c) is a chip
   - d) uses a table of all numbers
8. Why can the same program with the same code take a different time in another build of a larger program? (1 point)
   - a) it lies at another place in memory, and cache entries push each other out
   - b) the processor gets tired
   - c) C does not fix the answer
   - d) the clock is random
