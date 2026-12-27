# Lab 2: encode and decode

**Kind:** Worksheet
**Level:** College.
**Time:** 60 minutes
**You need:** the .NET SDK, and lesson 2.
**You will have:** a table of instructions that you decoded by hand and checked with the machine.

`tern` stands for `dotnet run --project src/TernarySim.Cli --` if you have no `tern` program.

## Part A. Assemble and list (15 minutes)

1. Assemble `code/encode.asm` and list it:

```text
tern asm docs/courses/computer-architecture/code/encode.asm -o encode.exe
tern dis encode.exe
```

Copy the first line of the listing (the one with `entry` and `text`): ______
2. Fill in the table from the listing (the base 27 words, as printed).

| Offset | Words | Instruction | Trytes |
|---|---|---|---|
| 0 | | ADD A, B, 42 | |
| | | SUB A, B | |
| | | MOV A, 100000 | |
| | | LD C, [X+4] | |
| | | JLT there | |
| | | NOP | |
| | | HLT | |

3. Where does the instruction `JLT there` jump to if it is taken, in offsets? ______ (The listing shows its constant, 001.) Why is it not the offset of `there`, 11? ______ (The instruction set says: relative jump targets are counted from the **next** instruction.)

## Part B. Decode by hand (20 minutes)

4. The first tryte of `ADD A, B, 42` is 487 in decimal. Compute `form × 6561 + op × 81 + rd × 9 + rs` for form 0, op 6, rd 0, rs 1: ______
5. The first tryte of `SUB A, B` is −5993. Decode it: −5993 = (−1) × 6561 + ___ × 81 + ___ × 9 + ___. Form ______ op ______ rd ______ rs ______. (Look in the register table: which register is rd? ______)
6. The first tryte of `LD C, [X+4]` is shown as `YDQ`. Use the instruction set page: which op is LD? ______ Which is the register C (field value)? ______ and X? ______
7. The third column of the listing for `MOV A, 100000` has the words `AN0 25S 005`. The first is the instruction, the other two are the constant of 18 trits. Compute 25S and 005 as numbers and combine them to check that they are 100,000: (the page `instruction-set.md` shows `5 × 19683 + 1585 = 100,000` for the same constant) ______

## Part C. Write instructions of your own (15 minutes)

8. Write a program `mine.asm` with these lines and assemble it:

```text
        MOV   A, 5
        MOV   B, -3
        ADD   C, A, 100
        SGN   D, B
        CMP   A, B
        SETGT E
        HLT
```

How many trytes does it take? ______ Which instructions are form I, which form R? ______
9. Run it: `tern run --bare mine.asm`. Copy the registers C, D and E: ______ Why is E 1? ______
10. What is the value of S after `CMP A, B` with A = 5 and B = −3? ______ And of C? ______

## Part D. Think (10 minutes)

11. The instruction set has no overflow flag. Add the largest 18-trit number to itself and look at the carry:

```text
        MOV   A, 193710244
        MOV   C, A
        ADD   C, A
        SETCS D
        HLT
```

Run it. What are C and D, and what is the carry flag at the end (the last line of the output shows S and C)? ______
12. Why does `ADD A, B, 42` need two trytes while `ADD A, B` needs one? ______

## Hand in

Parts A to D and `mine.asm`.
