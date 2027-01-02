/* board.c - the chips around the processor: interrupts and timer, counters, pins, block mover, disk and host bridge.

   The kernel uses these chips as well. A test takes one for a moment, with interrupts off and only when it is at rest,
   and puts its registers back. Pins and counters belong to programs, so this one asks for them like any other. */
#include "diag.h"
#include <pins.h>

void alone(void)
{
    for (;;) {
        interrupts_off();
        if (__in(PORT_STATUS) != 1 && __trit(__in(PORT_PENDING), DISK_LINE) != 1 && __in(MOVER) != 1) {
            return;
        }
        interrupts_on();
        dos_yield();
    }
}

/* ---------------------------------------------------------------- interrupts and timer */

/* Turns on one line only, of U9 or of U24, and lets the processor take it. */
int takes(int line, int halt)
{
    int enabled = __in(PORT_ENABLE);
    int enabled2 = __in(PORT_ENABLE2);
    int result;
    int place = 1;
    for (int i = 0; i < line % 9; i++) {
        place *= 3;
    }
    __out(PORT_ENABLE, line < 9 ? place : 0);
    __out(PORT_ENABLE2, line < 9 ? 0 : place);
    result = halt ? own_halt(line) : own_interrupt(line);
    __out(PORT_ENABLE, enabled);
    __out(PORT_ENABLE2, enabled2);
    return result;
}

void test_interrupts(void)
{
    static const int patterns[] = { 0, 9841, 1 + 9 + 81 + 729 + 6561, 3 + 27 + 243 + 2187 };
    int reload = __in(PORT_RELOAD);
    int enabled;
    int start;
    int count;
    int gone;
    interrupts_off();
    enabled = __in(PORT_ENABLE);
    for (int i = 0; i < 4; i++) {
        __out(PORT_ENABLE, patterns[i]);
        if (__in(PORT_ENABLE) != patterns[i]) {
            fail("ENABLE is %d, not %d", __in(PORT_ENABLE), patterns[i]);
        }
    }
    __out(PORT_ENABLE, 0);
    if (__in(PORT_CURRENT) != -1) {
        fail("There is a winner although no line is enabled");
    }
    __out(PORT_ENABLE, enabled);
    interrupts_on();
    if (__in(PORT_RUNS) != 1 || reload <= 0) {
        fail("The timer does not run");
        return;
    }
    /* Whatever the timer counts, the cycle counter must have counted as well. Another chip may take the bus for 81 cycles just between the two
       readings, so only three times in a row are an error. (2027-01-01: one was enough.) */
    for (int i = 0; i < 20; i++) {
        int tries = 0;
        do {
            alone();                       /* and nobody copies for a program that sleeps meanwhile */
            count = __in(PORT_COUNT);
            start = read_cycles();
            for (int wait = 0; wait < 20 * i; wait++) {
            }
            gone = count - __in(PORT_COUNT);
            start = read_cycles() - start;
            interrupts_on();
            gone = gone < 0 ? gone + reload : gone;
        } while (abs(gone - start) > 60 && ++tries < 3);
        if (tries == 3) {
            fail("The timer has counted %d cycles, the processor %d", gone, start);
        }
    }
    /* HLT must have something to wait for: a tick just before it would look as if the processor had not slept. The tick
     * must be at least half a turn away. (2026-12-27: without this, one start in twenty blamed a healthy timer.) */
    interrupts_off();
    while (__in(PORT_COUNT) < reload / 2 || __trit(__in(PORT_PENDING), 0) == 1) {
        interrupts_on();
        interrupts_off();
    }
    if (!takes(0, 1)) {
        fail("The timer does not wake the processor");
    }
    if (__in(PORT_PENDING) % 3 != 1) {
        fail("The interrupt of the timer is not on record");
    }
    interrupts_on();                       /* and the kernel gets its tick after all */
    note("timer, %d cycles a tick, HLT", reload);
}

/* ---------------------------------------------------------------- counters */

#define PORT_ENDED   116
#define PORT_CHANNEL 117
#define PORT_LEFT    118
#define PORT_PERIOD  119
#define PORT_COMPARE 120
#define PORT_MODE    121

void test_counters(void)
{
    static const int patterns[] = { MAX_WORD, -MAX_WORD, 145282683, 5000 };
    for (int n = -1; n <= 1; n++) {
        if (counter_start(n, 1000000, 0, COUNT_ONCE) < 0) {
            for (n--; n >= -1; n--) {
                counter_stop(n);
            }
            skip("another program uses a counter");
            return;
        }
    }
    for (int n = -1; n <= 1; n++) {
        int flag = n < 0 ? 1 : n == 0 ? 3 : 9;
        int start;
        alone();                           /* the block mover may be at work for a program that sleeps, and takes the bus */
        __out(PORT_CHANNEL, n);
        __out(PORT_MODE, 0);
        for (int i = 0; i < 4; i++) {
            __out(PORT_PERIOD, patterns[i]);
            __out(PORT_COMPARE, -patterns[i]);
            if (__in(PORT_PERIOD) != patterns[i] || __in(PORT_COMPARE) != -patterns[i]) {
                fail("Counter %d loses trits", n);
            }
        }
        __out(PORT_ENDED, flag);
        start = read_cycles();
        __out(PORT_MODE, 1 + 3 + 27);      /* 5000 cycles, once, with an interrupt */
        while (__trit(__in(PORT_MODE), 0) && read_cycles() - start < 10000) {
        }
        start = read_cycles() - start;
        if (start < 4950 || start > 5150) {
            fail("Counter %d takes %d cycles for 5000", n, start);
        }
        if ((__in(PORT_ENDED) @ flag) != flag || !takes(7, 0)) {
            fail("Counter %d ends without an interrupt", n);
        }
        __out(PORT_MODE, 0);
        __out(PORT_ENDED, flag);
        __out(PORT_PENDING, 2187);
        interrupts_on();
    }
    /* A chain: 0 counts the ends of -1, and +1 those of 0. 100 * 10 * 5 cycles. */
    alone();
    for (int n = 1; n >= -1; n--) {
        __out(PORT_CHANNEL, n);
        __out(PORT_PERIOD, n < 0 ? 100 : n == 0 ? 10 : 5);
        __out(PORT_MODE, n < 0 ? 1 : n == 0 ? 1 - 9 : 1 + 3 - 9);
    }
    {
        int start = read_cycles();
        while (__trit(__in(PORT_ENDED), 2) != 1 && read_cycles() - start < 10000) {
        }
        start = read_cycles() - start;
        if (start < 4800 || start > 5200) {
            fail("Three counters in a chain take %d cycles for 5000", start);
        }
    }
    interrupts_on();
    for (int n = -1; n <= 1; n++) {
        counter_stop(n);
    }
    note("3 counters, chain, interrupts");
}

/* ---------------------------------------------------------------- pins */

void test_pins(void)
{
    static const int patterns[] = { MAX_WORD, -MAX_WORD, 0, 145282683, -145282683 };
    int changed;
    if (pins_mode(MAX_WORD) < 0) {
        skip("another program uses pins");
        return;
    }
    for (int i = 0; i < 5; i++) {
        pins_write(MAX_WORD, patterns[i]);
        if (pins_read() != patterns[i]) {
            fail("The pins show %d, not %d", pins_read(), patterns[i]);
        }
    }
    /* A pin that turns into an input leaves its own level: a change, and an interrupt if it is enabled. */
    pins_write(MAX_WORD, MAX_WORD);
    interrupts_off();
    __out(2, 9841);
    __out(3, 1);
    __out(1, 0);
    for (int wait = 0; wait < 20; wait++) {
    }
    changed = __in(2);
    if (__trit(__in(0), 0) == 0 && (__trit(changed, 0) != -1 || !takes(8, 0))) {
        fail("A change on a pin gives no interrupt");
    }
    __out(3, 0);
    __out(2, 9841);
    __out(PORT_PENDING, 6561);
    interrupts_on();
    pins_mode(-MAX_WORD);
    pins_write(MAX_WORD, 0);
    note("18 pins, three levels, interrupt");
}

/* ---------------------------------------------------------------- block mover */

int mover(int control, int from, int to, int count, int rows, int from_step, int to_step, int value)
{
    int found;
    alone();
    __out(MOVER + 1, from);
    __out(MOVER + 2, to);
    __out(MOVER + 3, count);
    __out(MOVER + 4, rows);
    __out(MOVER_VALUE, value);
    __out(MOVER_VALUE - 1, from_step);
    __out(MOVER_VALUE - 2, to_step);
    __out(MOVER, control);
    while (__in(MOVER) == 1) {
    }
    found = __in(MOVER_FOUND);
    if (__in(MOVER) < 0) {
        fail("The block mover refuses an order");
    }
    if (found) {
        found = __in(MOVER + 1) - found;   /* where it is */
    }
    __out(MOVER + 4, 1);
    __out(MOVER_VALUE - 1, 0);
    __out(MOVER_VALUE - 2, 0);
    interrupts_on();
    return found;
}

int same_block(int a, int b, int count)
{
    for (int i = 0; i < count; i += 2187) {
        int part = count - i < 2187 ? count - i : 2187;
        if (mover(COMPARE, a + i, b + i, part, 1, 0, 0, 0)) {
            return i;
        }
    }
    return -1;
}

#define SIDE 300

static char *from, *to;

static void compare_with(const char *what, int offset, int source, int count)
{
    for (int i = 0; i < count; i++) {
        if (to[offset + i] != from[source + i]) {
            fail("%s: %d, not %d", what, to[offset + i], from[source + i]);
            return;
        }
    }
}

void test_mover(void)
{
    from = malloc(2 * SIDE);
    to = from + SIDE;
    if (from == NULL) {
        skip("too little memory is free");
        return;
    }
    for (int a = 0; a < 3; a++) {          /* every bank to every bank, and one to three trytes over */
        for (int b = 0; b < 3; b++) {
            for (int count = 100; count < 103; count++) {
                for (int i = 0; i < SIDE; i++) {
                    from[i] = 60 * i - 9000;
                    to[i] = 7;
                }
                mover(COPY_UP, (int)from + a, (int)to + 3 + b, count, 1, 0, 0, 0);
                compare_with("Copy upwards", 3 + b, a, count);
                if (to[2 + b] != 7 || to[3 + b + count] != 7) {
                    fail("The block mover writes too much");
                }
                mover(FILL, 0, (int)to, SIDE, 1, 0, 0, 7);
                mover(COPY_DOWN, (int)from + a + count, (int)to + 3 + b + count, count, 1, 0, 0, 0);
                compare_with("Copy downwards", 3 + b, a, count);
                if (to[2 + b] != 7 || to[3 + b + count] != 7) {
                    fail("The block mover writes too much");
                }
                mover(FILL, 0, (int)to, SIDE, 1, 0, 0, 0);
                to[50 + a] = 5;
                if (mover(SEARCH, (int)to + b, 0, 100 + count, 1, 0, 0, 5) != (int)to + 50 + a) {
                    fail("The block mover does not find a tryte");
                }
                if (mover(SEARCH_OTHER, (int)to + b, 0, 100 + count, 1, 0, 0, 0) != (int)to + 50 + a) {
                    fail("The block mover does not find what is different");
                }
            }
        }
        progress(a, 3);
    }
    mover(COPY_UP, (int)from, (int)to, 10, 9, 20, 7, 0);     /* nine rows: 30 apart there, 17 apart here */
    for (int row = 0; row < 9; row++) {
        compare_with("Copy a rectangle", 17 * row, 30 * row, 10);
    }
    free(from);
    note("copy, fill, search, rectangles");
}

/* ---------------------------------------------------------------- disk */

#define AT_ONCE 9                          /* sectors */

int transfer(int command, int sector, int address, int count)
{
    int status;
    __out(PORT_SECTOR, sector);
    __out(PORT_ADDRESS, address);
    __out(PORT_SECTORS, count);
    __out(PORT_COMMAND, command);
    while ((status = __in(PORT_STATUS)) == 1) {
    }
    __out(PORT_PENDING, 9);                /* the kernel did not ask for this interrupt */
    return status;
}

/* Writes a file, reads it back and deletes it. Returns 0 when that went well, or an error of the kernel. */
static int file_test(const char *drive, int size)
{
    char path[20];
    char *block = malloc(2 * size);
    int file;
    int result;
    if (block == NULL) {
        return E_NOMEM;
    }
    sprintf(path, "%s\\DIAG%d.PIC", drive, dos_getpid());    /* .PIC: any tryte is allowed on drive H */
    for (int i = 0; i < size; i++) {
        block[i] = i * 7919;
    }
    file = dos_open(path, O_CREATE);
    dos_temporary(path);                   /* it goes in any case, also when somebody ends this program now */
    result = file < 0 ? file : dos_write(file, block, size);
    if (file >= 0) {
        int closed = dos_close(file);
        result = result < 0 ? result : result != size ? E_DISKFULL : closed < 0 ? closed : 0;
        if (result == 0) {
            file = dos_open(path, O_READ);
            result = file < 0 ? file : dos_read(file, block + size, size);
            if (file >= 0) {
                dos_close(file);
            }
            if (result >= 0) {
                if (result != size || memcmp(block, block + size, size)) {
                    fail("A file on %s is not read as it was written", drive);
                }
                result = 0;
            }
        }
        if (dos_delete(path) < 0) {
            fail("%s cannot be deleted", path);
        }
    }
    free(block);
    return result;
}

/* Every sector is read twice and compared, nine at a time. In a quick run one group of 81 has to do. */
void test_disk(void)
{
    int total = __in(PORT_SIZE);
    char *once = malloc(2 * AT_ONCE * PAGE);
    int bad = 0;
    int result;
    if (total <= 0) {
        fail("There is no disk");
        return;
    }
    if (once == NULL) {
        skip("too little memory is free");
        return;
    }
    for (int sector = 0; sector < total; sector += quick ? 81 * AT_ONCE : AT_ONCE) {
        int count = total - sector < AT_ONCE ? total - sector : AT_ONCE;
        int first;
        int second;
        alone();
        first = transfer(1, sector, (int)once, count);
        second = transfer(1, sector, (int)once + AT_ONCE * PAGE, count);
        interrupts_on();
        if (first < 0 || second < 0) {
            fail("Sector %d cannot be read", sector);
            bad++;
        } else {
            int place = same_block((int)once, (int)once + AT_ONCE * PAGE, count * PAGE);
            if (place >= 0) {
                fail("Near sector %d the disk reads something else each time", sector + place / PAGE);
                bad++;
            }
        }
        progress(sector, total);
    }
    alone();
    if (transfer(1, total, (int)once, 1) != -1) {
        fail("The disk reads a sector that is not there");
    }
    transfer(1, 0, (int)once, 1);             /* and is ready again */
    interrupts_on();
    free(once);
    result = file_test("C:", 20000);
    if (result == E_DISKFULL) {
        note("%d sectors read; it is full, nothing written", quick ? total / 81 : total);
    } else if (result < 0) {
        fail("Writing a file: %s", strerror(result));
    }
    note("%d sectors, a file written", quick ? total / 81 : total);
}

void test_host(void)
{
    int result = file_test("H:", 5000);
    if (result < 0) {
        skip(result == E_FAILED ? "drive H does not answer: no shared folder" : "drive H: %s", strerror(result));
    }
    note("a file written, read, deleted");
}
