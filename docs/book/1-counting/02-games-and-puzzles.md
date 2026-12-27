# 2. Games and puzzles on paper

**Level:** Start (age 8 to 11). The last section is for School.
**You need:** chapter 1 (the balance scale and the signs 1, 0, T).
**You will have:** four things to try on your family and friends, and a better feel for why three is a good number to count with.

## Game 1: the four-card trick

Make four cards. Each card has two lists, a **plus list** and a **minus list**. Here they are (you can write them with a pencil on four pieces of paper):

| Card | Plus list | Minus list |
|---|---|---|
| **1** | 1 4 7 10 13 16 19 22 25 28 31 34 37 40 | 2 5 8 11 14 17 20 23 26 29 32 35 38 |
| **3** | 2 3 4 11 12 13 20 21 22 29 30 31 38 39 40 | 5 6 7 14 15 16 23 24 25 32 33 34 |
| **9** | 5 6 7 8 9 10 11 12 13 32 33 34 35 36 37 38 39 40 | 14 15 16 17 18 19 20 21 22 |
| **27** | 14 15 16 17 18 19 20 21 22 23 24 25 26 27 28 29 30 31 32 33 34 35 36 37 38 39 40 | (none) |

**How to play.** Ask a friend to think of a number from 1 to 40, and to **keep it secret**. Show the four cards one at a time. For every card, ask: "Is your number in the **plus** list, the **minus** list, or **not on the card**?"

**How you find the number.** Start with 0. For each card:

* in the plus list: **add** the card's name (1, 3, 9 or 27);
* in the minus list: **subtract** it;
* not on the card: do nothing.

**Example.** The secret number is 17. Card 1: 17 is in the minus list, so subtract 1. Card 3: not on the card. Card 9: minus list, subtract 9. Card 27: plus list, add 27. Total: 27 − 9 − 1 = **17**. 

**Why it works.** The cards are the balance scale: the plus list of the card "9" holds every number for which the 9-weight goes on the right pan, the minus list every number for which it goes on the left. You are asking the three places of one weight. (The numbers on the cards were made by a small program from the table of chapter 1, and a second program checked that all 40 numbers give back themselves.)

## Game 2: the fake coin

You have **27 coins**. They all look the same. One is a **fake**, and the fake is a little **heavier**. You also have a balance scale with two pans and nothing else. Can you find the fake in **three weighings**?

Yes. Here is how.

1. Make three piles of 9. Put pile A on the left pan and pile B on the right.
   * If the left goes down, the fake is in A. If the right goes down, it is in B. If they balance, the fake is in pile C (the one you did not weigh).
2. Now you have 9 coins and know the fake is among them. Make three piles of 3 and do the same.
3. Now 3 coins. Put one on each pan. The heavier one is the fake. If they balance, it is the third coin.

That is three weighings. Every weighing has **three** outcomes: the left goes down, the right goes down, or they balance. Three weighings have 3 × 3 × 3 = 27 outcomes, and there are 27 coins, so each coin has one outcome of its own. The balance does the work of three-way counting.

| Weighings | Coins that you can sort out |
|---|---|
| 1 | 3 |
| 2 | 9 |
| 3 | 27 |
| 4 | 81 |

With a binary choice (a question with only two answers) you would need 5 questions for 27 coins, because two to the power 5 is 32, and 4 questions give only 16. The scale answers three-way.

**Try it** with 9 coins and two weighings. Use coins from your pocket; make one heavier with a piece of sticky tape (put it under the coin) and let a friend hide it.

**Challenge.** What if you don't know whether the fake is heavier or lighter? The puzzle gets much harder. With 12 coins it is known to be solvable in three weighings, but this book does not give the solution. Try it with pencil and paper.

## Game 3: guess the number with three answers

Think of a number from 1 to 27. A friend must find it with **three questions**, and each question has **three answers**.

* Question 1: "Is it in 1 to 9, in 10 to 18, or in 19 to 27?"
* Question 2: the same, but for the three groups of three inside the pile you named.
* Question 3: the same, for single numbers.

In a game with yes and no only, 27 numbers need 5 questions. Here you need 3. The ratio is not a surprise: each answer holds more information. A yes-or-no answer is **one bit**. A three-way answer is a **trit**, and it holds 1.58 bits (that number is the logarithm of 3 to the base 2, explained in Part 6).

## Game 4: counting on your fingers

One hand has five fingers. With two positions per finger (up, down) you can show 2 × 2 × 2 × 2 × 2 = 32 numbers, 0 to 31, and many people count that way.

With three positions per finger (**up** = plus, **half bent** = nothing, **down** = minus) one hand shows 3 × 3 × 3 × 3 × 3 = 243 numbers: every number from −121 to 121, with the thumb as the 1 and the little finger as the 81.

**Try it.** Show 7 (`1T1`: the 9-finger up, the 3-finger down, the 1-finger up; the other two half bent). Show 40 (four fingers up: the 1, 3, 9, 27; the 81 half bent). Show −13. Let a friend guess the number you show, then swap.

## Game 5 (School): which four weights are best?

Take four weights and put them on one pan or the other, as on the balance scale.

| Weights | The biggest apple you can weigh | Recipes for one apple |
|---|---|---|
| 1, 2, 4, 8 | 15 (all four together) | often more than one: 1 is 1, but also 2 − 1 |
| 1, 3, 9, 27 | 40 (all four together) | exactly one for every number from 1 to 40 |

Both sets have four weights. The set 1, 3, 9, 27 reaches 40 and the set 1, 2, 4, 8 only 15, and the second set wastes weighings by giving many recipes for the same number. Each weight in the set of threes is just big enough to fill the gap left by the smaller ones: 1 + 3 + 9 = 13 is the biggest number that the three small weights can reach. The next number, 14, is 27 − 13: the big weight on one pan and all the small ones on the other. Part 6, chapter 2 turns this into a proof.

## Exercises

1. Use the four cards. Your friend's answers are: card 1 plus, card 3 minus, card 9 not on the card, card 27 plus. What was the number?
2. Find the answers of the four cards for the number 31 and check them against the cards.
3. 81 coins, one fake, a scale. How many weighings do you need at the most? Say how the first weighing goes.
4. Count on your fingers: what numbers do these show? (a) the 27-finger up and all others half bent; (b) the 9-finger down, the 3-finger down; the 81 finger up, others half bent.
5. (School) With 5 weighings, how many coins at most? With 7?
6. (School) A binary question has two answers. How many binary questions do you need to find one of 81 coins? How many ternary ones? Which is the ratio?

## Answers

1. 27 − 3 + 1 = 25. (Check: 25 is in the plus list of card 1 and 27, in the minus list of card 3, and not on card 9.)
2. 31 = 27 + 3 + 1: card 1 plus, card 3 plus, card 9 not on the card, card 27 plus. (Check on the cards: 31 is in the plus list of 1 ✓, of 3 ✓, of 27 ✓.)
3. 4 weighings (81 = 3 × 3 × 3 × 3). First weighing: three piles of 27, two of them on the pans.
4. (a) 27. (b) 81 − 9 − 3 = 69.
5. 3⁵ = 243 coins and 3⁷ = 2,187 coins.
6. Binary: 2⁶ = 64 is too few and 2⁷ = 128 is enough, so 7 questions. Ternary: 4. The ratio is 7 / 4 = 1.75, near the 1.58 that the logarithm tells (log₂ 3 = 1.585). 4 trits = 6.34 bits, and 7 bits is the next whole number.
