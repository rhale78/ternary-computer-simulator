# 5. Carry-free addition and adder depth

**Level:** College, with an Advanced section at the end.
**You need:** Part 1, chapter 3 (adding by hand); Part 4, chapter 4 (the full adder, ripple and carry-select); chapter 2 of this part (balanced digits).
**You will have:** a count of how deep an adder must be, a method of addition in which **no carry travels more than one place**, and a method that finds all carries in 5 steps for 18 trits.

## The simple idea

When you add by hand, a carry can run all the way left: in decimal, 99 999 + 1. A ripple adder behaves the same way: each trit waits for the one before. For 18 trits the TERN-1 ripple adder is 37 gate levels deep, and that depth is the speed limit of the whole machine.

There are two ways out.

1. **Guess the carry in advance** (the carry-select adder of Part 4: 14 levels).
2. **Use more digits than needed, so the carry never has to travel** (this chapter).

## What the machine measures

From `docs/hardware/datapath.md` (counted values, not estimates):

| Adder | Gates | Depth (levels) | Longest path |
|---|---|---|---|
| FullAdder, one trit | 5 | 3 | 7.50 ns |
| Ripple(9) | 45 | 19 | 42.52 ns |
| Ripple(18) | 90 | 37 | 82.08 ns |
| Select(9) | 113 | 11 | 28.00 ns |
| Select(18) | 258 | 14 | 45.41 ns |

The ripple depths follow a rule: depth = 2n + 1 (for n = 9: 19; n = 18: 37). The first full adder needs 3 levels; each further trit adds 2 (the carry passes the CONS gate and the ANY gate). The carry-select adder splits 18 trits into blocks 3, 4, 5, 6 and pays for it with 2.9 times the gates (258 against 90).

## A lower bound, informally

If the output trit at position n depends on **all** the input trits below it, and every gate has at most k inputs (here 2 or 3), then the depth must be at least log_k(number of inputs it depends on). For 18 trits, with two-input gates and 2 × 18 inputs, log₂ 36 ≈ 5.2, so at least 6 levels. The carry-select adder has 14 levels and the ripple adder 37, against a bound of 6. The next sections show how to approach the bound.

## Carry-free addition with redundant digits

Allow the digits to be **−2, −1, 0, 1, 2** (five values) in base 3. A number then has many spellings: 1 can be the single digit 1, or the two digits [−2, 1] (low digit first: −2 + 3 = 1). That is called a **redundant** representation (Avizienis, 1961, for the signed-digit idea). The extra room makes the following possible.

**Rule.** For each position i, add the two digits: s_i = x_i + y_i ∈ [−4, 4]. Choose a **transfer** t_i and an **interim sum** w_i so that s_i = 3 t_i + w_i:

| s | −4 | −3 | −2 | −1 | 0 | 1 | 2 | 3 | 4 |
|---|---|---|---|---|---|---|---|---|---|
| t | −1 | −1 | −1 | 0 | 0 | 0 | 1 | 1 | 1 |
| w | −1 | 0 | 1 | −1 | 0 | 1 | −1 | 0 | 1 |

(Computed by the program: t = +1 if s ≥ 2, −1 if s ≤ −2, else 0; w = s − 3t. In every row w is in {−1, 0, 1}.) The result digit is

  z_i = w_i + t_{i−1}.

Since w_i ∈ {−1, 0, 1} and t_{i−1} ∈ {−1, 0, 1}, z_i ∈ [−2, 2]: a legal digit again, **so nothing more has to travel**. Each z_i depends only on x and y at positions i and i−1. The depth does not depend on n.

**Example** (low digit first, so [2, −2, 1] means 2 − 2·3 + 1·9 = 5). Add [2, −2, 1] = 5 and [2, 2, −1] = −1:

| Position | 0 | 1 | 2 | 3 |
|---|---|---|---|---|
| x | 2 | −2 | 1 | 0 |
| y | 2 | 2 | −1 | 0 |
| s | 4 | 0 | 0 | 0 |
| t | 1 | 0 | 0 | 0 |
| w | 1 | 0 | 0 | 0 |
| z = w + t(below) | 1 | 1 | 0 | 0 |

z = [1, 1, 0, 0] = 1 + 3 = 4 = 5 + (−1) ✓.

**Test.** The program added 200,000 random pairs of numbers with 1 to 12 digits in {−2..2}; the value of z equalled x + y every time, no |z_i| exceeded 2 and no |w_i| exceeded 1.

**Proof.** The sum of the values: Σ z_i 3^i = Σ (w_i + t_{i−1}) 3^i = Σ w_i 3^i + Σ t_i 3^{i+1} = Σ (w_i + 3 t_i) 3^i = Σ s_i 3^i = x + y. (One more digit is allowed at the top to hold the last transfer.) ∎

**The price.** (1) Each digit now has five values; with trits you need two trits per digit, or a different hardware cell, and the value is spread over more wires. (2) A number in this form is not the **unique** balanced-ternary numeral of chapter 2, so before it can be compared with another number, or its sign read, it must be converted back, and **that conversion is a carry-propagating addition again**. The gain exists only if many additions come in a row before a conversion, as in the multiplication by repeated addition, or in a long sum.

The TERN-1 does not use redundant digits (its registers hold unique balanced numerals; Part 4, chapter 5). The chapter shows what the design chose against.

## Finding all the carries in 5 steps (carry lookahead)

Without redundant digits, another idea: let every position **compute its carry function** and combine them in a tree. The carry out of one position is a function of the carry in: c_out = g(c_in), where g depends on the two digits of that position. Taking c_out = 1 if a + b + c ≥ 2, −1 if ≤ −2, else 0 (this is the rule of the full adder, checked by chapter 4):

  f_{a,b}(c) = carry(a + b + c), for c ∈ {−1, 0, 1}.

There are only 5 different functions f_{a,b} (the program listed them). Written as the triple (f(−1), f(0), f(1)):

| Triple | Arises for a + b = |
|---|---|
| (−1, −1, 0) | −2 |
| (−1, 0, 0) | −1 |
| (0, 0, 0) | 0 |
| (0, 0, 1) | 1 |
| (0, 1, 1) | 2 |

(Two trits add to at most 2 in size, so no other a + b occurs.) Composing such functions gives functions of the same kind: **the program closed the set under composition and found exactly 7 functions**: the five above and the constants (−1, −1, −1) and (1, 1, 1). So the "carry behaviour" of **any block of trits**, however long, is one of 7 values, which two trits can hold.

Now the carries into all positions are the **prefix compositions** f_i ∘ f_{i−1} ∘ … ∘ f_0 applied to the carry-in. Composition is associative, so the prefixes can be computed in a tree. In the Kogge-Stone scheme the program used, step d (d = 1, 2, 4, 8, 16) combines each position with the one d places below. For n = 18, **5 steps** are needed (⌈log₂ 18⌉ = 5).

**Test.** 100,000 random pairs of 18-trit numbers: the carries from the 5-step prefix computation equalled the carries of the sequential ripple in every position (0 differences); the depth counter printed 5.

So 5 combine steps and then one SUM gate give the answer, each step a small function of two 2-trit values. This is the principle of **carry lookahead** and of the carry-select adder of the TERN-1 as well; the machine's adder trades differently: blocks of growing size and three-way selectors (MUX3) instead of a prefix tree.

Cost, honestly: the prefix tree has about n log₂ n combine cells, each a small table of two 2-trit inputs. This is more wiring than the machine's adder. The program did not count transistors for such a design, and this book does not say that the 5-step adder would be faster on the TERN-1 board: the gate delays measured in `datapath.md` (7.50 ns for a whole full adder) are only valid for the existing cells.

## Exercises

1. (College) Add [2, 2, 2] (= 2 + 6 + 18 = 26) and [2, 2, 2] with the carry-free rule. Show s, t, w and z.
2. (College) Show that the rule fails when digits are only {−1, 0, 1}: find x_i + y_i for which z_i = w_i + t_{i−1} is not a legal digit.
3. (Advanced) Why does the proof not work with the digit set {−1, 0, 1} even though the algebra is the same?
4. (Advanced) Compute the carry function triple for a = 1, b = 1, and for a = 1, b = −1.
5. (Advanced) Compose f_{1,1} (first position) and f_{−1,0} (second position, entered with the carry out of the first). For each carry in c ∈ {−1, 0, 1} give the carry out of the two positions.
6. (Advanced) Show that the ripple depth formula 2n + 1 predicts 37 for n = 18 and that Select(9) at depth 11 is better than Ripple(9) at depth 19 by 8 levels.

## Answers

1. s = [4, 4, 4, 0], t = [1, 1, 1, 0], w = [1, 1, 1, 0], and z = [1, 1 + 1, 1 + 1, 0 + 1] = [1, 2, 2, 1] = 1 + 6 + 18 + 27 = 52 = 26 + 26 ✓ (the program printed z = [1, 2, 2, 1], value 52).
2. With digits {−1, 0, 1}: x_i + y_i = 1 + 1 = 2 gives t = 1, w = −1, then z_i = −1 + t_{i−1}; if t_{i−1} = 1 we get 0: fine; but take s_i = 1 (w = 1) and t_{i−1} = 1: z_i = 2, not a legal digit. So the digit set {−1, 0, 1} is not closed; five values are needed.
3. The sum Σ z_i 3^i = x + y is still true as an equation. What fails is that z_i is outside {−1, 0, 1}, so z is not a numeral of that system. The algebra is the same, the alphabet is too small.
4. a = b = 1: a + b + c = 2 + c: c = −1 → 1 → carry 0; c = 0 → 2 → carry 1; c = 1 → 3 → carry 1. Triple (0, 1, 1). a = 1, b = −1: sum 0 + c = c, carry 0 always: (0, 0, 0).
5. First position (1, 1): (0, 1, 1) for c = (−1, 0, 1). Second position (−1, 0): a + b = −1: triple (−1, 0, 0) for entering carry (−1, 0, 1). Compose: c = −1 → 0 → second function at 0 gives 0; c = 0 → 1 → second function at 1 gives 0; c = 1 → 1 → 0. So the pair of positions has the constant function (0, 0, 0): it absorbs every carry in.
6. 2 · 18 + 1 = 37 ✓; 19 − 11 = 8 ✓ (from the table).
