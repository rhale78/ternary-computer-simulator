# Worksheet 2: Five gates

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

The order is `T < 0 < 1`.

1. Fill the table of MIN and of MAX.

   | A | B | A MIN B | A MAX B |
   |---|---|---|---|
   | `1` | `T` |  |  |
   | `0` | `1` |  |  |
   | `T` | `0` |  |  |
   | `0` | `0` |  |  |

2. Fill the table of NOT, SUM and CONS.

   | A | B | NOT A | A SUM B | A CONS B |
   |---|---|---|---|---|
   | `1` | `1` |  |  |  |
   | `T` | `T` |  |  |  |
   | `1` | `T` |  |  |  |
   | `0` | `1` |  |  |  |

3. SUM and CONS together give the two trits of A + B. For `A = 1`, `B = 1`, write the sum as two trits, then its value in decimal.

   ______

4. Show that NOT of NOT of A is A for all three values of A.

   ______

5. Which gate gives `0` for every pair of different values and the common value for equal values? ______

## Check-up

6. What is `T MAX 0`? ______

7. What is `1 SUM 0`? ______

8. Which two gates make the sum and the carry of two trits? ______

## Answers

1. `1`,`T`: MIN `T`, MAX `1`. `0`,`1`: MIN `0`, MAX `1`. `T`,`0`: MIN `T`, MAX `0`. `0`,`0`: MIN `0`, MAX `0`.
2. `1`,`1`: NOT `T`, SUM `T`, CONS `1`. `T`,`T`: NOT `1`, SUM `1`, CONS `T`. `1`,`T`: NOT `T`, SUM `0`, CONS `0`. `0`,`1`: NOT `0`, SUM `1`, CONS `0`.
3. SUM `T`, CONS `1`: the trits `1T`, which is 3 − 1 = 2.
4. `1` → `T` → `1`; `0` → `0` → `0`; `T` → `1` → `T`.
5. CONS (consensus).
6. `0`.
7. `1`.
8. SUM (the last trit of the sum) and CONS (the carry).
