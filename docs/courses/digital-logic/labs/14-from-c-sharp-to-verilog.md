# Lab 14: from C# to Verilog

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** the .NET SDK and lesson 14. A Verilog simulator is optional.
**You will have:** two exported circuits that you have read line by line and checked against your own tables.

## Part A. Export (15 minutes)

1. Run:

```text
dotnet run --project docs/courses/digital-logic/code -- verilog adder-out
dotnet run --project docs/courses/digital-logic/code -- verilog traffic-out traffic
```

Write the names and line counts of the files in each folder. ______
2. Which file is the same in the two folders, in its first lines? ______ What does it contain? ______

## Part B. Read the full adder (20 minutes)

3. Open `adder-out/FullAdder.v`. Match the five instances with the five gates of lesson 9. Fill in:

| Instance | Cell | Takes | Gives |
|---|---|---|---|
| `half_sum` | | | |
| `half_carry` | | | |
| `sum` | | | |
| `second_carry` | | | |
| `carry` | | | |

4. In `cells.v` find `T3_CONS`. Write out its truth table in trits (use the code `10` = `-`, `00` = `0`, `01` = `+`). Is it the same as CONS in lesson 4? ______
5. In `T3_SUM`, the row for `B = 01`, `A = 01`: what does it give, and which sum is that? ______
6. What does a gate answer when it gets the code `11`? ______ Search `cells.v` for the line: ______

## Part C. Read the traffic light (15 minutes)

7. Open `traffic-out/Traffic3.v`. Which cell is the flip-flop, and what does its name tell you about its reset? ______
8. The three lamps are made from which cells? ______ From which wire? ______
9. Open `TrafficNext3.v`. It is a truth table made by the synthesiser. Fill in the next state for each row: red = `10`, green = `00`, yellow = `01`.

| State | BTN | Next state |
|---|---|---|
| `10` (red) | `10` | |
| `00` (green) | `10` (not pressed) | |
| `00` (green) | `01` (pressed) | |
| `01` (yellow) | `10` | |

Do these rows agree with lesson 12? ______

## Part D. Change it (15 minutes)

10. In `TrafficLab.cs`, copy the module `BuildTernary` into a new method that makes **yellow flash**: while in yellow and the button is pressed, stay in yellow. (Hint: change the table in the lambda.) Export it. What changed in `TrafficNext3.v`? ______
11. If your computer has a Verilog simulator (for example Icarus Verilog), compile `cells.v` and your file with it. Write the command you used and what it said. (This is optional; the author of this course did **not** compile these small files.) ______

## Part E. Think (10 minutes)

12. The export gives each trit two bits and an unused code `11`. What is the cost for a design that is binary (never `0`)? ______
13. The exported processor was compared with the project's simulator by an outside tool, and they agreed. What does that show, and what does it not show? ______

## Hand in

Parts A to E, and your changed `TrafficLab.cs` method.
