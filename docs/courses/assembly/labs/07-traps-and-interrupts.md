# Lab 7: your own handlers

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** lesson 7, and `traps.asm`, `cause.asm`, `ticks.asm` and `counter.asm` from `docs/courses/assembly/code/`. All programs run bare.
**You will have:** handlers that you wrote for a trap and for the timer, and the result of the mistake that every beginner makes once.

## Part A. Traps (30 minutes)

1. Run `traps.asm` with `--trace`. At which address does the handler for `INT 5` begin? ______ How does that follow from `VECTORS` and the vector number? ______

2. In `cause.asm`, where in the table is vector -2? (Which address?) ______ And vector -1? ______

3. Remove the `ADD D, 1` from the handler of `cause.asm`. What happens, and why? (Run it with `--seconds 1`.) ______

4. Write `three.asm`: install a handler for `INT 7` that adds 100 to `C`. Call `INT 7` three times. `C` must be 300 at the end. Your program:

   ```text
   ______
   ______
   ______
   ______
   ______
   ```

5. Add a `MOV` to `three.asm` so that the main program also changes `C` between two calls (`MOV C, 5` before the second `INT 7`). What is `C` at the end? ______ What does this say about a handler that changes a register? ______

## Part B. The timer (35 minutes)

6. Run `ticks.asm`. How many instructions and cycles? ______ ______

7. Change `PERIOD` to 2000. How many cycles now? ______ Explain the difference. ______

8. Remove the line `OUT PENDING, A` from the handler. Run with `--seconds 1`. What happens? ______ Why? ______

9. Change the program so that the wait ends after ten ticks and `C` shows 10. What do you change? ______

10. Write `blink.asm` on the basis of `os/bare/BLINK.ASM`: pin 0 changes every 20,000 cycles. Use `--seconds 0.05` and `--trace` to see `OUT` happen. How many times does the handler run in 50 ms? ______ (5 MHz × 0.05 s = 250,000 cycles.)

## Part C. A counter on the screen (15 minutes)

11. Run `counter.asm` for one second of machine time (`--seconds 1`). What number is on the screen? ______ Why is it not exactly 100? ______

12. Change `PERIOD` to 5000. What number now after a second? ______ What would be the limit of how fast a tick can be? (Think of what a handler needs: how many cycles does it take?) ______

## Part D. Think (10 minutes)

13. A system call (`INT 33`) and a timer interrupt both use a vector. What is different for the program that was running? ______

## Hand in

The filled sheet, `three.asm`, and the answer to 12 explained in your own words.
