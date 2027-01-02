/* measure.h - how many clock cycles does it take? For the course "Making programs fast".

   The T18 counts its own clock cycles in the special register CYC. MEASURE runs a statement five times and keeps the smallest number: in the
   others something else was running, too, the clock of TernDOS for example. An empty statement costs a few cycles as well; they are taken off. */
#ifndef MEASURE_H
#define MEASURE_H

#include <stdio.h>

int measured_now;
int measured;                          /* the result */

static void read_clock(void)
{
    asm("MFS A, CYC\n ST [measured_now], A");
}

#define MEASURE(statement) do { \
        int empty = 9999999; \
        measured = 99999999; \
        for (int round = 0; round < 5; round++) { \
            int before; \
            read_clock(); before = measured_now; \
            read_clock(); \
            if (measured_now - before < empty) empty = measured_now - before; \
            read_clock(); before = measured_now; \
            statement; \
            read_clock(); \
            if (measured_now - before < measured) measured = measured_now - before; \
        } \
        measured -= empty; \
    } while (0)

/* A line of the table: cycles for each of `count` pieces of work, with one place behind the point. */
static void report(const char *name, int count)
{
    int tenths = measured / count * 10 + measured % count * 10 / count;
    printf("%-44s %9d %7d.%d\n", name, measured, tenths / 10, tenths % 10);
}

#endif
