# Quiz 3: the switches and hazards

**Kind:** Exam
**Level:** College.
**Time:** 15 minutes
**Points:** 8

Lessons 5 and 6. Closed book. A calculator is allowed. Tick one answer for each question. One point each.

1. In the ladder of `config-loop`, which step gave the largest gain? (1 point)
   - a) the instruction cache (−61 %)
   - b) forwarding
   - c) the predictor

2. Why did the pipeline alone give only −40 %? (1 point)
   - a) the pipeline has only three stages
   - b) each instruction fetch from the bus costs 3 cycles
   - c) the registers are slow

3. How long does a `MUL` stay in Execute? (1 point)
   - a) 1 cycle
   - b) 5 cycles
   - c) 20 cycles

4. Three dependent `ADD`s in a row cost, with forwarding on, (1 point)
   - a) one cycle more each
   - b) the same as three independent ones
   - c) three cycles more in all

5. A load followed directly by an instruction that uses its register costs (1 point)
   - a) no cycle with forwarding
   - b) one stall cycle, even with forwarding
   - c) three cycles

6. Moving one `NOP` between the load and its use saved how much in 1000 rounds? (1 point)
   - a) 999 cycles
   - b) 3,000 cycles
   - c) 1 cycle

7. The value of CFG with everything on except the predictor is (1 point)
   - a) 118
   - b) 94
   - c) 112

8. With the instruction cache off, forwarding was worth (1 point)
   - a) most of the time
   - b) exactly half
   - c) almost nothing in `config-loop`
