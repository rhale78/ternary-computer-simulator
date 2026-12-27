# Lab 12: a traffic light

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** the simulator running, the .NET SDK, and lesson 12.
**You will have:** a state machine in the Lab and the course program's version of it, both tested on the same script.

## Part A. Paper (15 minutes)

1. Fill in the table of the next state. Use `-` for red, `0` for green and `+` for yellow, and say what the button does.

| State | Button `-` (not pressed) | Button `+` (pressed) |
|---|---|---|
| red `-` | | |
| green `0` | | |
| yellow `+` | | |

2. Which gates make the lamps from the state? ______

## Part B. Build it in the Lab (40 minutes)

3. Place one flip-flop **with reset** (group **Memory**; it resets to 0, so the light starts **green** here, not red as in the program), a **clock** and a two-way **reset** switch. Hold reset through one clock cycle, then release it.
4. The next state, in words: `next = ` yellow if (state is green and the button is pressed), green if (state is red or (state is green and not pressed)), red if state is yellow. Build it from **MUX2** and **MUX3** selectors, with the state as the control of a MUX3 whose three inputs are the next states for red, green and yellow. The green input is itself a MUX2 controlled by the button.
5. Wire the lamps: **NTI**, **ISZ** and **ISP** from the state to three lamps (red, green, yellow).
6. Run the script. Reset first, then one clock for each line. (The lamp of the first line is green in both versions.) Fill in:

| Cycle | Button | Lamp |
|---|---|---|
| 1 | `-` | |
| 2 | `-` | |
| 3 | `-` | |
| 4 | `+` | |
| 5 | `-` | |
| 6 | `-` | |
| 7 | `+` | |
| 8 | `+` | |
| 9 | `-` | |

7. What happens in cycle 8, when the button is pressed in yellow? ______

## Part C. The program (20 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- traffic
```

8. Compare your table of step 6 with the program. Do they agree in every cycle? ______ If not, which cycle, and what is the first difference? ______
9. Copy the two lines about gates, flip-flops and transistors. ______
10. The binary machine has two flip-flops. Both machines use ternary flip-flops of 48 transistors. Subtract the flip-flops from both totals: how many transistors of logic does each machine have? ______

## Part D. Break it (15 minutes)

11. Change your circuit so that red goes to yellow instead of green. Run cycles 1 to 6. What do you see? ______
12. Remove the wire from the button to the green selector. What does the machine do? ______
13. What is the **unused code** problem in a two-bit state? Does your trit design have it? ______

## Hand in

Parts A to D, and the exported circuit of part B.
