# Lab 5: The way costs more than the work

**Kind:** Worksheet
**Level:** College.
**Time:** 120 minutes

Files: `code/calls.c`, `code/measure.h`. The program writes a file called `CALLS.TMP` and removes it at the end. Work in copies.

## 1. Run it

1. Guess the cycles for each character of the three ways to read: ______

`CC CALLS.C` in TernDOS (or `tern cc calls.c -o CALLS.EXE`), then run it.

2. Results: ______
3. The first way divided by the third: ______

## 2. A batch of any size

Add this function to a copy of `calls.c`, and measure it the same way as `one_by_one`, with `BATCH` 2, 10, 100 and 1000.

```c
#define BATCH 10
static void in_batches(int file)
{
    int n;
    lines = 0;
    while ((n = dos_read(file, buffer, BATCH)) > 0) {
        for (const char *p = buffer; p < buffer + n; p++) {
            lines += *p == '\n';
        }
    }
}
```

4. Guess the shape of the curve before you run: ______
5. Results for 2, 10, 100, 1000: ______
6. From which batch size on is more hardly worth it? ______
7. A larger buffer also has a price. Which? ______

## 3. The chip for one calculation

8. Copy from your run: turn by 7 bits, program and chip ______ ; add, program and chip ______
9. The chip needs 2 cycles to add. Where are the others? ______
10. Would you use the chip for 1,000 additions, one after the other? ______ What would the chip need for that to pay? ______

## 4. Your own project

11. In the program you will use for the project, name one long way that it travels often: ______

## Hand in

The sheet.
