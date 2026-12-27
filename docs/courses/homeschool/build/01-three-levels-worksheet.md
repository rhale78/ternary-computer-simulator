# Worksheet 1: Levels and noise

**Kind:** Worksheet
**Level:** School (11 to 14).
**Time:** 20 minutes

A window of 10 volts, from −5 V to +5 V. Binary levels: −5 and +5, one threshold at 0. Ternary levels: −5, 0 and +5, thresholds at −2.5 and +2.5. A reader says *minus* below the lower threshold, *plus* above the higher one, and *zero* between (ternary).

1. Binary. A wire sends +5 V. Noise pushes it by −3 V. What voltage does the reader see, and what does it decide?

   ______

2. Ternary. A wire sends 0 V. Noise pushes it by +3 V. What does the reader see, and what does it decide? Is it right?

   ______

3. A ternary wire sends +5 V. Noise pushes it by −3 V. Right or wrong?

   ______

4. Draw the two rulers, one above the other, with the levels as dots and the thresholds as dashed lines.

   *Room to draw: 7 cm*

5. What is the biggest push that is always safe on a binary wire? And on a ternary one?

   ______

## Check-up

6. How many levels does a ternary wire have? ______

7. Why is a ternary wire more easily disturbed? ______

8. How many binary wires can hold 1,000,000 different values? ______ (Hint: 2 × 2 × 2 ... how many twos give more than a million?)

## Answers

1. The reader sees +2 V. That is above the threshold 0, so it decides *plus*. Right.
2. The reader sees +3 V, above +2.5, so it decides *plus*. That is wrong: the wire sent *zero*.
3. The reader sees +2 V. That is below +2.5, so it decides *zero*. Wrong: the wire sent *plus*.
4. Two rulers from −5 to +5. Upper: dots at −5 and +5, one dashed line at 0. Lower: dots at −5, 0 and +5, dashed lines at −2.5 and +2.5.
5. 5 V (strictly less) for the binary wire, 2.5 V (strictly less) for the ternary wire.
6. Three.
7. The levels are closer together: each has half the distance to the threshold.
8. 20: 2²⁰ = 1,048,576, which is more than a million, and 2¹⁹ = 524,288 is not enough.
