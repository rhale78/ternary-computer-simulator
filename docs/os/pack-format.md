# The format of PACK archives

`PACK` (`os/bin/pack`) puts files into one archive, `NAME.PAK`, and makes them smaller. This page says what is in such a file, exactly enough to write another program that reads it. A test does that: `PackTests.cs` has a reader in C# that was written from this page.

Everything is trytes. A **word** is two trytes, the low one first. A **trit stream** is a row of trytes whose highest trit comes first.

## The file

```
'T' 'P' 1        signature and version
member ...
'E'  word: number of members  word: sum of the three trytes before it
```

An archive without the `E` part is not complete.

| Member | Trytes |
|---|---|
| kind | 1: `F` a file, `D` a directory |
| length of the name | 1: 1 to 161 |
| name | the path below the directory where it is taken out, parts divided by `\` |
| attributes | 1: as in a [directory entry](file-system.md#directories) |
| date, time | 2 words: `YYYYMMDD`, `HHMMSS`. `PACK L` shows them; TernDOS has no call that gives a file an old date, so a file that is taken out has the date of that moment |
| sum | 1 word, over everything from the kind to the time |

Behind the head of a file comes its content, in **blocks** of at most 39,366 trytes (2 · 3⁹):

| Block | Trytes |
|---|---|
| kind | 1: `S` stored as it is, `Z` packed |
| length | word: trytes of the file |
| packed length | word: trytes that follow here; for `S` the same number |
| data | |

After the last block stand a `C` and a word: the sum over the whole content of the file. An empty file has no block, only the `C` part. A block that would not get shorter is stored.

## The sum

It is a cyclic redundancy check, with trits where the usual one has bits. The data is taken as a polynomial with the coefficients T, 0 and 1, and the sum is the rest of its division by x¹⁸ − R(x), where R is `0t110TT0T10100T01T11`. Adding two such polynomials is adding without carry, the operator `^` of Tern C.

```c
sum = 1;
for every tryte t {
    sum = sum ^ t << 9;
    nine times { out = highest trit of sum;  sum = sum << 1;  sum = sum ^ out * R; }
}
```

R was chosen (by a search with a computer) so that the powers of x go through all 3¹⁸ − 1 rests before they repeat. Hence a single wrong trit, two wrong trits less than 21 million trytes apart, and any damage within 18 trits in a row always change the sum. `PACK` works with three trits at a time and a table of 27 words.

## Packed blocks

The method is the one most archivers use, repetitions (LZ77) and Huffman codes. The codes have **three branches at every fork**: a code is a row of trits, not of bits.

**Cutting.** The block is cut into pieces: a single tryte, or a repetition of 3 to 730 trytes that stood 1 to 19,682 trytes earlier in the same block. A repetition may reach into itself: distance 1, length 100 is one tryte a hundred times.

**Alphabets.** There are three, each with its own tree:

| Tree | Symbols | Meaning |
|---|---|---|
| main | 0 .. 242 | the tryte symbol − 121. All of ASCII but five characters is here |
| | 243 .. 323 | another tryte: its upper four trits are symbol − 283, and a symbol of the tree *low* follows. Trits of machine code are not alike in the upper and the lower part |
| | 324 .. 355 | a repetition; number code of length − 2 with the symbols from 324 on; then its distance follows |
| low | 0 .. 242 | the lower five trits, symbol − 121 |
| far | 0 .. 49 | number code of the distance |

**Number code.** For numbers from 1 on. 1 and 2 have the symbols 0 and 1. The numbers from 3ᵏ to 3ᵏ⁺¹ − 1 (k ≥ 1) are cut into six equal ranges of s = 3ᵏ⁻¹ numbers, with the symbols 2 + 6(k − 1) and the five after it. Then k − 1 trits follow that say which number of the range it is, counted from the middle: value − first of the range − (s − 1) / 2, a balanced number.

**Codes.** Only the length of each code is stored, 1 to 8 trits, or 0 for a symbol that does not occur. The codes follow from the lengths: go through the lengths from 1 to 8 and for each through the symbols in rising order, and count: the first code is 0, each next one is larger by one, and going to the next length multiplies by 3. Such a number, written with as many digits 0, 1, 2 as its length, is the code; the digits stand in the stream as T, 0, 1.

**The stream** of a packed block:

1. the lengths for the trees main (356), low (243) and far (50), in this order. A length is two trits, length − 4. After a 0 stand three trits: how many more zeros follow, less 13;
2. the pieces, until the block has its length;
3. zeros up to the end of the last tryte.

**The tree** itself is made by `PACK` in the usual way, with three nodes joined instead of two. Each fork takes two nodes away, so an even number of symbols gets one more leaf that is never used. When a code would be longer than 8 trits, all counts are divided by 3 and the tree is made again. A reader does not have to know any of this.

## What a reader must not believe

An archive can come from anywhere. `PACK X` refuses names that would lead out of the directory: with `:`, with `\` in front or twice in a row, with `.` or `..` as a part; and names with blanks, control characters or `/ * ? < > | "`, and the devices `CON`, `NUL` and `COM1`. It checks each length and distance before it writes to memory, and it puts a file into its place only when the sum is right. On drive C and H the old file stays until then.
