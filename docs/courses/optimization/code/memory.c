/* memory.c - the same additions in another order: a table of 90 by 90 numbers, by rows and by columns.   tern cc memory.c */
#include "measure.h"

#define SIDE 90                        /* 16,200 trytes, and the data cache has 2,187 */

static int table[SIDE][SIDE];
static int result;

static void by_rows(void)
{
    int sum = 0;
    for (int row = 0; row < SIDE; row++) {
        for (int column = 0; column < SIDE; column++) {
            sum += table[row][column];
        }
    }
    result = sum;
}

static void by_columns(void)
{
    int sum = 0;
    for (int column = 0; column < SIDE; column++) {
        for (int row = 0; row < SIDE; row++) {
            sum += table[row][column];
        }
    }
    result = sum;
}

/* One row again and again: all of it stays in the cache. */
static void one_row(void)
{
    int sum = 0;
    for (int row = 0; row < SIDE; row++) {
        for (int column = 0; column < SIDE; column++) {
            sum += table[0][column];
        }
    }
    result = sum;
}

int main(void)
{
    printf("%d numbers                             cycles   each number\n", SIDE * SIDE);
    MEASURE(by_rows());
    report("row by row", SIDE * SIDE);
    MEASURE(by_columns());
    report("column by column", SIDE * SIDE);
    MEASURE(one_row());
    report("the same row, 90 times", SIDE * SIDE);
    return 0;
}
