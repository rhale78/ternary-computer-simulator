# Week 3: The form of the data

**Kind:** Slides
**Level:** School and College.
**Time:** 90 minutes

The same steps can be cheap or expensive. It depends on how the numbers are kept. This week the checksum goes from 3717.5 to 31.2 cycles for each byte.

> **Notes.** Lab: [Lab 3](../labs/03-the-form-of-the-data.md). Reading: [One job on six levels](../../../book/6-deep/14-one-job-on-six-levels.md). The program is [crc.c](../code/crc.c).

## What a checksum is

A checksum is a short number made from a long piece of data. Change one byte of the data and the number changes. ZIP and PNG files use CRC-32, which is 32 bits long.

The recipe, for each byte: mix the byte into the sum, then eight times: move the sum one bit to the right, and if a 1 fell out, flip certain bits.

> **Notes.** "Mix in" and "flip" are both exclusive or (xor): where the two bits differ the result is 1.

## Level 1: as in the textbook

The TERN-1 does not have 32 bits. Its words are 18 trits, and a trit has three values: -1, 0, +1. So level 1 uses a library for numbers of 32 bits, kept in two words.

Every shift and every xor is a function call that does a lot of translating.

| Level | cycles for each byte |
|---|---|
| 1 textbook, a library for 32 bits | 3717.5 |

## Level 2: one bit in each trit

Keep the number differently: each bit in its own trit, with the value 0 or 1. A word of 18 trits holds 16 bits easily.

| Operation | in this form |
|---|---|
| shift right | 1 instruction |
| exclusive or | 2 instructions |

The **steps are the same** as in level 1. Only the form of the data changed.

| Level | cycles for each byte |
|---|---|
| 1 textbook, a library for 32 bits | 3717.5 |
| 2 one bit in each trit | 210.5 |

A factor of 17.7.

> **Notes.** The translation into this form is `bits(...)`, and back is `bits_int(...)`. It happens at the start and at the end, and once for each byte of data. Pay for a good form once, use it many times.

## Level 3: a table

Eight small steps depend only on one byte. So work out all 256 answers once, and then look them up.

```c
low = low ^ crc_coded[data[i]] | 0;
upper = low >> 8;                      /* the 8 bits that stay */
t = crc_table[low - (upper << 8)];     /* chosen by the 8 that leave */
```

| Level | cycles for each byte |
|---|---|
| 1 textbook, a library for 32 bits | 3717.5 |
| 2 one bit in each trit | 210.5 |
| 3 a table | 31.2 |

This time the **method** changed. Factor 6.7.

> **Stop here if you like.** Form of data and better method: you have seen both. Next comes the price of the table, and a story about a number that was slow to read.

## A table has a price

Making the table costs 215.1 cycles for each of its 256 entries, 55,085 cycles in all, once.

Each byte then saves 210.5 - 31.2 cycles. So the table pays from about **307 bytes** on:

55,085 / (210.5 - 31.2)

For 100 bytes, level 2 is faster than level 3 with its table.

## An odd table

```c
int crc_table[3281][2];      /* most places stay empty */
```

A byte in our form is a number made of trits that are 0 or 1. The largest is all eight at 1, which as a ternary number is 3280. So the table has 3281 places and uses 256 of them.

It wastes memory to save a translation at each byte.

> **Notes.** Advanced part. A smaller table would need the byte back as a normal number first. Memory against time is a trade you meet again and again.

## A slow number

Reading the text `3.14159` into a floating point number took 30,055 cycles. Why so long?

The numbers in that code had room for **16 pieces**. Three pieces were in use. The loops walked over all 16, every time.

| `atof("3.14159")` | cycles |
|---|---|
| before | 30,055 |
| after | 9,700 |

No clever trick. The loops now look only at the pieces that are in use.

> **Notes.** This was found by measuring first and then reading the code. The measurement said where to read. Reading said why.

## Three questions about your data

1. In what form do the common operations cost least?
2. Is something calculated again and again that could be stored?
3. Does a loop walk over room that holds nothing?

> **Compare with binary.** A binary computer has level 2 for free: a word already is 32 bits in a row, shift and xor are single instructions. Level 3, the table, is used there too.

## What you can do now

- say the difference between changing the form of data and changing the method
- work out from which size a table pays
- look for loops that walk over empty room

Next week: what the compiler already does, so that you do not do it by hand.
