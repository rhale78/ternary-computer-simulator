# Lab 7: small blocks

**Kind:** Worksheet
**Level:** College.
**Time:** 90 minutes
**You need:** the simulator running, the .NET SDK, and lesson 7.
**You will have:** a decoder in each world, a comparator that the Lab checks, and a half adder that a program checks.

## Part A. Decoders (25 minutes)

1. **One trit into three lamps.** Place one three-way switch `A`, the detectors **NTI**, **ISZ** and **ISP** (group **Inverters and detectors**) and three lamps `M`, `Z`, `P` (one behind each). Wire `A` to all three detectors. Fill in the table.

| A | M | Z | P |
|---|---|---|---|
| `-` | | | |
| `0` | | | |
| `+` | | | |

2. **Two bits into four lamps.** Place two two-way switches `A` and `B`, two **INV**, four **AND2** and four lamps `L0` to `L3`. `L0` is lit for `A = -`, `B = -` (that is 0 0), `L1` for `A = +`, `B = -`, `L2` for `A = -`, `B = +`, `L3` for `A = +`, `B = +`. Wire it. Does exactly one lamp light in each of the four positions? ______
3. Transistors of the two decoders (use the table of lesson 6): ______ and ______

## Part B. The selector (10 minutes)

4. Open **Circuit**, then **Open**, then the example **Selector from simple gates**. Set `S` to `-`, `0` and `+`. What does the lamp show, in terms of `N`, `Z` and `P`? ______
5. Replace the construction by one **MUX3** (group **Selectors**) with the same four switches. Does it behave the same? ______ Transistors of the construction: three detectors (12), three MIN (48), two MAX (32): ______. Of one MUX3: ______

## Part C. Comparators (25 minutes)

6. In the side panel open the tab **Exercises** and choose **Less, equal, greater**. Build it and press **Check**. List your parts and their transistors (STI 8, ANY 24, NTI 2, ISZ 6, ISP 4): ______
7. Choose the next exercise, **Compare two numbers** (two trits each). Build it, press **Check**, and list the parts: ______
8. How many rows does the table of the second circuit have? ______ Why would you not want to write it down? ______

## Part D. The half adder (15 minutes)

9. Open the example **Half adder**. It adds `A` and `B`: lamp `S` is the digit and `C` the carry. Fill in the table for all nine rows.

| A | B | S | C | 3·C + S |
|---|---|---|---|---|
| `-` | `-` | | | |
| `-` | `0` | | | |
| `-` | `+` | | | |
| `0` | `-` | | | |
| `0` | `0` | | | |
| `0` | `+` | | | |
| `+` | `-` | | | |
| `+` | `0` | | | |
| `+` | `+` | | | |

10. Is `3·C + S` always `A + B` (counting `-` as −1 and `+` as 1)? ______
11. Now the program:

```text
dotnet run --project docs/courses/digital-logic/code -- adders
```

Copy the first four lines of its output. ______

## Part E. Think (15 minutes)

12. Why is the comparison of one trit "exactly one wire", while the binary comparison of one bit needs more than one? ______
13. The program checks **every** row of each adder. For a ternary adder with two operands of 18 trits each, how many rows would that be? Could it be done? ______

## Hand in

Parts A to E, and the exported circuits of parts A and C (**Circuit**, then **Export as a file**).
