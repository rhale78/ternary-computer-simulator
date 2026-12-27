# 2. Balanced ternary: the proofs

**Level:** College.
**You need:** Part 1, chapters 1 and 3; induction; congruences (mod 3).
**You will have:** proofs of the facts that the rest of the book uses without proof: every integer has exactly one balanced ternary form; the range of n trits; negation is trit inversion; truncation rounds to the nearest integer; the sign of a number is the sign of its leading trit.

## The simple idea

You can weigh any number with weights 1, 3, 9, 27, ... put on either pan, and there is only one way to do it. This chapter proves that, and a few consequences. All of them were also checked by a program over a finite range (stated at each place), but the proofs are for all n.

## Definitions

A **balanced ternary numeral** with n trits is a sequence (t_{n−1}, ..., t_1, t_0) with t_i ∈ {−1, 0, +1} (we write T for −1). Its **value** is

  v(t) = Σ_{i=0}^{n−1} t_i 3^i.

## Theorem 1: range and count

The n-trit numerals have values exactly in the interval [−M_n, M_n] with M_n = (3ⁿ − 1)/2, and every integer of that interval has exactly one n-trit numeral.

**Proof.** (a) *Range.* The largest value takes all t_i = +1: Σ 3^i = (3ⁿ − 1)/2 = M_n, and the smallest is −M_n.

(b) *Uniqueness by counting* is possible once existence is known (or the other way round): the number of numerals is 3ⁿ; the number of integers in [−M_n, M_n] is 2M_n + 1 = 3ⁿ. So the map from numerals to integers is a bijection **if** it is onto, or **if** it is one-to-one. We prove it is onto, by induction.

(c) *Onto.* For n = 1: the values −1, 0, 1 are the integers of [−1, 1]. Suppose it holds for n. Take an integer x with |x| ≤ M_{n+1} = (3ⁿ⁺¹ − 1)/2. Choose t_0 ∈ {−1, 0, 1} with x ≡ t_0 (mod 3) (exactly one choice exists, since −1, 0, 1 are the three residues). Then y = (x − t_0)/3 is an integer and

  |y| ≤ (|x| + 1)/3 ≤ ((3ⁿ⁺¹ − 1)/2 + 1)/3 = (3ⁿ⁺¹ + 1)/6 = (3ⁿ + 1/3)/2.

Since y is an integer and (3ⁿ + 1/3)/2 < (3ⁿ + 1)/2, we get |y| ≤ (3ⁿ − 1)/2 = M_n (an integer ≤ (3ⁿ + 1/3)/2 must be ≤ M_n because the next integer, M_n + 1 = (3ⁿ + 1)/2, is larger than (3ⁿ + 1/3)/2). By the induction hypothesis y has an n-trit numeral; put t_0 below it. ∎

This is also the **conversion algorithm**: repeatedly take the residue of x mod 3 in {−1, 0, 1} (it is the next trit, lowest first) and replace x by (x − t)/3. It stops when x = 0.

Checked: for n = 1 to 6 and 8 a program listed all 3ⁿ numerals and found 3ⁿ distinct values with minimum −M_n and maximum M_n.

**Consequence for the machine.** A tryte (9 trits) holds −9,841 to 9,841; a word (18 trits) holds −193,710,244 to 193,710,244 (M₉ = 9,841 and M₁₈ = 193,710,244). The instruction-set page quotes these ranges.

## Theorem 2: negation is inversion

The value of the numeral with every trit negated is −v. **Proof:** v(−t) = Σ (−t_i) 3^i = −Σ t_i 3^i. By uniqueness, −v has no other numeral. ∎

So there is no sign bit, no two's complement, no "−0" (the numeral of 0 is all zeros and is unique). The circuit for NEG is one STI per trit (Part 4, chapter 5).

## Theorem 3: the sign is the sign of the leading trit

If t_k is the highest non-zero trit of a numeral, then sign(v) = t_k.

**Proof.** Say t_k = +1. The lower trits contribute at most Σ_{i<k} 3^i = (3^k − 1)/2 < 3^k in absolute value, so v ≥ 3^k − (3^k − 1)/2 = (3^k + 1)/2 > 0. For t_k = −1 apply Theorem 2. ∎

(Checked for −5,000 ≤ n ≤ 5,000.) This is why the flag S, the sign of a result, can be read from one trit, the highest that is not 0, when there is no carry (the machine finds it with a tree of LEAD gates), and why comparing two numbers by size needs only the first trit where they differ (provided they have the same length).

## Theorem 4: cutting trits off rounds to the nearest

Let x be an integer with numeral (t_{n−1}, ..., t_0) and let q be the value of the numeral without t_0, that is q = (x − t_0)/3. Then q is the **nearest integer** to x/3, and |x/3 − q| ≤ 1/3. There is never a tie.

**Proof.** x = 3q + t_0, so x/3 = q + t_0/3 with t_0 ∈ {−1, 0, 1}: the distance is |t_0|/3 ≤ 1/3 < 1/2. The nearest integer to a real number at distance less than 1/2 from the integer q is q itself (the other integers are at distance more than 1/2). A tie would need distance exactly 1/2, which never occurs since the distance is 0 or 1/3. ∎

Generalising: dropping k trits gives q with |x/3^k − q| ≤ (3^k − 1)/2 / 3^k < 1/2: the nearest integer again. For k = 2 the bound is 4/9 (checked by the program for |x| ≤ 9,000).

**Compare with binary.** Dropping the last bit of a two's complement number is a floor: the error of a division by 2 is 0 or exactly 1/2, always downward (every odd number is a tie, and the cut settles all ties the same way), and "round to nearest, ties to even" costs an extra rule and an adder. In balanced ternary the plain cut is the rounding, with no extra circuit. In the hardware this is the instruction `SHR` (Part 4, chapter 8): 14 SHR 1 = 5 because 14/3 = 4.67, and the machine printed `Y 27 to 5`.

**Double rounding is safe.** Cutting one trit and then another is the same as cutting two trits at once, because the numeral that is left is the same. By the generalisation above, cutting k trits gives the nearest integer to x/3^k. Hence round(round(x/3)/3) = round(x/9) for every integer x, where round means "nearest" and no ties exist. (In decimal with round-half-up the statement fails: 4.45 rounded to one place gives 4.5, which rounded again gives 5, while 4.45 rounded once to a whole number gives 4. The BASIC manual makes the same point about trits: "cutting twice is as good as cutting once".)

## Theorem 5: Bachet's weights

Every integer weight from 1 to (3ⁿ − 1)/2 can be balanced with the weights 1, 3, ..., 3^{n−1} placed on either pan, in exactly one way.

**Proof.** Put the object on the left pan. A weight on the right pan counts +, on the left −, on the shelf 0. Balance means x = Σ t_i 3^i, and Theorem 1 gives existence and uniqueness. ∎

**Optimality.** n weights w_1 ≤ ... ≤ w_n on two pans can produce at most 3ⁿ different totals (3 choices each), so they can distinguish at most 3ⁿ integers; the totals −(Σ w) to (Σ w) include 0 and are symmetric, so at most (3ⁿ − 1)/2 positive integers can be weighed. The weights 3^i reach this bound, so **no set of n weights can weigh more consecutive integers than the powers of three**.

## Arithmetic facts used in Part 4

* **Carry range.** In adding two numerals digit by digit with a carry in {−1, 0, 1}, the column sum t + u + c lies in [−3, 3], and writing it as d + 3c′ with d ∈ {−1, 0, 1} gives c′ ∈ {−1, 0, 1} (for the sum 3: d = 0, c′ = 1). So the carry stays a trit, by induction over the columns.
* **The half adder.** For trits a, b: a + b = SUM(a, b) + 3 · CONS(a, b), where SUM is the sum mod 3 in {−1, 0, 1} and CONS(a, b) is a if a = b else 0. Checked: (1,1): 2 = −1 + 3·1 ✓; (−1, −1): −2 = 1 + 3·(−1) ✓; all other pairs have |a + b| ≤ 1 and CONS = 0 ✓.

## Exercises

1. (College) Write 100 in balanced ternary by the conversion algorithm; show the steps.
2. (College) Prove that a numeral with n trits whose leading trit is non-zero has |v| ≥ (3^{n−1} + 1)/2.
3. (College) Show that there are exactly (3ⁿ + 1)/2 non-negative values among the n-trit numerals.
4. (College) Use Theorem 4 to compute round(x/3) for x = 100, 101, 102 by cutting trits.
5. (Advanced) Prove: if x has a numeral with n trits, then −x has the same numeral with all trits inverted, and x + y with y = −x gives all zeros, with every carry zero.
6. (Advanced) The machine's S flag is "the sign of the exact result" (S = C if C ≠ 0, else the sign of the 18 trits). Prove that this equals the sign of the exact integer sum when two 18-trit numbers are added.

## Answers

1. 100: 100 mod 3 = 1, so t_0 = 1, x = (100 − 1)/3 = 33. 33 mod 3 = 0, t_1 = 0, x = 11. 11 mod 3 = 2 → residue −1 (11 = 3·4 − 1), t_2 = −1, x = (11 + 1)/3 = 4. 4 mod 3 = 1, t_3 = 1, x = 1. 1 mod 3 = 1, t_4 = 1, x = 0. Numeral `11T01`: 81 + 27 − 9 + 0 + 1 = 100 ✓.
2. By the proof of Theorem 3, v ≥ 3^{n−1} − (3^{n−1} − 1)/2 = (3^{n−1} + 1)/2.
3. The 3ⁿ numerals have values −M_n to M_n, all distinct (Theorem 1), symmetric around 0; the non-negative ones are 0 and M_n positive ones: M_n + 1 = (3ⁿ − 1)/2 + 1 = (3ⁿ + 1)/2.
4. 100 = `11T01` (81 + 27 − 9 + 0 + 1); cutting the last trit leaves `11T0` = 27 + 9 − 3 = 33, and 100/3 = 33.33 ✓. 101 = `11T1T` (81 + 27 − 9 + 3 − 1); cutting leaves `11T1` = 27 + 9 − 3 + 1 = 34, and 101/3 = 33.67, nearest 34 ✓. 102 = `11T10`; cutting leaves `11T1` = 34 and 102/3 = 34 exactly ✓.
5. Theorem 2 gives −x. For the sum, column by column the trits are t_i and −t_i, so each column sum is 0 and with carry-in 0 it writes 0 and carries 0 by induction.
6. The adder gives the 18-trit result r and a carry C with x + y = r + 3¹⁸ · C (a carry out of the top trit is worth 3¹⁸). Since |r| ≤ M₁₈ < 3¹⁸ / 2: if C = +1, then x + y ≥ 3¹⁸ − M₁₈ > 0; if C = −1, then x + y ≤ −3¹⁸ + M₁₈ < 0; if C = 0, then x + y = r. In every case the sign of x + y is C when C ≠ 0, and the sign of r when C = 0, which is the rule of S. ∎
