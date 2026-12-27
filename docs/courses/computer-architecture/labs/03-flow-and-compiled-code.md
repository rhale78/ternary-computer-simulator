# Lab 3: flow, the stack and compiled code

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK, and lesson 3. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** a three-way branch that you ran, a call that you followed, and a count of what the compiler does.

All files are in `docs/courses/computer-architecture/code/`.

## Part A. The three-way branch (15 minutes)

1. Run `three-way.asm` (A = 7, B = 12). What is D? ______
2. Change A and B to (12, 7) and then to (5, 5). D = ______ and ______
3. Write the same decision with two conditional jumps instead of `BR3` and run it. How many instructions does it run for A = 7, B = 12? ______ And with `BR3`? ______ How many cycles does each take? ______ and ______
4. Which is faster, and by how much? ______ Which has more instructions in the file? ______

## Part B. A call (15 minutes)

5. Run `call-ret.asm --trace`. What is SP before and after `CALL`? ______ and ______ What is stored at [998]? ______ Which instruction is at that address? ______
6. Run it without `--trace`. Copy the end line: ______ Where do 79 cycles come from? Name two causes. ______
7. Change `MUL A, A` to `ADD A, A` in the function and run again. Cycles: ______ By how many did the run get shorter? ______ Is this what you expect from "MUL takes 20 cycles in Execute"? ______

## Part C. What the compiler makes (30 minutes)

8. Compile `sum.c` to assembly: `tern cc sum.c -S`. How many instructions has the function `sum` (count the lines of code between `sum:` and `RET`, without the `.line` markers)? ______
9. Compile it again with `-O0`: `tern cc sum.c -O0 -S`. How many instructions has `sum` now? ______ What do the extra instructions do (look at `LD A, [FP-4]`)? ______
10. Build both and run (the `start.asm` calls `main` and stops):

```text
tern cc sum.c -S -o sum-opt.s
tern cc sum.c -O0 -S -o sum-O0.s
tern asm sum-opt.s start.asm -o sum-opt.exe
tern asm sum-O0.s start.asm -o sum-O0.exe
tern run --bare sum-opt.exe
tern run --bare sum-O0.exe
```

Fill in the table (A at the end should be 55).

| | Text trytes | Instructions | Cycles | CPI |
|---|---|---|---|---|
| optimised | | | | |
| -O0 | | | | |

11. By which factor does the optimiser reduce the instructions? ______ and the cycles? ______ Which factor of the iron law did it change? ______

## Part D. Write a function (15 minutes)

12. Write `absdiff` in assembly: A = |A − B|. Use `SUB` and `ABS`, or `CMP` and a jump. Test it for (3, 10) and (10, 3). Result in A: ______ and ______
13. How many instructions does your function run? ______ Is there a version with fewer? ______

## Hand in

Parts A to D and your `absdiff` program.
