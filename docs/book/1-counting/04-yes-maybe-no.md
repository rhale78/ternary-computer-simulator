# 4. Yes, maybe, no

**Level:** Start (age 8 to 11) for the first four sections; School (12 to 17) for the rest.
**You need:** chapter 1 (the three signs).
**You will have:** a three-valued way of thinking, with the little tables the machine uses for "and", "or" and "not", and the one question that the machine can answer with a single instruction: *less, equal or more?*

## Three answers

In a quiz, a question is answered with **yes** or **no**. In real life there is often a third answer:

| Question | Yes | Maybe | No |
|---|---|---|---|
| Is it raining? | I see the rain | I'm inside and can't tell | I see the dry street |
| Did the post arrive? | It's in the box | I haven't looked | The box is empty |
| Is the light on? | I see the light | The room is dark and I can't see | The switch is off |

The machine uses three values for this. We write them with the same three signs as the numbers:

| Value | Sign | Meaning |
|---|---|---|
| **no** | `T` (minus) | surely not |
| **maybe** | `0` (nothing) | I don't know |
| **yes** | `1` (plus) | surely |

The order is the order of the scale: **no** < **maybe** < **yes**, as −1 < 0 < +1.

> **Stop here if you like.** A thing can be yes, no or maybe. That is the whole idea. The rest is to use it.

## "Not"

**Not** turns a statement around.

| It is | Not it |
|---|---|
| yes | no |
| maybe | maybe |
| no | yes |

This is the same thing as turning every sign around in chapter 3: 1 becomes T, T becomes 1, 0 stays. If you don't know whether it is raining, you also don't know whether it is *not* raining.

## "And": the weakest link

"I'll go to the park if it is sunny **and** my friend comes." For you to go for sure, **both** must be sure. If one of them is "maybe", you have a "maybe". If one is a "no", you won't go. The answer of "and" is **the weaker one** of the two answers: the **minimum**.

| and | no | maybe | yes |
|---|---|---|---|
| **no** | no | no | no |
| **maybe** | no | maybe | maybe |
| **yes** | no | maybe | yes |

## "Or": the stronger one

"We can have pizza **or** pasta." If either is surely on offer, the answer is yes. If one is "maybe" and the other is "no", you get "maybe". The answer of "or" is **the stronger one**: the **maximum**.

| or | no | maybe | yes |
|---|---|---|---|
| **no** | no | maybe | yes |
| **maybe** | maybe | maybe | yes |
| **yes** | yes | yes | yes |

Notice something in the tables: **no and anything is no. yes or anything is yes.** A "maybe" can't change a sure thing.

## A game to play

Take 3 cards each of three colours: red for no, white for maybe, green for yes. Lay one card of any colour in front of you and another in front of your friend.

* **Call "and":** the player with the *weaker* colour wins the round (order: red < white < green).
* **Call "or":** the player with the *stronger* colour wins.
* **Call "not":** flip every card: red becomes green, green becomes red, white stays.

After a few rounds, ask: *"I have white. I call 'or'. What can my friend do to win?"* Only green. 

## The rules you can check (School)

The rules of ordinary logic still work, with a few changes. They can be checked by trying all the cases, and they were checked this way by a small program, over every case:

| Rule | Says | True for three values? |
|---|---|---|
| double not | not (not A) = A | yes |
| de Morgan | not (A and B) = (not A) or (not B) | yes |
| de Morgan | not (A or B) = (not A) and (not B) | yes |
| sharing | A and (B or C) = (A and B) or (A and C) | yes |
| sharing | A or (B and C) = (A or B) and (A or C) | yes |
| **excluded middle** | A or (not A) is always yes | **no**: for A = maybe it is maybe |

The last row is the big difference. In two-valued logic "it rains or it doesn't" is always true. With "maybe", it can be maybe. That is the price, and also the point, of having a third answer: it is honest about not knowing. Part 6, chapter 3 explains this properly.

## The question of three answers: less, equal or more

Take two numbers and ask: *is the first less than, equal to, or more than the second?* There are three answers, so it fits one sign. Subtract, and take the **sign** of the answer:

| 7 − 12 | 5 − 5 | 12 − 7 |
|---|---|---|
| −5 | 0 | 5 |
| sign: **T** (less) | sign: **0** (equal) | sign: **1** (more) |

So **less, equal, more** is **T, 0, 1**. Two-valued machines need two steps for this (first "equal?", then "bigger?"). The TERN-1 does it in one: the instruction `CMP` compares and leaves the sign in a flag, and the instruction `BR3` (a "three-way branch") goes to one of *three* places, according to the sign. You can see it work in Part 4, chapter 9.

And the instruction `SGN` turns any number into the sign of that number in one step: it gives −1, 0 or +1. In the real run of Part 4, chapter 5, `SGN X, D` with D = −42 made X equal to −1.

## Three-valued thinking in the real world

* **Databases.** The language SQL has the third value *unknown* (it appears as NULL) and uses "and", "or" and "not" with tables of the same kind.
* **Voting:** for, abstain, against.

Not every thing with three states is a three-valued logic; the point is that "and", "or" and "not" have a clear answer when one of the parts is unknown.

## Exercises

1. What is "no and maybe"? "maybe or yes"? "not maybe"?
2. Use the tables: (yes and maybe) or no.
3. Use the tables and "not": not (maybe and yes).
4. Fill in what is missing: "A and B is yes" only if ______.
5. (School) Show with the tables that not (maybe or no) = (not maybe) and (not no).
6. (School) Find A and B so that "A or (not A)" is **not** yes. How many such A are there?
7. (School) A number n is compared with 100. The sign of n − 100 is `T` for n = 60. Which three numbers n give `T`, `0`, `1`?

## Answers

1. no; yes; maybe.
2. (yes and maybe) = maybe; maybe or no = maybe. Answer: maybe.
3. (maybe and yes) = maybe; not maybe = maybe. Answer: maybe.
4. A and B is yes only if A is yes **and** B is yes.
5. maybe or no = maybe, and not maybe = maybe: the left side is maybe. (not maybe) and (not no) = maybe and yes = maybe. Both are maybe ✓.
6. A = maybe. Then not A = maybe, and "maybe or maybe" is maybe, which is not yes. For A = yes or A = no the statement is yes. So there is exactly one such A.
7. n = 60 gives `T`; n = 100 gives `0`; n = 150 gives `1` (any n below 100 gives `T`, above gives `1`).
