# Extra lab: one sum, two worlds

**Kind:** Worksheet
**Level:** College.
**Time:** 75 minutes
**You need:** lesson 4 (the datapath) and lesson 10 (ports), the .NET SDK. `tern` stands for `dotnet run --project src/TernarySim.Cli --`.
**You will have:** the same numbers in 18 trits and in 32 bits, a product and a quotient worked out by a ternary and by a binary circuit on the same board, and a list of what each world does better.

This lab belongs to no week. It fits well after week 10, or after week 13, when you have seen the math chip.

Nearly everything on this board counts in base 3. The chip [U27](../../../hardware/binary-chip.md) is the exception: it calculates with 32 bits, as the processor of a PC does. So you can put the two beside each other, with the same clock and the same transistors.

## Part A. Numbers in both worlds (20 minutes)

`code/binary-bits.asm` gives a number to the chip, reads its bits, and lets the chip turn it back. Each bit is shown in one trit: `0` or `+`. Register B has the bits 0 to 15, C the bits 16 to 31.

1. Write 25 as a binary number on paper, and as a balanced ternary number: ______ ______
2. Run `tern run --bare docs/courses/computer-architecture/code/binary-bits.asm`. Compare rows A and B with your paper: ______
3. Set `N` to 100 and then to -1. Write down B and C for -1: ______ Why are there so many ones? ______
4. Set `N` to -25. To turn 25 into -25, what happens to the trits? And to the bits? ______ ______
5. The chip needs 18 steps to take a number in and 32 to give it back. Where do these two numbers come from? ______

## Part B. A product (20 minutes)

`code/two-worlds.asm` multiplies 1234 by -567 twice. The result of the processor is in A, that of the chip in B. Y counts the cycles of the processor, D those of the chip with its waiting loop, and C the whole way: two numbers in, the product, one number out.

6. Run it: A = ______ B = ______ Y = ______ D = ______ C = ______
7. The processor's multiplier takes one step for each trit, the chip one for each bit. How many steps each? ______ ______ What can one step do with a trit that it cannot do with a bit? ______
8. Try 20,000 times 9,000 and then 20,000 times 10,000. In the second case both results are wrong, and they are the same number. What is the largest number in a word of 18 trits? ______ And in 32 bits? ______ Was the product *in the chip* wrong? ______ Where did it go wrong? ______
9. Try 65,536 times 65,536. B = ______ Explain it with powers of 2: ______ Where is the rest of the product? ______

## Part C. A quotient, and a surprise (20 minutes)

Set `ORDER` to 8, and change `MUL A, B` to `DIV A, B`.

10. Divide 1000 by 24 and 20 by 3: ______ ______
11. Now divide -20 by 3. A = ______ B = ______
12. The chip is not broken. It has read the bits of -20 as a number without a sign. Which number is that? ______ Divide it by 3, rounded down: ______ (Turning that into a word of 18 trits makes the strange number in B: it is too large by several times 387,420,489.)
13. What would a binary processor have to do before and after this division to get the sign right? ______ Does the ternary divider need that? Why not? ______

## Part D. Which is better? (15 minutes)

14. Fill in, from your measurements and from the table in [the page of the chip](../../../hardware/binary-chip.md#a-product-and-a-quotient):

| | 18 trits | 32 bits |
|---|---|---|
| largest number | | |
| steps for a product | | |
| flip-flops for the three registers | | |
| a rule for the sign? | | |
| exclusive or of two numbers | | |

15. Your table does not prove that ternary is better. Name one thing that it leaves out. (Hint: what does a flip-flop for a trit cost in transistors, and what one for a bit?) ______
16. Files from other computers have checksums in 32 bits. Why is that a better reason for U27 than faster products? ______

## Look at it

In the explorer, open `U27`, then `sum/low`. The row called `place` makes one trit out of each pair of bits: does a carry stop here, go on, or begin? Beside it, open `number/double_and_add`, which adds 18 trits one after the other. Which of the two adders has more rows of gates between the first and the last place?

## Hand in

Parts A to D.
