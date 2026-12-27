# Worksheet 3: Yes, maybe, no

**Kind:** Worksheet
**Level:** School (14 to 18).
**Time:** 25 minutes

Write `1` for yes, `0` for maybe, `T` for no. AND is MIN, OR is MAX.

1. Fill in.

   | a | b | a AND b | a OR b |
   |---|---|---|---|
   | 1 | 0 |  |  |
   | T | 0 |  |  |
   | 0 | 0 |  |  |
   | T | 1 |  |  |

2. Work out `NOT (T AND 0)` and `(NOT T) OR (NOT 0)`. Are they equal? ______

3. Compute `p OR NOT p` for `p` = 1, 0, T. ______ Is it always yes? ______

4. Compute `p AND NOT p` for the same three. ______

5. Write a sentence of everyday life where *maybe* is the right third answer, and one where only yes or no is allowed.

   ______

## Check-up

6. Which gate is AND in this logic? ______

7. Does De Morgan's law still hold? ______

8. What does `NOT 0` give? ______

## Answers

1. Row 1: MIN is 0, MAX is 1. Row 2: MIN is T, MAX is 0. Row 3: 0 and 0. Row 4: T and 1.
2. `NOT (T AND 0)` is `NOT T` = 1. `(NOT T) OR (NOT 0)` is `1 OR 0` = 1. Equal.
3. For `p = 1`: 1. For `p = 0`: `0 OR 0` = 0. For `p = T`: `T OR 1` = 1. No: for maybe it is maybe.
4. `1 AND T` = T; `0 AND 0` = 0; `T AND 1` = T. So it is not always no (maybe stays maybe).
5. For example: "Will it rain tomorrow?" can be maybe; "Is the door locked?" for a safety system must be yes or no.
6. MIN.
7. Yes.
8. 0, maybe stays maybe.
