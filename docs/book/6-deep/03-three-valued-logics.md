# 3. Three-valued logics and functional completeness

**Level:** College for the logics, Advanced for completeness.
**You need:** Part 1, chapter 4 (yes, maybe, no); Part 4, chapter 2 (the gates); induction.
**You will have:** the tables of the two classical three-valued logics (Kleene's and Łukasiewicz's), a proof that Kleene's cannot build everything, a computed list of which sets of gates *can* build every function, and the polynomial form of each gate of the machine.

## The simple idea

You can build every two-valued function (all 16 of two inputs) from AND, OR and NOT. With three values there are 3⁹ = 19,683 functions of two inputs. Which sets of gates can build **all of them**? A set that can is called **functionally complete**. The answer has surprises: AND, OR and NOT on three values are *far* from complete. The gates MIN, MAX and STI that the machine uses for "and", "or" and "not" build only 82 of the 19,683 two-input functions.

## Two logics, one set of values

Use the values −1 (no), 0 (maybe), +1 (yes), with the order −1 < 0 < 1.

| Operation | Kleene (strong) | Łukasiewicz |
|---|---|---|
| ¬a | −a | −a |
| a ∧ b | MIN(a, b) | MIN(a, b) |
| a ∨ b | MAX(a, b) | MAX(a, b) |
| a → b | MAX(−a, b) | MIN(1, 1 − a + b) |

They agree on "not", "and", "or". They disagree on implication, and the disagreement is about **maybe → maybe**:

| a → b | b = no | b = maybe | b = yes |
|---|---|---|---|
| **a = no** (Kleene) | yes | yes | yes |
| **a = maybe** (Kleene) | maybe | maybe | yes |
| **a = yes** (Kleene) | no | maybe | yes |
| **a = no** (Łukasiewicz) | yes | yes | yes |
| **a = maybe** (Łukasiewicz) | maybe | **yes** | yes |
| **a = yes** (Łukasiewicz) | no | maybe | yes |

Kleene says: "if I don't know the premise and I don't know the conclusion, I don't know the implication." Łukasiewicz says: "maybe → maybe is yes: the same uncertainty implies itself." The second is the better logic of *"the same thing"*, the first of *"computing with partial information"*: a Kleene function only gives a definite answer when the definite inputs force it.

> **Stop here if you like.** There are two natural three-valued logics. They share "not", "and", "or" and differ in "implies".

## Kleene's logic has no tautologies

A formula is a **tautology** if it is yes for every assignment. In two-valued logic "a or not a" is one. 

**Theorem.** In Kleene's logic every formula built from variables with ¬, ∧, ∨ (and →) has the value **maybe** when all variables are maybe. So there are no tautologies, and the constant "yes" cannot be defined.

**Proof** by induction on the formula. A variable is 0 by assumption. If A and B are 0 then −A = 0, MIN(A, B) = 0, MAX(A, B) = 0, and MAX(−A, B) = 0. ∎

(For Łukasiewicz, a → a is a tautology: MIN(1, 1 − a + a) = 1.)

This is not a defect: it says "a purely three-valued reading of a program with unknown inputs cannot assert anything." The excluded middle "a ∨ ¬a" is not a tautology in either logic: for a = 0 it is MAX(0, 0) = 0.

## Functional completeness

**Definition.** A set of operations is *complete* if every function {−1, 0, +1}ⁿ → {−1, 0, +1} can be written as a term in them. Terms use the variables and the operations; the machine has also the three supply rails as **constants**.

**Criterion (Słupecki, 1939).** For three or more values, a set of operations is complete if and only if it generates **all unary functions** (there are 3³ = 27) and some operation that depends on two variables and takes every value. All our binary operations (MIN, MAX, SUM, CONS, ANY, MUL, →) do both, so only the unary functions have to be counted.

The question was decided by computer: for each set, the program starts with the identity function x and repeatedly applies the operations to the functions found so far until nothing new appears, and counts the unary functions. If it finds 27, the set is complete.

| Set of operations | Unary functions found (of 27) | Complete? |
|---|---|---|
| Kleene {¬, MIN, MAX} | 4 | no |
| Kleene + constant +1 | 6 | no |
| Kleene + constant 0 | 9 | no |
| Kleene + all three constants | 11 | no |
| Kleene + ISZ (the gate ISZ) | 12 | no |
| Kleene + cyclic shift ROT (−1→0→1→−1) | 27 | **yes** |
| Łukasiewicz {¬, →} | 12 | no |
| Łukasiewicz + constant 0 | 27 | **yes** |
| {STI, NTI, PTI, MIN, MAX} | 12 | no |
| {STI, NTI, PTI, MIN, MAX} + constants | 27 | **yes** |
| {NTI, PTI, MIN, MAX, SUM} | 27 | **yes** |
| {NTI, PTI, CONS} | 27 | **yes** |
| {NTI, PTI, ANY} | 27 | **yes** |
| {SUM, MUL} (a field GF(3)) | 9 | no |
| {SUM, MUL} + constants | 27 | **yes** |

Counting the two-variable functions as well: Kleene's three operations generate **82** of the 19,683; with the constant +1, 84; with the constant 0, 195; Łukasiewicz's ¬ and → generate **3,888**. (Computed by closure, as above, on the 19,683 functions of two variables.)

What the table says:

1. **The machine's "natural" gates are not complete without constants.** STI, NTI, PTI, MIN, MAX generate only 12 unary functions. With the rails (constants −1, 0, +1) that every board has, they are complete.
2. **The library as a whole is complete**, since it contains SUM, CONS, ANY and MUL. Even {NTI, PTI, CONS} alone is.
3. **Łukasiewicz's logic needs the constant "maybe"** (Słupecki added a one-place operator for this purpose in 1936; the program confirms that "Łukasiewicz + constant 0" is complete).
4. **Kleene's logic stays incomplete even with all three constants.** The reason is a second invariant: call 0 ("maybe") *less informed* than −1 and +1, and write x ⊑ y if x = 0 or x = y. Every Kleene operation (¬, MIN, MAX) and every constant is **monotone** for ⊑: if the inputs become better informed, the output does not lose information. Monotonicity is preserved by composition, so every Kleene term is monotone. A unary monotone function f must satisfy: if f(0) = ±1 then f(1) = f(−1) = f(0), so f is constant; and if f(0) = 0, then f(1) and f(−1) are free (9 functions). That makes 9 + 2 = **11** monotone unary functions, which is exactly what the program found for "Kleene + all three constants". The gate ISZ is not monotone (ISZ(0) = +1 but ISZ(1) = −1), which is why adding it leaves the Kleene world.

### Why the first line of the table is 4

The unary functions generated from x by ¬, MIN, MAX are x, −x, MIN(x, −x) = −|x| and MAX(x, −x) = |x|, and nothing else (for example MIN(x, |x|) = x ∧ |x|: for x = 1 it is 1, for x = −1 it is −1, for x = 0 it is 0, which is x again). All four map 0 to 0, as the first invariance theorem says. There is no constant function, no NTI and no PTI among them. ∎

## The polynomial view

A function on {−1, 0, 1} is a function on the field GF(3) = {0, 1, 2} with −1 = 2. **Every function on a finite field is a polynomial** (Lagrange interpolation), of degree at most 2 in each variable. So {SUM, MUL} with constants is complete: SUM is x + y and MUL is x · y.

The program solved the interpolation for each gate of the machine. All are polynomials modulo 3:

| Gate | Polynomial mod 3 |
|---|---|
| STI(x) | −x |
| NTI(x) | x² − x − 1 |
| PTI(x) | −x² − x + 1 |
| SUM(x, y) | x + y |
| MUL(x, y) | x · y |
| CONS(x, y) | −xy(x + y) = −x²y − xy² |
| ANY(x, y) | (x + y)(1 + xy) = x + y + x²y + xy² |
| MIN(x, y) | −x − y + x² + y² − xy − x²y² |
| MAX(x, y) | −x − y − x² − y² + xy + x²y² |

Check one by hand: CONS(1, 1) = −1·1·(2) = −2 ≡ 1 ✓ (CONS(1,1) = 1). CONS(1, −1) = −(1)(−1)(0) = 0 ✓. ANY(1, 0) = (1)(1 + 0) = 1 ✓; ANY(1, −1) = (0)(…) = 0 ✓.

The half adder identity a + b = SUM(a, b) + 3 · CONS(a, b) (chapter 4) says that the carry of adding two balanced digits is the polynomial CONS(x, y) = −xy(x + y) mod 3.

## Exercises

1. (College) Compute a → b in Kleene's and Łukasiewicz's logic for (a, b) = (0, 0), (0, −1), (1, 0).
2. (College) Show that in Kleene's logic the formula a ∨ ¬a is maybe when a is maybe, and that a ∧ ¬a is maybe too.
3. (College) Show that MIN(x, −x) = −|x| and MAX(x, −x) = |x| for x ∈ {−1, 0, 1}.
4. (Advanced) By the Theorem of this chapter no Kleene term is the constant "yes". Show that the cyclic shift ROT changes this, by building a term that is constantly yes. (ROT(−1) = 0, ROT(0) = 1, ROT(1) = −1.)
5. (Advanced) Compute the polynomial of ISZ (+1 if x = 0 and −1 otherwise).
6. (Advanced) The machine gate LEAD(HI, LO) = HI if HI ≠ 0, else LO. Is the set {LEAD, STI} complete without constants? Which property do all terms in those two operations share?

## Answers

1. (0, 0): Kleene MAX(0, 0) = 0; Łukasiewicz MIN(1, 1 − 0 + 0) = 1. (0, −1): Kleene MAX(0, −1) = 0; Łukasiewicz MIN(1, 1 − 0 − 1) = 0. (1, 0): Kleene MAX(−1, 0) = 0; Łukasiewicz MIN(1, 1 − 1 + 0) = 0.
2. For a = 0: a ∨ ¬a = MAX(0, 0) = 0 and a ∧ ¬a = MIN(0, 0) = 0.
3. For x = 1: MIN(1, −1) = −1 = −|1|, MAX(1, −1) = 1. For x = −1: the same pair swapped. For x = 0: both 0. ∎
4. For each x the values x, ROT(x), ROT(ROT(x)) are −1, 0, 1 in some order (a 3-cycle). So MAX(x, MAX(ROT(x), ROT(ROT(x)))) = 1 for every x: a constant yes. The terms use only ROT and MAX, no constants. ✓ (the program found the set "Kleene + ROT" complete.)
5. ISZ(x) = 1 for x = 0 and −1 for x = ±1. Try 1 − 2x²·... mod 3: need f(0) = 1, f(1) = f(−1) = −1 ≡ 2. Take f(x) = 1 + x² · α: f(1) = 1 + α = 2 → α = 1: f(x) = x² + 1. Check: x = ±1: 1 + 1 = 2 ≡ −1 ✓; x = 0: 1 ✓. So ISZ(x) = x² + 1.
6. LEAD(x, y) is x if x ≠ 0, else y; STI(x) = −x. Every term in these two operations maps all-zero input to 0 (LEAD(0, 0) = 0, STI(0) = 0), so the constants ±1 are not generated, and the set is not complete without constants. The invariant is the same as Kleene's: "all maybe in, maybe out."
