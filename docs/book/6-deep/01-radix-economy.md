# 1. Radix economy and its honest limits

**Level:** College.
**You need:** Part 1, chapter 1 (balanced ternary); derivatives; logarithms.
**You will have:** the argument that says "three is the best base", the exact place where it stops being valid, and the numbers from the TERN-1 that show how far the argument is from the truth about building a machine.

## The simple idea

To write a number you need digits. A bigger base needs fewer digits, but each digit needs more states to store. Is there a best base?

Cost of a number = (number of digits) × (number of states per digit). Base 10 writes a million with 7 digits of 10 states: 70. Base 2 writes it with 20 digits of 2 states: 40. Base 3 writes it with 13 digits of 3 states: 39. So three is a bit cheaper than two, and both are much cheaper than ten. That is the famous argument for ternary computers.

## The exact statement

Let r ≥ 2 be a base (a whole number) and N the number of values to distinguish. One needs d = ⌈log_r N⌉ digits. Define the **radix economy**

  E(r, N) = r · ⌈log_r N⌉.

Replace the ceiling by the real number log_r N = ln N / ln r:

  E(r, N) ≈ (r / ln r) · ln N.

Only the factor f(r) = r / ln r depends on the base. Minimise it over real r > 1:

  f′(r) = (ln r − 1) / (ln r)²,

which is zero at ln r = 1, i.e. **r = e ≈ 2.718**, and f is smaller there than anywhere. For whole bases, compare:

| r | f(r) = r / ln r | digits for N = 3¹⁸ | E(r, N) = r × digits |
|---|---|---|---|
| 2 | 2.8854 | 29 | 58 |
| **3** | **2.7307** | 18 | **54** |
| 4 | 2.8854 | 15 | 60 |
| 5 | 3.1067 | 13 | 65 |
| 6 | 3.3487 | 12 | 72 |
| 10 | 4.3429 | 9 | 90 |

(The table was computed by a short program, `ln` and ceiling in double precision. e itself has f(e) = e = 2.7183.)

Three results to take away:

1. **Three is the best whole base.** f(3) = 2.7307 < f(2) = 2.8854. The difference is 5.4 %: ternary is 5.4 % cheaper than binary in this model, for large N.
2. **Two and four are tied**, because 4 = 2² gives f(4) = 4 / (2 ln 2) = 2 / ln 2 = f(2). This is not an accident: using a base-4 digit is the same as using two bits.
3. **The advantage is small.** A 5.4 % gain.

### Proof that f(3) < f(2) < f(5)

f(2) = 2.8854, f(3) = 2.7307, f(5) = 3.1067: the function decreases to e and increases after. Since f has a single minimum (f′ changes sign once), for whole r only the neighbours of e need to be checked, which is r = 2 and r = 3, and 3 wins. ∎

## Where the model is honest

The model counts **the number of states a digit must be able to hold**, with a cost that is proportional to the number of states. It has some true ground: a storage cell for r states, a wire for r levels, a decoder for r outputs all do grow roughly in step with r. It is a clean argument: the cost of a number is the *total number of state-places*.

## Where the model stops being valid

The cost is proportional to r only if the part costs r times what a two-state part costs. Let's use the TERN-1's own numbers. In the table of gates (chapter 2 and 3 of Part 4) every cell has a measured transistor count:

| Job | Binary cell | Transistors | Ternary cell | Transistors | Ratio | Ratio per bit of information |
|---|---|---|---|---|---|---|
| inverter | INV | 2 | STI | 8 | 4.00 | 2.52 |
| AND / minimum | AND2 | 6 | MIN | 16 | 2.67 | 1.68 |
| OR / maximum | OR2 | 6 | MAX | 16 | 2.67 | 1.68 |
| sum | XOR2 | 12 | SUM | 36 | 3.00 | 1.89 |

("Per bit" divides the ratio by log₂ 3 = 1.585, because one trit holds 1.585 bits of information.)

The model says a part with r states costs about r units. For r = 3 against r = 2 it predicts a cost ratio of 3/2 = 1.5 per trit, and since a trit holds 1.585 bits, a cost ratio of 1.5 / 1.585 = 0.946 per bit: ternary 5.4 % cheaper. The library gives a different picture: a trit costs 2.7 to 4 times what a bit costs, and **per bit of information the ternary gate is 1.7 to 2.5 times more expensive**.

A way to say this exactly: suppose the cost of a part grows like r^k. Then a ratio of 4 for the inverter means (3/2)^k = 4, so k = ln 4 / ln 1.5 = 3.4; for MIN, k = ln 2.67 / ln 1.5 = 2.4; for SUM, k = 2.7. And ternary is cheaper per bit only if (3/2)^k < 1.585, i.e. **k < ln 1.585 / ln 1.5 = 1.14**. The measured exponents are 2.4 to 3.4, far above the break-even of 1.14. The reason is not hard to see: three levels need two thresholds and an extra network for the middle value (Part 4, chapter 2), while a two-level gate needs one pull-up and one pull-down.

There are three other places where the model is wrong, or silent:

| Effect | In the model | In the machine |
|---|---|---|
| Noise margin | none | halves: the gap between neighbouring levels is 5 V instead of 10 V for the same supply (chapter 11) |
| Wires | proportional to digits | fewer wires for the same information (a 27-trit bus carries 42.8 bits), which is a real saving in interconnect, but a wire that must carry three levels needs a receiver with two thresholds |
| Existing tools, factories, experience | none | binary has seventy years of them: for any real design this dominates everything above |

## What the model does tell you

* In an *information-theoretic* sense (cost of the number of states needed to write a number), the best base is near e and three is the best whole one.
* The calculation does not say that a ternary computer is better or worse than a binary one. It says that the *digit count × states* argument has a minimum at 3.
* On the TERN-1, as built, the honest summary is: **ternary logic with the transistor sizes of this library costs more transistors per bit.** The benefits that remain are *structural*: signed numbers without a trick, rounding by truncation, three-way comparison in one flag (Part 4), shorter buses.

## Exercises

1. (College) Show that f(4) = f(2). 
2. (College) For N = 10⁶, compute E(r, N) for r = 2, 3, 4, 10 with the ceiling. Which base wins?
3. (College) Find the other r > 1 with f(r) = f(2) = 2.8854.
4. (Advanced) A cost model where the price of a digit is c(r) = r² instead of r. Which whole base is best, and what is the real minimum?
5. (Advanced) A cost model where the price of a digit is c(r) = r + 2 (a fixed part plus one unit per state). Which whole base is best for large N?
6. (Advanced) Take the cost of a part with r states as the transistor count of the inverter: c(2) = 2, c(3) = 8. Which base is cheaper per bit of information, and by what factor?

## Answers

1. f(4) = 4 / ln 4 = 4 / (2 ln 2) = 2 / ln 2 = f(2) ✓. A base-4 digit is two bits.
2. N = 10⁶: r = 2 needs 20 digits (2²⁰ = 1,048,576) → E = 40. r = 3 needs 13 digits (3¹³ = 1,594,323; 3¹² = 531,441 is too few) → E = 39. r = 4 needs 10 digits (4¹⁰ = 1,048,576) → E = 40. r = 10 needs 6 digits → E = 60. Base 3 wins by one unit.
3. f(4) = f(2) (exercise 1), and f is decreasing before e and increasing after it, so each value above the minimum is taken exactly twice: once below e and once above. For f(2) the other point is r = 4.
4. With c(r) = r², the cost is (r² / ln r) · ln N. Derivative of r² / ln r: (2r ln r − r) / ln² r = 0 at ln r = ½, r = √e = 1.65. So the minimum is below 2: among whole bases, base 2 is best (and bases below 2 do not exist).
5. With c(r) = r + 2: minimise (r + 2) / ln r. Derivative: (ln r − (r + 2)/r) / ln² r = 0 → ln r = 1 + 2/r. Solve numerically: r = 4: ln 4 = 1.386 against 1.5 (the derivative is still negative); r = 5: 1.609 against 1.4 (positive). The real minimum is near r ≈ 4.3. Whole bases: (r + 2) / ln r: r = 4: 4.328, r = 5: 4.349, r = 3: 4.551, r = 2: 5.771. So with a fixed cost per digit, **base 4** is best. A fixed cost per digit pushes the optimum up.
6. Per bit of information the binary part costs 2 for the inverter (2 transistors per bit) and the ternary part 8 / 1.585 = 5.05 per bit. The binary part is better by a factor 2.5 for this gate. For this cost function binary wins; the choice depends entirely on how the cost of a part grows with the number of states, and the TERN-1's library says it grows much faster than linearly in r.
