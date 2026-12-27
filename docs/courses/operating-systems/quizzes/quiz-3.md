# Quiz 3: weeks 7 and 8

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

1. Why are additions lost when two threads do `counter++` without a lock? (1 point)
   - a) the timer can strike between the load and the store
   - b) addition is not exact
   - c) the counter is too small
   - d) threads cannot read memory
2. What does `SWP` do? (1 point)
   - a) swaps two registers
   - b) puts a register into a word and gives back the old word, in one step
   - c) switches to the other thread
   - d) swaps the sign of a word
3. Why is `while (door != 0) {}  door = 1;` not a lock? (1 point)
   - a) it is too slow
   - b) the timer can strike between the test and the store, so two threads can both go in
   - c) `door` must be a float
   - d) it is a lock
4. A spin lock compared with a mutex: (1 point)
   - a) waiting costs processor time; a mutex waits asleep
   - b) a spin lock never wastes time
   - c) a mutex needs two processors
   - d) they are the same
5. What rule keeps the five philosophers from a deadlock in `PHILO SAFE`? (1 point)
   - a) each takes the fork with the lower number first
   - b) nobody eats
   - c) they take turns by the clock
   - d) each takes both forks at once
6. Which order of writes keeps the disk in a good state? (1 point)
   - a) directories, content, FAT
   - b) FAT, content, directories, then freed chains
   - c) freed chains first
   - d) any order, the disk is fast
7. A program replaces a file and the power fails. The file afterwards is... (1 point)
   - a) half old, half new
   - b) the old content or the new content
   - c) empty
   - d) always the new content
8. The power went 0.3 seconds after `echo hello > LOST.TXT` had ended. Why was the file not on the disk? (1 point)
   - a) the file system does not write
   - b) the directory sector was still in the cache and `SYSTEM` had not written it
   - c) the command failed
   - d) the disk was full
