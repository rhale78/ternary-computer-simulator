/* watch.c - the bus watcher. */
#include <watch.h>

int watch_place(int place, const void *address, int trytes, int kind)
{
    return __syscall(SYS_WATCHPLACE, place, (int)address, trytes, kind);
}

int watch_wait(struct touch *t, int milliseconds) { return __syscall(SYS_WATCHWAIT, (int)t, milliseconds, 0, 0); }

int bus_start(void) { return __syscall(SYS_BUSCOUNT, 5, 0, 0, 0); }

int bus_stop(void) { return __syscall(SYS_BUSCOUNT, 6, 0, 0, 0); }

int bus_count(int which) { return which < -4 || which > 4 ? 0 : __syscall(SYS_BUSCOUNT, which, 0, 0, 0); }
