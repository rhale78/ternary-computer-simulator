# Quiz 5: bus, DMA and interrupts

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

Lessons 10 and 11. Closed book. A calculator is allowed. Tick one answer for each question. One point each.

1. A bus transaction at W wait states takes (1 point)
   - a) W cycles
   - b) 1 + W cycles
   - c) 2 W cycles

2. A port is never cached because (1 point)
   - a) a read can change the device
   - b) ports are too slow
   - c) the cache has no room

3. Register 2 of device 6 (the disk) is port (1 point)
   - a) 12
   - b) 62
   - c) 56

4. Filling 1,000 trytes took 4,021 cycles with a loop and 1,387 with the block mover. The mover was about (1 point)
   - a) 2.9 times as fast
   - b) 10 times as fast
   - c) the same speed

5. While the block mover works, a loop that lies in the instruction cache and touches no memory advances on this board (1 point)
   - a) at full speed
   - b) at about a quarter of its speed
   - c) not at all

6. With IVEC = 2916, the slot of `INT 7` is (1 point)
   - a) 2,923
   - b) 3,150
   - c) 2,979

7. A divide-by-zero handler ends with `RETI` without changing EPC. The program (1 point)
   - a) traps again at the same `DIV`, forever
   - b) continues with the next instruction
   - c) stops with an error message

8. The vector of the timer interrupt (line 0) is (1 point)
   - a) 0
   - b) −10
   - c) −1
