# Worksheet 17: The disk

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

1. A disk has 19,683 sectors of 729 trytes. Give 729 and 19,683 as powers of three. ______ How many trytes in all? ______

2. A file has 1,000 trytes. How many sectors does it occupy? ______ How many trytes are wasted? ______

3. `CHKDSK` showed 298 sectors for the system, 7,934 for files and 11,451 free. Check that they add up.

   ______

4. Say in two sentences why the processor does not move the sectors itself.

   ______

5. What does DMA stand for, and which chip of the board is called the block mover?

   ______

## Check-up

6. How many trytes has a sector? ______

7. What does the disk chip do when it has finished? ______

8. Which command checks the disk? ______

## Answers

1. 729 = 3⁶, 19,683 = 3⁹. 14,348,907 trytes (3¹⁵).
2. 2 sectors (1,458 trytes); 458 wasted.
3. 298 + 7,934 = 8,232; 8,232 + 11,451 = 19,683.
4. It would be busy for the whole time of a transfer, doing nothing else. The disk chip does the moving and calls the processor with an interrupt when it is done.
5. Direct memory access; U19.
6. 729.
7. It sends an interrupt (a pulse on a line to the interrupt controller).
8. `CHKDSK`.
