# Quiz 2: weeks 3 to 5

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. Level 2 of the checksum is faster than level 1 because... (1 point)
   - a) it does fewer of the same steps
   - b) the bits are kept so that a shift and an exclusive or are cheap
   - c) it uses a table
   - d) it uses the chip
2. The table of level 3 pays from about... (1 point)
   - a) 8 bytes
   - b) 307 bytes
   - c) 2,000 bytes
   - d) 55,085 bytes
3. Reading `3.14159` became faster because... (1 point)
   - a) it was written in assembly
   - b) the loops stopped walking over pieces that were not in use
   - c) a chip did it
   - d) the number was rounded
4. With `tern cc`, the loop with a hand-made pointer that counts down was... (1 point)
   - a) faster than the plain index loop
   - b) slower than the plain index loop
   - c) the same
   - d) wrong
5. "Loads first" was slower with `CC` than four in a round because... (1 point)
   - a) `CC` has too few registers left
   - b) `CC` uses `-O0`
   - c) loads are not allowed
   - d) the cache is off
6. On the TERN-1, which multiplication is a single shift? (1 point)
   - a) `i * 8`
   - b) `i * 9`
   - c) `i * 10`
   - d) `i * d` with `d` unknown
7. A system call for each character costs about... (1 point)
   - a) the same as `getc`
   - b) about 26 times as much as `getc`
   - c) half as much as `getc`
   - d) nothing
8. The chip adds in 2 cycles but the request from C takes 271. The rest is... (1 point)
   - a) the way: the call, the trap and the translating
   - b) waiting for the disk
   - c) a fault in the chip
   - d) the table
