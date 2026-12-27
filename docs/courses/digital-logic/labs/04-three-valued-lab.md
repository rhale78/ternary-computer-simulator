# Lab 4: three-valued logic in the Lab

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the simulator running, and lesson 4.
**You will have:** a proof by machine that De Morgan's law holds for three values, and a circuit that shows that the excluded middle does not.

## Part A. Nine rows (15 minutes)

1. In a new circuit place two **three-way switches** `A` and `B`, one MIN and one lamp. Fill in the table by clicking the nine positions. Do the same for MAX.

| A \ B | MIN: `-` | `0` | `+` | MAX: `-` | `0` | `+` |
|---|---|---|---|---|---|---|
| `-` | | | | | | |
| `0` | | | | | | |
| `+` | | | | | | |

2. Open the side panel with the truth table. Does it match yours? ______

## Part B. De Morgan with three values (15 minutes)

3. Build both sides of `STI(MIN(A, B)) = MAX(STI(A), STI(B))` on one board with the same two switches:
   - Left: MIN of A and B, then STI, then a lamp `L`.
   - Right: STI of A, STI of B, then MAX of the two, then a lamp `R`.
4. Click all nine positions. Do `L` and `R` agree in every one? ______
5. Do you know why the law holds? Say it in one sentence, using the order `-` < `0` < `+`. ______

## Part C. The excluded middle (15 minutes)

6. Build `MAX(A, STI(A))` with one switch `A`, one STI, one MAX and a lamp. What does the lamp show for each of the three positions?

| A | MAX(A, STI A) |
|---|---|
| `-` | |
| `0` | |
| `+` | |

7. In binary logic "A or not A" is always true. What is different here, and why? ______
8. Build `MIN(A, STI(A))`. What does it show? ______

## Part D. Consensus from MIN and MAX (10 minutes)

9. Choose **Circuit**, then **Open**, and open the example **Consensus from MIN and MAX**. Change A and B through all nine positions. The two lamps always agree. The lower lamp is the finished CONS gate, the upper lamp is built from MIN and MAX.
10. Which gates are in the built version? Draw it here, or describe it in words: ______

## Part E. The same with a program (5 minutes)

```text
dotnet run --project docs/courses/digital-logic/code -- tables SUM CONS ANY MUL
```

11. Check the tables against the ones of the lesson. Which gate is zero most often, and why? ______

## Hand in

Parts A to E, and the exported circuit of part B.
