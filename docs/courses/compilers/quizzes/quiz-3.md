# Quiz 3: weeks 7 and 8

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. For `if (a < b) {...}` the jump after `CMP A, B` is taken when... (1 point)
   - a) the condition is true (`JLT`)
   - b) the condition is false (`JGE`)
   - c) `A` is 0
   - d) never
2. `while (n)` makes `CMP A, 0` and a jump. The loop goes on while... (1 point)
   - a) `n` is positive
   - b) `n` is not zero
   - c) `n` is zero
   - d) `n` is negative
3. `BR3` can... (1 point)
   - a) jump to one of three places after one `CMP`
   - b) add three numbers
   - c) compare three registers
   - d) call three functions
4. In the measurement, `pick_branch` against `pick_if` was... (1 point)
   - a) always cheaper
   - b) cheaper for "equal" and "greater", dearer for "less"
   - c) always dearer
   - d) the same everywhere
5. `-O` of Mini changes `2 + 3 * 4` to... (1 point)
   - a) `MOV A, 14`
   - b) three instructions
   - c) a call to `MUL`
   - d) nothing
6. Why is `x * 9` as `SHL A, 2` good, and `x / 3` as `SHR A, 1` wrong? (1 point)
   - a) a shift left is an exact multiplication; a shift right rounds, a division truncates
   - b) shifts are only for powers of 2
   - c) `SHR` is a slow instruction
   - d) both are good
7. Which optimisation was worth most in `bench.mini`? (1 point)
   - a) constant folding
   - b) `SHL` for `* 3` and `* 9`
   - c) a number in the instruction
   - d) none of them
8. An optimisation must... (1 point)
   - a) never change the answer of the program
   - b) always make the code smaller
   - c) use all the registers
   - d) work only for the example
