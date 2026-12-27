# Lab 11: registers, counters and shift registers

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the simulator running, the .NET SDK, and lesson 11.
**You will have:** a counter and a shift register that you have driven by hand, and the output of the course program next to them.

## Part A. The counter (20 minutes)

1. Open the example **Counter through -, 0, +**. Press **Pause**, then **Start again** (the round arrow), then press **Cycle** again and again. Write the first six values the lamp shows, starting from the reset: ______
2. Open **3-trit counter**. Run until it shows 13. What is the next value? ______ After how many clock cycles from 0 does it return to 0? ______ (Work it out, then check by running.)
3. With the clock running, hold the **RESET** button down with the mouse for about a second. What does it show after that? ______ Does it go to 0 at once, or only at the clock? ______

## Part B. The shift register (15 minutes)

4. Open **Shift register**. Press **Pause**, then **Start again**. Feed `+`, `-`, `0`, `+`, then zeros: set the switch `IN`, then press **Cycle** once. The Lab draws the newest trit on the **left**. In the table write the newest on the **right**, as the program of part C does:

| Clock | IN | the four places |
|---|---|---|
| 1 | `+` | |
| 2 | `-` | |
| 3 | `0` | |
| 4 | `+` | |
| 5 | `0` | |
| 6 | `0` | |

5. After how many clocks has the first trit you fed in gone out at the other end? ______

## Part C. The program (20 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- registers
```

6. Compare your table of part B with the program's output for the shift register. Do they agree? ______
7. In the register part of the output, what is Q after `LOAD = -` and D = 9? ______ Why? ______
8. In the counter part, which number comes after 4? ______ What is the next one in decimal and in trits? ______

## Part D. Count and design (20 minutes)

9. An 18-trit register of DFFERZ cells has how many transistors? ______ How many are the gates in front of D, if each trit needs one MUX2? ______
10. A 2-trit counter has SUM and CONS in each place, but the last place needs no CONS, because no place takes its carry. Count its gates and its flip-flops. ______ What is its transistor count with DFFERZ cells (63), SUM (36) and CONS (16)? ______
11. Design on paper: a counter that counts **down**. Which gate would you change? ______ (Hint: the Lab exercise "A counter that steps backwards" asks for this. Try it in the **Exercises** tab if you have time.)

## Hand in

Parts A to D.
