/* watch.h - who touches this memory, and where does the time go?

   The chip U26 looks at every transfer between the processor, the memory and the other chips. It knows three places, and
   tells you when something reads or writes there: another thread, a wrong pointer, the disk controller. And it counts.

   It belongs to the first program that uses it, until that program ends. Another one gets E_DENIED.

   What the data cache answers does not go over the bus, so the chip does not see every read. It sees all writes. */
#ifndef WATCH_H
#define WATCH_H

#include <sys.h>

#define WATCH_READS  1
#define WATCH_WRITES (-1)
#define WATCH_BOTH   0

/* Place -1, 0 or 1. With 0 trytes the place is given up. Only memory of your own. 0, or a negative error */
int watch_place(int place, const void *address, int trytes, int kind);

/* 1: something has touched a place, and *t says what. 0: the time is over; -1 milliseconds: no limit */
int watch_wait(struct touch *t, int milliseconds);

/* The counters count for the whole machine, also for the system and for other programs. */
#define BUS_INSTRUCTIONS (-4)
#define BUS_FETCHES      (-3)       /* the instruction cache did not have it */
#define BUS_READS        (-2)       /* loads that the data cache did not have */
#define BUS_WRITES       (-1)
#define BUS_HITS         0          /* transfers that touched a place */
#define BUS_PORTS        1
#define BUS_WAITS        2          /* cycles: the processor waited for the memory */
#define BUS_ASLEEP       3          /* cycles: it had nothing to do */
#define BUS_LENT         4          /* cycles: another chip had the bus */

int bus_start(void);                /* all counters begin at 0 */
int bus_stop(void);                 /* they stand still and can be read. The places are quiet, too, until the next
                                       bus_start() or watch_place() */
int bus_count(int which);

#endif
