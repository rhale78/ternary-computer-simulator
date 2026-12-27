# Lab 9: adders in the Lab, and their timing

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** the simulator running, the .NET SDK, and lesson 9.
**You will have:** a working adder and subtractor in the Lab, and a table of measured gates, transistors and delay for both worlds.

## Part A. The ripple adder in the Lab (20 minutes)

1. Open **Circuit**, then **Open**, then the example **3-trit ripple adder**. Set `A` to 13 and `B` to 1 with the number inputs. What does the display show? ______
2. Try A = 13, B = 13 and A = −13, B = −13. Write the displayed sums and say why they need four trits. ______
3. The example has no full adder block: each stage is drawn with its own gates. Find one stage and list its five gates: ______

## Part B. Subtraction by flipping (20 minutes)

4. Place an **STI** in front of each of the three trits of `B`. Set A = 5 and B = 7. What does the display show? ______
5. Try A = −13, B = 13 and A = 13, B = −13. Does the display give the right result both times? ______ What happens to the carry? ______
6. How many transistors did the three STI add? ______ (Lesson 6: STI has 8.)

## Part C. The program (30 minutes)

Run, in the folder of the repository:

```text
dotnet run --project docs/courses/digital-logic/code -- adders
dotnet run --project docs/courses/digital-logic/code -- timing
```

7. Copy from the first output the lines for the full adders. ______
8. From the second output fill in the table. Take the numbers for gates, transistors, depth and the minimum period.

| Adder | Gates | Transistors | Depth | Minimum period | Highest clock |
|---|---|---|---|---|---|
| ternary ripple, 18 trits | | | | | |
| ternary carry-select, 18 trits | | | | | |
| binary ripple, 29 bits | | | | | |

9. 18 trits hold 3¹⁸ numbers and 29 bits hold 2²⁹. Which holds more? ______ By how much? ______
10. Compute: transistors of the ternary ripple adder divided by those of the binary one: ______ Delay of ternary divided by binary: ______
11. In the printed critical path of the ternary adder, which two gates of each stage does the carry pass through, and which of them is slower? ______
12. The carry-select adder is how many times as fast, and how many times as large, as the ternary ripple adder? ______ Is it worth it? Give a reason. ______

## Part D. Think (20 minutes)

13. The numbers above come from the machine's own gate delays, not from a chip. Name one reason the real ratio could be different. ______
14. In a binary adder with a carry look-ahead unit the delay grows with the logarithm of the width. Why can a ternary adder not simply copy that and win? Think about what each stage must be able to say about the carry. ______
15. Which result of this lab surprised you? ______

## Hand in

Parts A to D, and the exported circuit of part B.
