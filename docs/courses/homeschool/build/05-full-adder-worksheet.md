# Worksheet 5: Ripple

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

Add place by place from the right. At each place add the two trits and the carry in (−3 to 3). If the total is 2 or 3, write total − 3 and carry `1`. If it is −2 or −3, write total + 3 and carry `T`. Otherwise carry nothing.

1. Add `1TT + 10T` (5 + 8). Fill the table.

   | place | A | B | carry in | total | write | carry out |
   |---|---|---|---|---|---|---|
   | 1 | `T` | `T` | 0 |  |  |  |
   | 3 | `T` | `0` |  |  |  |  |
   | 9 | `1` | `1` |  |  |  |  |

   The answer is ______ , in decimal ______ .

2. Add `T10 + 11` (−6 + 4). The answer is ______ , in decimal ______ .

   ______

3. Add `1T1 + 11T` (7 + 11). The answer is ______ , in decimal ______ .

   ______

4. Draw a full adder as two half adders and an ANY gate.

   *Room to draw: 6 cm*

## Check-up

5. What are sum and carry of `1 + 1 + 1`? ______

6. What is the carry in at the lowest place? ______

7. Why must the last place wait? ______

## Answers

1. Place 1: `T`+`T`+0 = −2: write `1`, carry `T`. Place 3: `T`+`0`+`T` = −2: write `1`, carry `T`. Place 9: `1`+`1`+`T` = 1: write `1`, no carry. Answer `111`, which is 13.
2. Place 1: `0`+`1` = 1: write `1`. Place 3: `1`+`1` = 2: write `T`, carry `1`. Place 9: `T`+`0`+`1` = 0: write `0`. Answer `0T1` = `T1`, which is −2.
3. Place 1: `1`+`T` = 0: write `0`. Place 3: `T`+`1` = 0: write `0`. Place 9: `1`+`1` = 2: write `T`, carry `1`. Place 27: write `1`. Answer `1T00`, which is 18.
4. The first half adder takes A and B. The second takes its sum and the carry in. ANY joins the two carries.
5. Sum `0`, carry `1`.
6. `0`.
7. Because the carry of the place below may change its sum, and so on all the way up.
