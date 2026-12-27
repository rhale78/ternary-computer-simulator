# The binary world: bytes, and how trytes meet them

**Level:** School (from age 13) to section 4, College after that.
**You need:** [Files and commands at the prompt](../2-using/04-the-prompt.md). For the programs: [Tern C 1](c-1-first-programs.md) and the file part of [Tern C 3](c-3-files-and-the-system.md).

The TERN-1 counts in trits. Your real computer, every photo on it and the whole Internet count in bits. This chapter shows how the two exchange files, numbers and texts, and how to notice when something does not fit. Every command and program below was really run.

## 1. Why eight bits and nine trits do not match

A **byte** is 8 bits. Each bit has 2 values, so a byte has 2 × 2 × 2 × 2 × 2 × 2 × 2 × 2 = 256 values: 0 to 255.

A **tryte** is 9 trits. Each trit has 3 values, so a tryte has 3⁹ = 19,683 values: -9841 to 9841.

So one byte fits easily into one tryte, but a lot of the tryte stays empty. And one tryte does not fit into one byte. It fits into two, which have 65,536 values, and again some room is left over. No number of bits is ever exactly as large as a number of trits, because a power of 2 is even and a power of 3 is odd. But some come close:

| | Values | |
|---|---|---|
| 5 trits | 3⁵ = 243 | fit into 1 byte (256) with 13 values left over |
| 14 bits | 2¹⁴ = 16,384 | fit into 1 tryte (19,683) with 3,299 left over |

All the forms in this chapter are made from these two lines and from the simple way, one for one.

| What | Form | How much goes into how much |
|---|---|---|
| Bytes in the ternary machine | **loose**: one byte in each tryte | 7 bytes in 7 trytes |
| | **packed**: 14 bits in each tryte | 7 bytes in 4 trytes |
| Trytes in a binary computer | **raw**: two bytes for each tryte | 5 trytes in 10 bytes |
| | **trits in bytes**, in a `.TRB` file: 5 trits in each byte | 5 trytes in 9 bytes |

Loose bytes are easy to work with: byte number 100 is tryte number 100. Packed bytes save space on the disk and time on the wire. One rule holds everywhere: **nothing is cut silently**. A value that does not fit is an error that you see.

## 2. A file of bytes

Drive H is a folder of your real computer ([Part 2](../2-using/02-the-web-page.md)). `TREE.BMP` is a picture there, 40 points wide and 30 high. `DUMP /X` shows bytes the way binary people write them, in **hexadecimal**: two digits for each byte, and the digits after 9 are `a` to `f`.

```text
H:\>DUMP TREE.BMP 0 32 /X
       0  42 4d 46 0e 00 00 00 00 00 00 36 00 00 00 28 00  BMF·······6···(·
      16  00 00 28 00 00 00 1e 00 00 00 01 00 18 00 00 00  ··(·············
```

The first two bytes, `42 4d`, are the letters `BM`: that is how a program knows a `.BMP` file. At byte 18 stands the width, `28 00 00 00`. Hexadecimal 28 is 2 × 16 + 8 = 40. Behind it is the height, `1e`, which is 1 × 16 + 14 = 30. `DUMP` can read the numbers for you:

```text
H:\>DUMP TREE.BMP 18 8 /I32
      18            40           30
```

Why four bytes for a 40? Because the picture could be larger. A number takes 1, 2, 4 or 8 bytes, and the program that reads it has to know how many. `40` comes first and the zeros behind it: the **lowest byte first**, which is called *little-endian*. The protocols of the Internet do it the other way round, the highest byte first (*big-endian*, `DUMP /BE`).

To save space on drive C, pack the bytes:

```text
H:\>COPY TREE.BMP C:\
        1 file copied
H:\>CONVERT C:\TREE.BMP C:\TREE.PCK /TO:PACKED
C:\TREE.BMP: taken for BYTES
C:\TREE.PCK: PACKED, 3654 bytes
```

`DIR` then shows 3,654 trytes for the one and 2,089 for the other. 3,654 bytes are 522 groups of 7; each group takes 4 trytes, that is 2,088, and one more tryte marks the end.

## 3. Texts

A text is a row of characters, and every character has a number. The TERN-1 puts one character into one tryte, and that is all there is to say. In bytes it is harder, because there are far more than 256 characters. So there are several **codes**:

| Code | How | Where |
|---|---|---|
| UTF-8 | 1 byte for A to Z, 2 to 4 for the others | nearly everywhere today |
| UTF-16 | 2 bytes, sometimes 4 | inside Windows |
| Latin-1 | 1 byte, only Western Europe | old web pages |
| CP437 | 1 byte, with lines and boxes | the first PCs |

A file does not say which one it uses. `OLD.TXT` was written with CP437. This program reads its first three bytes in three ways:

```c
/* TEXT1.C - three bytes of an old text, read in three ways */
#include <stdio.h>
#include <binary.h>

int main(void)
{
    static const char bytes[] = { 90, 129, 114 };
    static const char *const names[] = { "UTF-8", "UTF-16", "", "Latin-1", "CP437" };
    static const int codes[] = { TEXT_CP437, TEXT_LATIN1, TEXT_UTF8 };
    struct bintext job;
    char text[10];

    for (int i = 0; i < 3; i++) {
        int count;
        job.code = codes[i];
        job.replace = '?';
        job.last = 1;
        job.broken = job.foreign = 0;
        count = bin_read_text(text, 9, bytes, 3, &job);
        printf("%-8s", names[codes[i]]);
        for (int k = 0; k < count; k++) {
            printf(" %4d", text[k]);
        }
        printf("   broken places: %d\n", job.broken);
    }
    return 0;
}
```

```text
H:\>TEXT1
CP437      90  252  114   broken places: 0
Latin-1    90  129  114   broken places: 0
UTF-8      90   63  114   broken places: 1
```

252 is `ü`, so CP437 is right. Latin-1 finds nothing wrong and still gives nonsense: 129 is no letter there. UTF-8 notices that 129 cannot stand alone. `replace` is `'?'` here (number 63), and `broken` counts how often it was needed. With `replace` 0 the function stops at the first such place instead.

`CONVERT` does the same for whole files, when you tell it the code:

```text
H:\>CONVERT OLD.TXT C:\NEW.TXT /FROM:CP437 /TO:TEXT
C:\NEW.TXT: TEXT, 17 characters
H:\>TYPE C:\NEW.TXT
Zürich und Köln
```

Characters above number 9841, such as 😀 (128,512), do not fit into a tryte. `CONVERT` refuses such a text, unless you allow it a `?` with `/R`.

## 4. Any trytes at all: `.TRB`

A program for the TERN-1 is full of negative trytes. As bytes it does not fit, and `COPY` says so:

```text
H:\>COPY C:\BIN\HASH.EXE H:HASH.DAT
H:HASH.DAT: A file of this kind cannot hold this content on drive H:
COPY /T makes a .TRB file, which keeps every tryte
        0 files copied
H:\>COPY /T C:\BIN\HASH.EXE H:
        1 file copied
H:\>COPY HASH.EXE.TRB C:\
        1 file copied
H:\>FC C:\HASH.EXE C:\BIN\HASH.EXE
The files are the same
```

There and back again, and the name is the old one too. (With its own name, `H:HASH.EXE`, a program can go to drive H without `/T`; it is written raw then, two bytes for each tryte.) The 13,048 trytes of `HASH.EXE` take 23,503 bytes as `.TRB` and would take 26,096 raw.

In a `.TRB` file the trits of all trytes stand in one long row, the first tryte first, its lowest trit first. Five trits t0 to t4 make one byte:

    byte = 121 + t0 + 3·t1 + 9·t2 + 27·t3 + 81·t4

The 121 is there because a byte cannot be negative: five trits go from -121 to 121, so the byte goes from 0 to 242.

**By hand.** A text file with `Hi` and the end of the line is the three trytes 72, 105 and 10. 72 = 81 - 9, so its trits from the lowest are 0, 0, -1, 0, 1, and then four times 0. The first byte is 121 - 9 + 81 = 193, hexadecimal `c1`. This is the whole file, shown on the real computer:

```text
00000000: 5452 4231 0100 0000 0300 0000 d8f8 316e  TRB1..........1n
00000010: c179 9c94 7a79                           .y..zy
```

| Bytes | Here | Meaning |
|---|---|---|
| 0 to 3 | `54 52 42 31` | `TRB1` |
| 4 | `01` | kind: 0 anything, 1 text, 2 bytes, 3 program. Only a hint |
| 5 to 7 | `00 00 00` | always 0 |
| 8 to 11 | `03 00 00 00` | number of trytes, lowest byte first |
| 12 to 15 | `d8 f8 31 6e` | CRC-32 of everything that follows (section 6) |
| 16 on | `c1 79 9c 94 7a 79` | the trits. 27 trits need 6 bytes, and the three places left over are 0 |

There is the `c1`.

### A reader in Python

This program runs on the real computer, with nothing but Python 3. It is [trb.py](code/python/trb.py):

```python
"""Reads a .TRB file of the TERN-1 and prints its trytes."""
import struct
import sys
import zlib


def read_trb(data):
    if len(data) < 16 or data[:4] != b"TRB1" or data[4] > 3 or data[5:8] != bytes(3):
        raise ValueError("this is no .TRB file")
    count, crc = struct.unpack("<II", data[8:16])
    packed = data[16:]
    if len(packed) != (9 * count + 4) // 5 or zlib.crc32(packed) != crc or any(b > 242 for b in packed):
        raise ValueError("the .TRB file is damaged")
    trits = []
    for byte in packed:
        for _ in range(5):
            trits.append(byte % 3 - 1)
            byte //= 3
    if any(trits[9 * count:]):
        raise ValueError("the .TRB file is damaged")
    return [sum(trit * 3**k for k, trit in enumerate(trits[i:i + 9])) for i in range(0, 9 * count, 9)]


if __name__ == "__main__":
    with open(sys.argv[1], "rb") as file:
        print(read_trb(file.read()))
```

```text
> python trb.py HI.TXT.TRB
[72, 105, 10]
```

`byte % 3 - 1` is the lowest of the five trits: the 121 in the formula is 1 + 3 + 9 + 27 + 81, one for each trit, so every trit has become 0, 1 or 2. More than a third of the reader looks for damage. That is normal for a program that reads files from elsewhere: it checks the length **before** it believes the number in the head.

## 5. Numbers in a C program

`binary.h` ([reference](../../os/c-library.md#binaryh)) reads and writes what binary computers write. Its bytes are loose, one in each tryte.

```c
/* BYTES1.C - numbers as binary computers write them */
#include <stdio.h>
#include <binary.h>

void show(const char *what, const char *bytes, int count)
{
    printf("%-22s", what);
    for (int i = 0; i < count; i++) {
        printf(" %3d", bytes[i]);
    }
    printf("\n");
}

int main(void)
{
    char bytes[8];
    int number;
    float real;

    bin_write(bytes, 1000, 2, 0);
    show("1000, low byte first", bytes, 2);
    bin_write(bytes, 1000, 2, BIN_BIG);
    show("1000, high byte first", bytes, 2);
    bin_write(bytes, -2, 2, BIN_SIGNED);
    show("-2", bytes, 2);
    bin_read(&number, bytes, 2, 0);
    printf("the same bytes read without a sign: %d\n", number);
    printf("does 40000 fit into 2 bytes with a sign? %d\n", bin_write(bytes, 40000, 2, BIN_SIGNED));

    bin_write_real(bytes, 0.1, 4, 0);
    show("0.1 in 4 bytes", bytes, 4);
    bin_read_real(&real, bytes, 4, 0);
    printf("and back: %.7f\n", real);
    return 0;
}
```

```text
H:\>BYTES1
1000, low byte first   232   3
1000, high byte first    3 232
-2                     254 255
the same bytes read without a sign: 65534
does 40000 fit into 2 bytes with a sign? 0
0.1 in 4 bytes         208 204 204  61
and back: 0.1000000
```

What to see:

- 1000 = 3 × 256 + 232. The order of the two bytes is a matter of agreement.
- The TERN-1 needs no trick for negative numbers. Bits have no minus, so binary computers use **two's complement**: with 2 bytes, -2 is written as 65,536 - 2 = 65,534. The bytes do not say which of the two is meant. The reader has to know.
- 2 bytes with a sign end at 32,767. `bin_write` returns 0 for 40,000 and leaves the bytes as they were.
- 4 bytes hold numbers up to 4,294,967,295, but a word of the TERN-1 ends at 193,710,244. `bin_read` returns 0 when a number is larger; `bin_read_wide` gives it as a number of several words.
- Real numbers of 4 bytes have 24 bits for the digits, a `float` of the TERN-1 has 14 trits, which is about 22 bits. The nearest one is taken. `bin_read_digits` is for programs that need all digits.

A program that reads a file from elsewhere looks at **every** answer:

```c
/* BMPSIZE.C - how large is a picture? The head of a .BMP file has the answer. */
#include <stdio.h>
#include <binary.h>

#define HEAD 26

int main(int argc, char **argv)
{
    char head[HEAD];
    int width;
    int height;
    FILE *in;
    int count;

    if (argc < 2 || (in = fopen(argv[1], "r")) == NULL) {
        fprintf(stderr, "usage: BMPSIZE file\n");
        return 1;
    }
    count = fread(head, 1, HEAD, in);
    fclose(in);
    if (count < HEAD || head[0] != 'B' || head[1] != 'M') {
        fprintf(stderr, "this is no .BMP file\n");
        return 2;
    }
    if (!bin_read(&width, head + 18, 4, BIN_SIGNED) || !bin_read(&height, head + 22, 4, BIN_SIGNED)) {
        fprintf(stderr, "no picture is that large\n");
        return 2;
    }
    printf("%d wide, %d high\n", width, height);
    return 0;
}
```

```text
H:\>BMPSIZE TREE.BMP
40 wide, 30 high
H:\>BMPSIZE OLD.TXT
this is no .BMP file
```

## 6. Has it arrived as it was sent?

A **check sum** is a short number that is made from all bytes of a file. When one bit changes, the sum changes.

- **CRC-32** has 32 bits. It finds damage by accident. ZIP, PNG and `.TRB` files carry one.
- **SHA-256** has 256 bits. Nobody knows a way to make a second file with the same sum, not even on purpose.

The TERN-1 and the real computer agree:

```text
H:\>HASH TREE.BMP
TREE.BMP
  CRC-32   2fc8ba6a
  SHA-256  aadc0f444fd49d3733bff7183210432965a7a3e7b4b0fd415085aee95923e540
```

```text
$ sha256sum TREE.BMP
aadc0f444fd49d3733bff7183210432965a7a3e7b4b0fd415085aee95923e540 *TREE.BMP
```

Sometimes bytes have to travel as a text. Then two hexadecimal digits stand for each byte, or four letters for three bytes (**base 64**). `CONVERT` makes and reads both:

```text
H:\>CONVERT OLD.TXT OLD.HEX /TO:HEX
OLD.TXT: taken for BYTES
OLD.HEX: HEX, 17 bytes
H:\>TYPE OLD.HEX
5a817269636820756e64204b946c6e0d0a
```

## 7. Which form when?

| You want to | Do |
|---|---|
| bring a picture or a ZIP file to drive C | `COPY H:PHOTO.PNG C:\` |
| bring bytes that look like a text, unchanged | `COPY /B H:NAME C:\` |
| read an old text | `CONVERT H:OLD.TXT NEW.TXT /FROM:CP437 /TO:TEXT` |
| keep any file of drive C on the real computer | `COPY /T NAME H:`, or **Download as** in the Files view |
| save space on drive C | `CONVERT NAME NAME.PCK /TO:PACKED` |
| send bytes to another TERN-1 | `NET COPY`, which packs them on the way by itself |

The exact rules are in the [contract](../../spec/12-binary.md) and in the pages of the [shell](../../os/shell.md) and the [file system](../../os/file-system.md#forms-of-files-on-drive-h).

## Exercises

1. A file has 7,000 bytes. How many trytes does it take loose, and how many packed (without the end mark)?
2. What number do the bytes `10 27` make, the lowest first? And the highest first?
3. Write the first byte of a `.TRB` file whose only tryte is 1. What is the second byte?
4. A `.TRB` file says it has 10 trytes. How long must the file be?
5. The byte 243 stands in the data of a `.TRB` file. What does that tell you, even without the check sum?
6. In 1 byte with a sign, how is -1 written? And what does a reader see who thinks the byte has no sign?
7. `BMPSIZE` accepts a picture with the width 0 or -5. Why can that hurt a program that goes on to read the points? Add a check.

**Answers**

1. 7,000 loose. Packed 1,000 groups of 4: 4,000.
2. Hexadecimal 10 is 16 and 27 is 39. The lowest first: 39 × 256 + 16 = 10,000. The highest first: 16 × 256 + 39 = 4,135.
3. The trits are 1 and then eight times 0. The first byte is 121 + 1 = 122. The second byte has only zeros: 121. (Its fifth place lies behind the end and is 0 as well.)
4. 10 trytes are 90 trits, in fives that is 18 bytes. With the head 34.
5. That it is damaged. Five trits never make more than 121 + 121 = 242.
6. 256 - 1 = 255, which is also what the other reader sees.
7. It would ask for memory for 0 or for a negative number of points, or count in the wrong direction. Behind the reading of the two numbers: `if (width < 1 || height == 0) { fprintf(stderr, "this picture is damaged\n"); return 2; }`. A negative height is allowed in `.BMP` files: it means that the top row comes first.

Next: [Programs without an operating system](bare.md).
