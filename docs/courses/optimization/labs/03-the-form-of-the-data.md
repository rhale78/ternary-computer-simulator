# Lab 3: The form of the data

**Kind:** Worksheet
**Level:** School and College.
**Time:** 120 minutes

Files: `code/crc.c`, `code/crcfast.asm`, `code/measure.h`. Work in copies.

## 1. Run all levels

Read levels 1 to 3 in `crc.c`.

1. Guess the cycles for each byte of levels 1, 2 and 3: ______

`CC CRC.C CRCFAST.ASM`, then `CRC`. Or `tern cc crc.c crcfast.asm -o CRC.EXE` on your computer.

2. Results of levels 1 to 3, and making the table: ______
3. Do all levels print the same sum? Which? ______
4. Level 2 against level 1: factor ______ . Level 3 against level 2: factor ______
5. Which step changed the method, and which only the form of the data? ______

## 2. When does a table pay?

6. With your own numbers: from how many bytes on is "make the table, then use it" faster than level 2? Show the calculation. ______

Now change `SIZE` to 200. (`SIZE` must be even, because level 4 takes two bytes in a round.)

7. Guess which is less now: level 2 for all 200 bytes, or making the table plus level 3. ______
8. Measure and calculate both totals: ______
9. The sum is another one than before. Why is that no problem, and what must still be true? ______

## 3. The table itself

10. Why has `crc_table` 3281 places when only 256 are used? ______
11. What would you have to do at each byte to use a table of 256 places instead? ______

## 4. A story to think about

Reading a float was slow because loops walked over 16 pieces when 3 were in use.

12. Name one place in a program you know where a loop walks over empty room: ______

## Hand in

The sheet.
