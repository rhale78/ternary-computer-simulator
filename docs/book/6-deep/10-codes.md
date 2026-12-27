# 10. Check codes and error-correcting codes over three symbols

**Level:** College for the checks of the machine, Advanced for the theory, Research for the open parts.
**You need:** Part 4, chapter 12 (the serial line and the network frame); chapter 2 of this part (balanced numerals); the idea of a remainder.
**You will have:** what the two checks of the TERN-1 can and cannot catch, with proofs; the famous ternary Golay code built and tested; and an honest list of what the machine does *not* do.

## The simple idea

Wires make mistakes. A trit that should be + arrives as 0. A **check** is extra trits sent along so that the receiver can see that something is wrong. A **correcting code** has enough extra trits to say *which* trit is wrong and repair it. More extra trits give more safety and cost more time.

## Check 1: the check trit of the serial line

Source: [docs/hardware/serial.md](../../hardware/serial.md). A character is 12 trit times: start, nine data trits, one check trit, stop. The check trit is chosen so that **the sum of the nine data trits and the check trit is 0 modulo 3**. For tryte 5 (`1TT` in the documentation) the data trits are T T 1 0 0 0 0 0 0, their sum is −1, so the check trit is +1.

Two more examples (computed): the tryte 100 has the trits (lowest first) 1 0 T 1 1 0 0 0 0, sum 2, check trit +1 (2 + 1 = 3 ≡ 0); the tryte 777 has the trits 0 1 T T 1 0 1 0 0, sum 1, check trit −1.

**What it catches.** Any **single** wrong trit: if one of the ten trits changes by d (d = ±1, in the mod-3 sense), the sum changes by d, which is not 0. This includes an error in the check trit itself.

**What it misses.** Any error that leaves the sum alone: two trits change by +1 and −1 (a **swap** of two unequal trits is one such), or three trits all change by the same step (+1 each: the sum changes by 3 ≡ 0). A random garbled character passes with probability 1/3. The check is a code with 10 trits, 9 of data, and **minimum distance 2** (two different words differ in at least two places): it can detect one error and correct none.

## Check 2: the network frame

Source: [docs/hardware/network.md](../../hardware/network.md) and `src/TernarySim.Machine/Devices/NetworkPort.cs` (`NextCheck`, `CheckOf`). A frame is up to 363 trytes and one check tryte, made by the chip. The check is nine flip-flops. The documentation says: "the remainder of a division by x⁹ − x⁴ + 1, counted modulo 3".

### What the circuit computes, exactly

Write the register as a polynomial R(x) = c₀ + c₁x + … + c₈x⁸ over the field GF(3), and let p(x) = x⁹ − x⁴ + 1. For each incoming trit t, the program of the machine does:

1. `last` = c₈; `back` = last + t (mod 3, balanced);
2. shift all trits up one place (c₈ falls out);
3. if `back` ≠ 0: new c₀ = −back, new c₄ = (old c₃) + back.

That is R ← x·R + t·x⁹ (mod p), because x⁹ ≡ x⁴ − 1 modulo p: the trit that falls out and the new trit are added, and the sum is fed back at positions 0 (with a minus) and 4. **I checked this equality by computer on 2,000 random trit sequences** (register against the polynomial model: always equal).

The register starts at 1. After n trits t₁ … t_n, so

  R = xⁿ + x⁹ · M(x) (mod p), where M(x) = t₁xⁿ⁻¹ + t₂xⁿ⁻² + … + t_n.

The sender appends the register, signs turned round, as the check tryte. The receiver runs frame and check through the same register and must find **all nine trits 0**.

### A real value, checked against the machine

I ported the circuit rule to JavaScript (`tools/book-models/network-check.mjs`) and compared it with `NetworkPort.CheckOf`, run from a throwaway C# program on the same source tree. The six frames give the same check tryte in both:

| Frame (trytes) | Check tryte |
|---|---|
| 2, 1, 100, −100, 9841, −9841, 0 | 5,089 |
| 0, 1 | −6,402 |
| 0, 1, 0 | 7,034 |
| 0, 1, 1 | 7,284 |
| 0, 1, 5 | 8,971 |
| 3, 7, 1234, −4321, 77 | 6,890 |

For the six frames, appending the check and running everything through `CheckOf` gave **0** (the receiver's rule).

The check tryte 5,089 has the trits 1T100T111 (highest first): the first row of the table is the frame of the test `A_frame_goes_from_the_memory_of_one_machine_into_that_of_another` in `NetworkPortTests.cs`, after the chip has written its own station number (1) into tryte 1.

### What the polynomial tells us

The polynomial p(x) = x⁹ − x⁴ + 1 was tested by computer:

| Property | Result | Consequence |
|---|---|---|
| Order of x modulo p | the order of x modulo p is **19,682 = 3⁹ − 1** | p is *primitive*: the longest possible period |
| p is irreducible | gcd(p, x³ − x) = 1, gcd(p, x²⁷ − x) = 1 and x^(3⁹) ≡ x (mod p), so every factor has degree 9 | no shorter hidden pattern |
| Two wrong trits | no multiple of p with exactly two non-zero terms and degree below 3,285. The first one has degree 9,841: x⁹⁸⁴¹ + 1, because x⁹⁸⁴¹ ≡ −1 (half of the order) | **every double error is caught** in a frame of 364 trytes (3,276 trits) |
| Three wrong trits | p itself has three terms (x⁹ − x⁴ + 1) | some triple errors are **not** caught: the error pattern "1 at place i + 9, −1 at place i + 4, 1 at place i" |

**Theorem (bursts).** Every error confined to 9 consecutive trits is detected.
*Proof.* Such an error is e(x) = xᵏ · b(x) with b non-zero of degree ≤ 8. The check fails to notice an error exactly when p divides e(x). Since p is irreducible and does not divide xᵏ (p(0) = 1 ≠ 0), p would have to divide b, which has a smaller degree than p and is not 0. Impossible. ∎

**Chance of an undetected random garbling.** For a long random error, one in 3⁹ = 19,683 passes: 5.1 × 10⁻⁵.

The minimum distance of this code on frames of up to 3,276 trits is exactly **3**: no pair of errors escapes, a triple can. A code of distance 3 can *correct* one error in principle, but the machine's chip only detects, and counts a bad frame in the ERRORS register, port 112 ("damaged"; `network.md`).

**Comparison.**

| | Serial check trit | Frame check |
|---|---|---|
| Extra trits | 1 per 9 (11 %) | 9 per frame, 0.3 % of a full frame |
| Single errors | all caught | all caught |
| Double errors | not all | all caught when the two wrong trits are less than 9,841 trit places apart (x⁹⁸⁴¹ ≡ −1 modulo p, so two equal errors 9,841 places apart cancel); a frame has 3,285 at most |
| Bursts | no | all ≤ 9 trits |
| Random garbling passes | 1/3 | 1/19,683 |

## Correcting codes

### Hamming bound and perfect codes

A code of length n over 3 symbols with M words that corrects t errors needs the balls of radius t around the words not to overlap. A ball has V = Σ C(n, i) 2ⁱ (i = 0 … t) words. So M · V ≤ 3ⁿ. A code that meets this with equality is **perfect**.

For t = 1, length n = (3^r − 1) / 2 gives the **ternary Hamming code**, of length 13 for r = 3: 3¹⁰ words, and 3¹⁰ × (1 + 2 × 13) = 3¹⁰ × 27 = 3¹³ ✓ (computed). Its parity-check matrix has as columns one non-zero vector of GF(3)³ for each of the 13 directions. For r = 2, n = 4: the **tetracode**, 9 words of length 4, minimum weight 3, corrects one error, 9 × (1 + 8) = 81 = 3⁴: perfect. Exercise 5 lists its nine words and decodes one received word.

### The ternary Golay code

The code of length 11 with 3⁶ = 729 words that corrects **two** errors. Everything below was computed.

**Construction.** The polynomial g(x) = x⁵ − x³ + x² − x − 1 over GF(3) divides x¹¹ − 1 (the program found exactly two degree-5 factors, this and x⁵ + x⁴ − x³ + x² − 1, and either works). The code is all multiples of g of degree < 11: the message m(x) of degree < 6 is sent as m(x) · g(x). That makes 3⁶ = 729 words.

**Measured properties.**

| Property | Value |
|---|---|
| Length, size, rate | 11 trits, 729 words (6 data trits), rate 6/11 |
| Weight distribution (weight: number of words) | 0: 1, 5: 132, 6: 132, 8: 330, 9: 110, 11: 24 |
| Minimum distance | **5**: corrects any 2 wrong trits |
| Errors of weight ≤ 2 | 1 + 2·11 + 4·55 = **243 = 3⁵** of them, and the program found **243 different syndromes**: every pattern of up to two errors has its own syndrome |
| So the code is | **perfect**: 729 × 243 = 3¹¹ ; every received word is within distance 2 of exactly one codeword |

**An example, run by the program.** The message 1 + x (coefficients 1, 1, 0, 0, 0, 0) is sent as the word with trits c₀ … c₁₀ = T 1 0 0 T 1 1 0 0 0 0 (that is, the polynomial g · (1 + x)). Two trits go wrong: c₃ gains +1 and c₉ gains −1, and the receiver gets T 1 0 1 T 1 1 0 0 T 0. The syndrome (the remainder of the received polynomial modulo g) identifies the error pattern "+1 at place 3, −1 at place 9" by table lookup, subtracting it gives the sent word: **corrected**.

**The extended code.** Adding one trit that makes the sum of all trits 0 gives a code of length 12 with the weights 0: 1, 6: 264, 9: 440, 12: 24. The minimum distance is 6, and the code is **self-dual** (it is its own orthogonal complement: every pair of its rows has dot product 0, and 6 = 12/2). It is the object that Golay's name is attached to in most books.

The story told in the literature: the ternary code of length 11 first appeared in the Finnish football-pool tables (win, draw or loss are three symbols, and a bettor wants a set of tickets that always has one with at most 2 wrong guesses of 11 matches), found by Juhani Virtakallio in 1947, and Marcel Golay published it in 1949 in a one-page note, together with the binary Golay code. Both dates and the magazine, *Veikkaaja*, are in [Wikipedia, Ternary Golay code](https://en.wikipedia.org/wiki/Ternary_Golay_code) and in the [Error Correction Zoo](https://errorcorrectionzoo.org/c/ternary_golay).

### What the TERN-1 does not do

- It has no correcting code in hardware. The serial line detects single errors; the network detects frames with errors and counts them; both stop there.
- Memory, disk and the buses carry no check trits (the pages I read describe none).
- What a correcting code would cost: a Golay encoder for a tryte-sized data word would need 6 data trits per 11, so a tryte of 9 data trits would be 2 code words (12 data trits, 3 spare) or a shortened code. This is a design exercise, not a statement about the machine.

## Exercises

1. (College) Find the serial check trit of the tryte 0 1 T 0 0 0 0 0 0 (lowest trit first). What is the check trit for 9,841 (all trits +)?
2. (College) Show that two errors can escape the serial check, with a concrete example.
3. (College) How many different 9-trit characters are there? How many words does the serial code have, counting the check trit?
4. (Advanced) Prove that the frame check catches every single wrong trit. (Hint: p(x) does not divide ±xᵏ.)
5. (Advanced) The tetracode has the generator rows (1, 0, 1, 1) and (0, 1, 1, −1). List its nine words. Confirm the minimum weight is 3, and decode (1, 1, 1, 1) — which is not a codeword.
6. (Advanced) Prove the Hamming bound inequality for the ternary Golay code: with t = 2 and n = 11, show that 3⁶ · 243 = 3¹¹.
7. (Research-flavoured) The frame check has distance 3. Which design change would give it the power to correct one trit, and what would it cost in time? (Hint: syndromes of single errors are the 2 × 3,276 residues of ±xᵏ.)

## Answers

1. Data trits sum: 0 + 1 − 1 = 0, so the check trit is 0. For 9,841 all nine trits are +1: sum 9 ≡ 0, so the check trit is 0.
2. The tryte 5 has data trits T T 1 0 0 0 0 0 0. Swap the first and the third: 1 T T 0 0 0 0 0 0. The sum is the same, so the check trit does not change, and the receiver sees a different character with a correct check.
3. 3⁹ = 19,683 characters. With the check trit the code has 19,683 words in 3¹⁰ = 59,049 possible patterns: one in three patterns is a word.
4. A single error is e(x) = ±xᵏ. p(x) divides it only if p divides xᵏ; but p(0) = 1 ≠ 0, so x does not divide p, and since p is irreducible of degree 9 (and xᵏ has only the factor x), p does not divide xᵏ. So the remainder is non-zero. ∎
5. The words are a·(1, 0, 1, 1) + b·(0, 1, 1, −1) for a, b ∈ {−1, 0, 1}: (0,0,0,0); (0,1,1,−1); (0,−1,−1,1); (1,0,1,1); (1,1,−1,0); (1,−1,0,−1); (−1,0,−1,−1); (−1,1,0,1); (−1,−1,1,0). The smallest non-zero weight is 3. The received word (1,1,1,1) differs from (1,0,1,1) in one place and from every other word in at least 2; so it is decoded to (1,0,1,1).
6. 729 = 3⁶ and 243 = 1 + 2 · 11 + 4 · 55 = 1 + 22 + 220; and 3⁶ · 3⁵ = 3¹¹. The size 243 = 3⁵ also equals the number of possible remainders modulo g of degree < 5, so each syndrome belongs to exactly one error pattern of weight ≤ 2.
7. Keep a table (or compute) the residue of ±xᵏ for k = 0 … 3,275 (6,552 residues, one per single-trit error). After the frame the register holds the syndrome; if it is non-zero and in the table, subtract that error. All residues are distinct: ±xᵏ = ±xʲ would need x^(k−j) = ±1, and the smallest such exponent is 9,841 (half of the order 19,682, where x⁹⁸⁴¹ = −1), far more than 3,276. The cost: a table of 6,552 nine-trit entries in hardware or software; the risk: triple errors (distance 3) are mistaken for single ones, so correcting one trit gives up the double-error detection that the chip has now.
