# 4. Median and consensus

**Level:** Advanced.
**You need:** chapter 3 of this part (or Part 1, chapter 4) and Part 4, chapters 2 and 4 (the gates MIN, MAX, CONS, SUM, ANY and the full adder).
**You will have:** the algebraic reason why the full adder of the TERN-1 is built from five gates, a general tool (the median) that generates MIN, MAX and CONS, and a way to prove identities by looking at only a few cases.

## The simple idea

Three friends vote yes, no or maybe. Sort the three answers from lowest to highest; the **middle** one is the **median**. If two agree, the median is their answer. If all three differ, the median is "maybe".

That one operation does a lot:

| To get | Take the median of | Example |
|---|---|---|
| MIN(a, b) | a, b, **no** | median(yes, maybe, no) = maybe |
| MAX(a, b) | a, b, **yes** | median(no, maybe, yes) = maybe |
| CONS(a, b) | a, b, **maybe** | median(yes, yes, maybe) = yes; median(yes, no, maybe) = maybe |

So **the three gates MIN, MAX and CONS are one gate, the median, with a constant tied to the third input.**

## The exact statement

On the chain −1 < 0 < +1, define

  m(a, b, c) = MAX(MIN(a, b), MIN(MAX(a, b), c)).

This is the middle value of a, b, c. The following were **checked by a program over all 3⁵ = 243 assignments** (or 3³ = 27 for fewer variables), and proved below:

| # | Identity | Name |
|---|---|---|
| 1 | m(a, b, c) = m(b, a, c) = m(a, c, b) | symmetry |
| 2 | m(a, a, b) = a | majority |
| 3 | m(a, b, m(c, d, e)) = m(m(a, b, c), d, m(a, b, e)) | distributive law of Sholander |
| 4 | m(−a, −b, −c) = −m(a, b, c) | self-duality |
| 5 | MIN(a, b) = m(a, b, −1), MAX(a, b) = m(a, b, +1) | lattice from median |
| 6 | CONS(a, b) = m(a, b, 0) | consensus from median |
| 7 | CONS is commutative, associative and idempotent | |
| 8 | a + b = SUM(a, b) + 3 · CONS(a, b) | the half adder |

An algebra with one ternary operation satisfying 1, 2 and 3 is called a **median algebra** (Birkhoff and Kiss, 1947, studied the median of a distributive lattice; Sholander, 1954, gave the axioms). Every chain, in particular the three-element chain, is one.

### Proofs

**1, 2.** The middle of three numbers does not depend on their order, and if two are equal a, a, b, the middle is a: sort them: either a ≤ a ≤ b or b ≤ a ≤ a, and the middle one is a. ∎

**4.** Negation reverses the order, so the middle stays the middle: −m(a, b, c) is the middle of −a, −b, −c. ∎

**5.** The middle of a, b and the smallest possible value −1 is the smaller of a and b: sort a, b, −1: −1 comes first, the middle is MIN(a, b). Dually for +1. ∎

**6.** If a = b the middle of a, a, 0 is a (identity 2). If a ≠ b, there are three cases: a = 0 or b = 0 (then two of the three values are 0 and the median is 0, by 2); or {a, b} = {−1, +1}, where sorted order is −1, 0, +1 and the middle is 0. In all cases the result is a if a = b and 0 otherwise. ∎

**7.** Commutativity follows from identity 1 and idempotence from identity 2. For associativity, CONS(CONS(a, b), c) is v if a = b = c = v, and 0 otherwise: if a = b = c = v both steps give v. If a ≠ b, then CONS(a, b) = 0 and CONS(0, c) = 0 (it is 0 if c ≠ 0, and CONS(0, 0) = 0). If a = b = v ≠ c, then CONS(v, c) = 0. The other bracketing gives the same description, so both are equal. ∎

**8.** The pairs with a + b ∈ {−1, 0, 1} have |a + b| ≤ 1 so SUM = a + b and CONS = 0. For (1, 1): 2 = −1 + 3 · 1. For (−1, −1): −2 = 1 + 3 · (−1). ∎

**3.** By a computer-assisted check: 243 cases. A direct proof uses the embedding of the chain in a cube, below.

### The cube picture (why 3 is easy)

Map −1 ↦ (0, 0), 0 ↦ (0, 1), +1 ↦ (1, 1). This is an order-preserving map of the chain into {0, 1}². Then m on the chain corresponds to the **majority vote in each coordinate**: the first coordinate of m(a, b, c) is the majority of the first coordinates, the second likewise. (Checked: the three values are totally ordered, so the middle of three in the order is the componentwise majority.) Majority on {0,1} satisfies all the median laws, so the laws hold on the chain. A known theorem of the theory of median algebras generalises this (I recall it from the literature and give no source): every median algebra is a subalgebra of a cube, a power of the two-element algebra, with componentwise majority.

For a circuit builder: **the median gate is a trit-wide majority voter**. It is what one would use for triple modular redundancy, three copies of a computation with a vote; and it is the same function as "two of three agree".

## The full adder of the TERN-1, derived

The full adder (Part 4, chapter 4) has the carry

  COUT = ANY( CONS(a, b), CONS( SUM(a, b), c ) ).

**Claim.** a + b + c = SUM(SUM(a, b), c) + 3 · COUT.

**Proof.** By identity 8, a + b = h + 3p where h = SUM(a, b), p = CONS(a, b). Apply 8 again to h + c: h + c = s + 3q where s = SUM(h, c), q = CONS(h, c). So a + b + c = s + 3(p + q). Now p and q are carries in {−1, 0, 1}. It remains to show p + q ∈ {−1, 0, 1} and p + q = ANY(p, q) = the sign of p + q. That holds if p and q never have the same sign when both are non-zero. Suppose p = 1, so a = b = 1, h = SUM(1, 1) = −1. Then q = CONS(−1, c) is −1 or 0, never +1. Dually for p = −1. So the pair (p, q) is never (1, 1) or (−1, −1), the sum p + q lies in {−1, 0, 1}, and ANY(p, q) = sign(p + q) = p + q. ∎

The program's exhaustive check over all 27 inputs agreed. It also found the only two cases where both carries are non-zero: (a, b, c) = (−1, −1, +1) and (+1, +1, −1). In both, the two carries are opposite and cancel to 0: 1 + 1 − 1 = 1 = SUM(SUM(1,1), −1) + 3 · 0 = SUM(−1, −1) = 1 ✓.

**Why 5 gates?** SUM is the expensive gate (36 transistors) and the half adder needs a SUM and a CONS (36 + 16 = 52). The full adder is two half adders and an ANY gate: 2 × 36 + 2 × 16 + 24 = 128 transistors, the figure of [datapath.md](../../hardware/datapath.md).

## Exercises

1. (Advanced) Compute m(1, −1, 0), m(1, 1, −1), m(−1, 0, 0) and m(0, 1, −1).
2. (Advanced) Prove CONS(a, b) ≤ MAX(a, b) and CONS(a, b) ≥ MIN(a, b).
3. (Advanced) The gate ANY(a, b) = sign(a + b) is not a median with a constant. Show this by finding which constants fail. (Hint: look at ANY(1, 0) and ANY(−1, 0) as a function of the third input.)
4. (Advanced) Show that CONS(a, −a) = 0 for all a, and CONS(a, 0) = 0.
5. (Advanced) Use identity 8 twice to show that (1 + 1 + 1) = SUM(SUM(1, 1), 1) + 3 · COUT with the gates, filling in every intermediate value.
6. (Research-flavoured) The median makes a triple modular redundancy voter for a trit: three copies a, b, c, output m(a, b, c). If at most one copy is wrong, is the output always right? If two copies are wrong in different ways, what can happen?

## Answers

1. m(1, −1, 0) = 0 (sorted −1, 0, 1). m(1, 1, −1) = 1. m(−1, 0, 0) = 0. m(0, 1, −1) = 0.
2. If a = b, then MIN = CONS = MAX = a. If a ≠ b, CONS = 0 and one of the two numbers is below the other; the pairs are (−1, 0), (−1, 1), (0, 1) in some order, with MIN, MAX equal to (−1, 0), (−1, 1) and (0, 1): in each case MIN ≤ 0 ≤ MAX holds, e.g. for (−1, 0) the minimum is −1 ≤ 0 and the maximum is 0 ≥ 0. So MIN ≤ CONS ≤ MAX always (the program check over the nine pairs also gave `true`).
3. Suppose ANY(a, b) = m(a, b, c) for a constant c. For (a, b) = (1, 0): the median of 1, 0, c is 1 only if c = 1 (sorted 0, 1, 1). For (−1, 0): the median of −1, 0, c is −1 only if c = −1. No constant does both. (The program confirmed that ANY ≠ m(a, b, c) for each of c = −1, 0, +1; ANY is the median with the third input ANY(a, b) itself.)
4. CONS(a, −a): equal only if a = −a, i.e. a = 0, and then CONS(0, 0) = 0. Otherwise a ≠ −a and CONS = 0. CONS(a, 0) = a if a = 0 and 0 otherwise = 0.
5. a = b = c = 1: SUM(1, 1) = −1; SUM(−1, 1) = 0; so the digit is 0. CONS(1, 1) = 1; CONS(−1, 1) = 0; COUT = ANY(1, 0) = 1. 3 = 0 + 3 · 1 ✓.
6. With one wrong copy, two copies agree on the right value v, so m = v (identity 2): right. With two wrong copies that agree with each other, they outvote the correct one: wrong. With two wrong copies that differ, the answer depends: true value −1 and wrong copies 0 and +1 give the sorted list −1, 0, +1 and the median 0, wrong; true value 0 and wrong copies −1 and +1 give the median 0, right by luck. So a median voter is guaranteed to correct one error, not two.
