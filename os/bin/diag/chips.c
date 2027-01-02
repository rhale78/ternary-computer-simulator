/* chips.c - more about the chips on the board: the second interrupt controller, setting the clock and its alarm, secret
   numbers, the orders of the disk controller and their limits, two chips on the bus at once, and wires on the header.
   The test of a new chip has its place at the end of this file; diag.h says what else it needs. */
#include "diag.h"
#include <binary.h>
#include <bits.h>
#include <pins.h>

/* Waits until a trit of a port has this level, for at most `cycles`. */
static int comes(int port, int place, int level, int cycles)
{
    int start = read_cycles();
    while (__trit(__in(port), place) != level) {
        if (read_cycles() - start > cycles) {
            return 0;
        }
    }
    return 1;
}

/* ---------------------------------------------------------------- clock, setting and alarm */

#define PORT_TIMECTL 68
#define HOLD         1
#define ALARM_BANK   3
#define ARMED        9
#define RANG         27
#define FROM_HOST    81

/* In the order of the ports from 70 on: year, month, (milliseconds), second, minute, hour, day. */
enum { YEAR, MONTH, MILLIS, SECOND, MINUTE, HOUR, DAY, FIELDS };
#define WEEKDAY_PORT 69

struct moment { int field[FIELDS]; int weekday; };

static const char *const fields[] = { "year", "month", "", "second", "minute", "hour", "day" };

static void read_moment(struct moment *m)
{
    for (int i = 0; i < FIELDS; i++) {
        m->field[i] = __in(70 + i);
    }
    m->weekday = __in(WEEKDAY_PORT);
}

static void write_moment(const struct moment *m)
{
    for (int i = 0; i < FIELDS; i++) {
        if (i != MILLIS) {
            __out(70 + i, m->field[i]);
        }
    }
    __out(WEEKDAY_PORT, m->weekday);
}

static int is_moment(const char *what, const struct moment *m)
{
    for (int i = 0; i < FIELDS; i++) {
        if (i != MILLIS && __in(70 + i) != m->field[i]) {
            fail("%s: the %s is %d, not %d", what, fields[i], __in(70 + i), m->field[i]);
            return 0;
        }
    }
    return 1;
}

static struct moment before, alarm_before;
static int control_before;
static int millis_before;

/* Interrupts are off from here to give_back(). The kernel has one alarm and may be about to answer it. */
static void take_clock(void)
{
    for (;;) {
        interrupts_off();
        control_before = __in(PORT_TIMECTL);
        read_moment(&before);
        if (__trit(control_before, 3) != 1 && __trit(control_before, 0) != 1
            && !(before.field[HOUR] == 23 && before.field[MINUTE] == 59 && before.field[SECOND] > 44)) {
            break;
        }
        interrupts_on();                   /* also not just before midnight: give_back() does not count days */
        dos_sleep(50);
    }
    millis_before = __in(PORT_MILLIS);
    __out(PORT_TIMECTL, HOLD + ALARM_BANK - ARMED);
    read_moment(&alarm_before);
    __out(PORT_TIMECTL, -ALARM_BANK);
}

static int seconds_of(const struct moment *m)
{
    return (m->field[HOUR] * 60 + m->field[MINUTE]) * 60 + m->field[SECOND];
}

/* The time goes on from where it was, and the alarm is what it was. A clock that somebody has set keeps its difference to
   the host, give or take the part of a second that the test has taken. */
static void give_back(void)
{
    struct moment host;
    int now;
    __out(PORT_TIMECTL, HOLD + ALARM_BANK - ARMED - RANG);
    write_moment(&alarm_before);
    __out(PORT_TIMECTL, -ALARM_BANK);
    now = seconds_of(&before) + (__in(PORT_MILLIS) - millis_before) / 1000;
    before.field[SECOND] = now % 60;
    before.field[MINUTE] = now / 60 % 60;
    before.field[HOUR] = now / 3600;
    write_moment(&before);
    __out(PORT_TIMECTL, -HOLD);            /* first the chip works out how far that is from the host, then it may forget it */
    for (int wait = 0; wait < 50; wait++) {
    }
    __out(PORT_TIMECTL, FROM_HOST);
    for (int wait = 0; wait < 50; wait++) {
    }
    read_moment(&host);
    if (host.field[YEAR] != before.field[YEAR] || host.field[MONTH] != before.field[MONTH] || host.field[DAY] != before.field[DAY]
        || abs(seconds_of(&host) - now) > 1) {
        __out(PORT_TIMECTL, HOLD);         /* it was set by hand: so again */
        write_moment(&before);
        __out(PORT_TIMECTL, -HOLD);
    }
    __out(PORT_PENDING2, 1);
    if (__trit(control_before, 2) == 1) {
        __out(PORT_TIMECTL, ARMED);
    }
    interrupts_on();
}

/* The clock shows `now` and stands or runs, and the alarm is set to `when`. Does it go off? */
static int rings(const struct moment *now, const struct moment *when, int held)
{
    __out(PORT_TIMECTL, HOLD - ALARM_BANK - ARMED - RANG);
    __out(PORT_PENDING2, 1);
    write_moment(now);
    __out(PORT_TIMECTL, ALARM_BANK);
    write_moment(when);
    __out(PORT_TIMECTL, ARMED - ALARM_BANK);
    if (!held) {
        __out(PORT_TIMECTL, -HOLD);
    }
    return comes(PORT_TIMECTL, 3, 1, 500);
}

static const struct moment moments[] = {
    { { 2099, 12, 0, 59, 59, 23, 31 }, 4 },
    { { 1980, 1, 0, 0, 0, 0, 1 }, 2 },
    { { 2024, 2, 0, 58, 40, 13, 29 }, 4 },
};

/* A day ends: the longest way of a carry through the chip. This takes a second, so others may run meanwhile. */
static void midnight(int year, int month, int day, int weekday, const struct moment *next)
{
    struct moment last = { { 0, 0, 0, 59, 59, 23, 0 }, 0 };
    int start;
    int ticks;
    last.field[YEAR] = year;
    last.field[MONTH] = month;
    last.field[DAY] = day;
    last.weekday = weekday;
    interrupts_off();
    __out(PORT_TIMECTL, HOLD);
    write_moment(&last);
    __out(PORT_TIMECTL, -HOLD);
    interrupts_on();
    /* The seconds may come from the host, whose time is that of MILLIS and not the one of our ticks. */
    start = __in(PORT_MILLIS);
    ticks = dos_millis();
    while (__in(70 + SECOND) == 59 && __in(PORT_MILLIS) - start < 3000 && dos_millis() - ticks < 300000) {
        dos_yield();
    }
    if (is_moment("After midnight", next) && __in(WEEKDAY_PORT) != next->weekday) {
        fail("After midnight: the weekday is %d, not %d", __in(WEEKDAY_PORT), next->weekday);
    }
}

void test_alarm(void)
{
    static const struct moment leap = { { 2024, 2, 0, 0, 0, 0, 29 }, 4 };
    static const struct moment year = { { 2000, 1, 0, 0, 0, 0, 1 }, 6 };
    take_clock();
    for (int i = 0; i < 3; i++) {
        const struct moment *other = &moments[(i + 1) % 3];
        __out(PORT_TIMECTL, HOLD);
        write_moment(&moments[i]);
        __out(PORT_TIMECTL, ALARM_BANK);
        write_moment(other);
        is_moment("Alarm", other);
        __out(PORT_TIMECTL, -ALARM_BANK);
        is_moment("Time", &moments[i]);
    }
    if (rings(&moments[0], &moments[1], 1)) {
        fail("The alarm goes off while the clock is held");
    }
    if (rings(&moments[1], &moments[0], 0)) {
        fail("The alarm goes off 119 years too early");
    }
    if (!rings(&moments[2], &moments[2], 0)) {
        fail("The alarm does not go off when its time has come");
    } else {
        if (__trit(__in(PORT_TIMECTL), 2)) {
            fail("The alarm is still armed after it went off");
        }
        if (!comes(PORT_PENDING2, 0, 1, 100) || !takes(CLOCK_LINE, 0)) {
            fail("The alarm gives no interrupt %d", CLOCK_LINE);
        }
        __out(PORT_TIMECTL, -RANG);
        if (!comes(PORT_TIMECTL, 3, 0, 100)) {
            fail("RANG cannot be switched off");
        }
    }
    if (!quick && !errors()) {
        __out(PORT_TIMECTL, -ARMED - RANG);
        interrupts_on();
        int keys = dos_breakmode(0);       /* the clock must not be left with the wrong time */
        midnight(2024, 2, 28, 3, &leap);
        midnight(1999, 12, 31, 5, &year);
        dos_breakmode(keys);
        interrupts_off();
    }
    give_back();
    note(quick ? "set, held, alarm, line 9" : "set, held, alarm, line 9, two midnights");
}

/* ---------------------------------------------------------------- the second interrupt chip */

/* An order that the disk refuses at once gives a pulse on line 2: a way to ring U9 whenever we like. */
static void ring_disk(void)
{
    __out(PORT_SECTORS, 0);
    __out(PORT_COMMAND, 1);
}

static void ring_mover(int control)
{
    static char room[9];
    __out(MOVER + 1, (int)room);
    __out(MOVER + 2, (int)room);
    __out(MOVER + 3, 9);
    __out(MOVER + 4, 1);
    __out(MOVER_VALUE, 5);
    __out(MOVER, control);
    while (__in(MOVER) == 1) {
    }
}

static void is_winner(int port, int right)
{
    if (__in(port) != right) {
        fail("CURRENT of %s is %d, not %d", port == PORT_CURRENT ? "U9" : "U24", __in(port), right);
    }
}

void test_second(void)
{
    static const int patterns[] = { 0, 9841, 1 + 9 + 81 + 729 + 6561, 3 + 27 + 243 + 2187 };
    int enabled;
    int enabled2;
    alone();
    enabled = __in(PORT_ENABLE);
    enabled2 = __in(PORT_ENABLE2);
    for (int i = 0; i < 4; i++) {
        __out(PORT_ENABLE2, patterns[i]);
        if (__in(PORT_ENABLE2) != patterns[i]) {
            fail("ENABLE of U24 is %d, not %d", __in(PORT_ENABLE2), patterns[i]);
        }
    }
    __out(PORT_ENABLE, 0);
    __out(PORT_ENABLE2, 0);
    is_winner(PORT_CURRENT2, -1);
    __out(PORT_PENDING2, 9841);
    for (int line = 12; line <= 17; line++) {
        if (__trit(__in(PORT_PENDING2), line - 9)) {
            fail("Line %d asks, but nothing is connected to it", line);
        }
    }
    interrupts_on();

    /* Line 10 by the block mover, and only when the order asks for it. */
    alone();
    __out(PORT_PENDING2, 3);
    ring_mover(FILL);
    if (comes(PORT_PENDING2, 1, 1, 50)) {
        fail("The block mover asks for an interrupt nobody ordered");
    }
    ring_mover(FILL + TELL);
    if (!comes(PORT_PENDING2, 1, 1, 50) || !takes(MOVER_LINE, 0)) {
        fail("No interrupt %d when the block mover is done", MOVER_LINE);
    }
    __out(PORT_PENDING2, 3);
    if (__trit(__in(PORT_PENDING2), 1)) {
        fail("Line %d cannot be acknowledged", MOVER_LINE);
    }
    interrupts_on();

    /* Line 9 by the alarm, together with line 10 and with line 2 of U9: the lowest number wins. */
    take_clock();
    while (__in(PORT_STATUS) == 1 || __trit(__in(PORT_PENDING), DISK_LINE) == 1) {
        give_back();                       /* the disk works again for somebody */
        dos_yield();
        take_clock();
    }
    ring_mover(FILL + TELL);
    if (!rings(&moments[0], &moments[1], 0) || !comes(PORT_PENDING2, 0, 1, 50)) {
        fail("No interrupt %d when the alarm goes off", CLOCK_LINE);
    } else {
        __out(PORT_ENABLE, 0);
        __out(PORT_ENABLE2, 4);
        is_winner(PORT_CURRENT2, CLOCK_LINE);
        __out(PORT_PENDING2, 1);
        if (__trit(__in(PORT_PENDING2), 0) != 1) {
            fail("Line %d was lost although the alarm holds it", CLOCK_LINE);
        }
        ring_disk();
        __out(PORT_ENABLE, 9);
        is_winner(PORT_CURRENT, DISK_LINE);
        if (!own_interrupt(DISK_LINE)) {
            fail("Line %d does not win over line %d", DISK_LINE, CLOCK_LINE);
        }
        __out(PORT_PENDING, 9);
        if (!own_interrupt(CLOCK_LINE)) {
            fail("Line %d does not win over line %d", CLOCK_LINE, MOVER_LINE);
        }
        __out(PORT_TIMECTL, -RANG);
        comes(PORT_TIMECTL, 3, 0, 50);
        __out(PORT_PENDING2, 1);
        is_winner(PORT_CURRENT2, MOVER_LINE);
        if (!own_interrupt(MOVER_LINE)) {
            fail("Line %d is not served after line %d", MOVER_LINE, CLOCK_LINE);
        }
    }
    __out(PORT_PENDING2, 3);
    __out(PORT_ENABLE, enabled);
    __out(PORT_ENABLE2, enabled2);
    give_back();
    note("lines 9 and 10, U9 first, 12 to 17 free");
}

/* ---------------------------------------------------------------- the orders of the disk */

struct refused { const char *what; int command; int sector; int address; int count; };

static void is_register(const char *name, int port, int right)
{
    if (__in(port) != right) {
        fail("%s is %d, not %d", name, __in(port), right);
    }
}

/* What was written to a sector must come back. The sector belongs to a file of ours that is deleted afterwards. */
static void try_writing(char *block)
{
    char path[20];
    struct dirent entry;
    int file;
    sprintf(path, "C:\\DIAG%d.TMP", dos_getpid());
    for (int i = 0; i < PAGE; i++) {
        block[i] = 27 * i - 9800;
    }
    file = dos_open(path, O_CREATE);
    dos_temporary(path);
    if (file < 0) {
        return;                            /* the disk is full or cannot be written: "Disk, drive C" says so */
    }
    if (dos_write(file, block, PAGE) == PAGE && dos_close(file) >= 0 && dos_sync() >= 0 && dos_stat(path, &entry) >= 0 && entry.cluster > 0) {
        alone();
        if (transfer(1, entry.cluster, (int)block + PAGE, 1) != 0 || memcmp(block, block + PAGE, PAGE)) {
            interrupts_on();
            fail("The file is not in sector %d, where it should be", entry.cluster);
        } else {
            for (int i = 0; i < PAGE; i++) {
                block[PAGE + i] = i % 2 ? i - 2188 : 2187 - i;
            }
            is_register("STATUS after writing", PORT_STATUS, transfer(2, entry.cluster, (int)block + PAGE, 1));
            is_register("SECTOR after writing", PORT_SECTOR, entry.cluster + 1);
            is_register("COUNT after writing", PORT_SECTORS, 0);
            transfer(1, entry.cluster, (int)block + 2 * PAGE, 1);
            for (int i = 0; i < PAGE; i++) {
                if (block[2 * PAGE + i] != block[PAGE + i]) {
                    fail("Tryte %d of a sector is %d, %d was written", i, block[2 * PAGE + i], block[PAGE + i]);
                    break;
                }
            }
            transfer(2, entry.cluster, (int)block, 1);
            interrupts_on();
        }
    }
    dos_delete(path);
}

void test_orders(void)
{
    int total = __in(PORT_SIZE);
    char *block = malloc(3 * PAGE);
    int at = (int)block;
    /* Only orders that do no harm if the chip carries them out by mistake: nothing here may write to a sector, except to itself.
       (2026-12-27: 3 was a wrong order once, and is "copy on the disk" now.) */
    struct refused orders[] = {
        { "COMMAND 0", 0, 1, 0, 1 }, { "COMMAND 4", 4, 1, 0, 1 }, { "COMMAND -1", -1, 1, 0, 1 },
        { "COUNT 0", 1, 1, 0, 0 }, { "COUNT -1", 1, 1, 0, -1 }, { "SECTOR -1", 1, -1, 0, 1 },
        { "One sector too far", 1, 0, 0, 1 }, { "The last sector and one more", 1, 0, 0, 2 },
        { "Over the upper end of RAM", 1, 1, RAM_END - PAGE + 2, 1 }, { "Below the lower end of RAM", 1, 1, -RAM_END - 1, 1 },
        { "Into the ROM", 1, 1, -1594323, 1 }, { "Into the video memory", 1, 1, 1594323, 1 },
        { "A copy onto itself", 3, 1, 1, 1 }, { "A copy behind the last sector", 3, 1, 0, 1 },
    };
    if (total <= 0 || block == NULL) {
        skip(block ? "there is no disk" : "too little memory is free");
        return;
    }
    orders[6].sector = total;
    orders[7].sector = total - 1;
    orders[13].address = total;
    alone();
    for (int i = 0; i < 14; i++) {
        struct refused *o = &orders[i];
        int where = o->address ? o->address : at;
        __out(PORT_PENDING, 9);
        __out(PORT_SECTOR, o->sector);
        __out(PORT_ADDRESS, where);
        __out(PORT_SECTORS, o->count);
        __out(PORT_COMMAND, o->command);
        if (__in(PORT_STATUS) != -1) {
            fail("%s: STATUS is %d, not -1", o->what, __in(PORT_STATUS));
            while (__in(PORT_STATUS) == 1) {
            }
        }
        if (__trit(__in(PORT_PENDING), DISK_LINE) != 1) {
            fail("%s: no interrupt tells of it", o->what);
        }
        __out(PORT_PENDING, 9);
    }
    is_register("STATUS of the last sector", PORT_STATUS, -1);
    transfer(1, total - 1, at, 1);
    is_register("STATUS of the last sector", PORT_STATUS, 0);
    is_register("SECTOR after it", PORT_SECTOR, total);

    /* A transfer moves its registers on, and nobody can change them while it runs. */
    __out(PORT_SECTOR, 5);
    __out(PORT_ADDRESS, at);
    __out(PORT_SECTORS, 3);
    __out(PORT_COMMAND, 1);
    is_register("STATUS during a transfer", PORT_STATUS, 1);
    __out(PORT_SECTOR, 1000);
    __out(PORT_ADDRESS, 1000);
    __out(PORT_SECTORS, 1000);
    __out(PORT_COMMAND, 0);
    while (__in(PORT_STATUS) == 1) {
    }
    __out(PORT_PENDING, 9);
    is_register("STATUS after three sectors", PORT_STATUS, 0);
    is_register("SECTOR after three sectors", PORT_SECTOR, 8);
    is_register("ADDRESS after three sectors", PORT_ADDRESS, at + 3 * PAGE);
    is_register("COUNT after three sectors", PORT_SECTORS, 0);
    interrupts_on();
    try_writing(block);
    free(block);
    note("14 refused, registers, a sector written");
}

/* ---------------------------------------------------------------- two chips on the bus */

#define SECTORS 9
#define PIECE   300

static void order_copy(int from, int to, int control)
{
    __out(MOVER + 1, from);
    __out(MOVER + 2, to);
    __out(MOVER + 3, PIECE);
    __out(MOVER + 4, 1);
    __out(MOVER, control);
}

static void fill_piece(char *at, int number)
{
    for (int i = 0; i < PIECE; i += 7) {
        at[i] = 19 * i - 100 * (number % 90);
    }
}

/* The disk fills one block while the block mover copies another one, and the processor is interrupted meanwhile. */
void test_together(void)
{
    char *block = malloc(2 * SECTORS * PAGE + 2 * PIECE);
    int once = (int)block;
    int again = once + SECTORS * PAGE;
    char *from = block + 2 * SECTORS * PAGE;
    char *to = from + PIECE;
    int rounds = quick ? 3 : 30;
    int copies = 0;
    int taken = 0;
    if (block == NULL || __in(PORT_SIZE) < 1000) {
        skip(block ? "there is no disk" : "too little memory is free");
        free(block);
        return;
    }
    for (int round = 0; round < rounds; round++) {
        int sector = __in(PORT_SIZE) - 27 * (rounds - round);
        alone();
        __out(PORT_PENDING2, 3);
        if (takes(MOVER_LINE, 0)) {        /* the first call also makes the table of vectors, which takes a while */
            fail("Interrupt %d comes although nobody asks for it", MOVER_LINE);
        }
        transfer(1, sector, again, SECTORS);          /* alone, to compare with */
        __out(PORT_PENDING2, 3);
        fill_piece(from, copies);
        __out(PORT_SECTOR, sector);
        __out(PORT_ADDRESS, once);
        __out(PORT_SECTORS, SECTORS);
        __out(PORT_COMMAND, 1);
        do {
            order_copy((int)from, (int)to, COPY_UP + TELL);
            while (__in(MOVER) == 1) {
            }
            taken += takes(MOVER_LINE, 0) && __in(PORT_STATUS) == 1;
            __out(PORT_PENDING2, 3);
            for (int i = 0; i < PIECE; i++) {
                if (to[i] != from[i]) {
                    fail("Copied during a transfer: tryte %d is %d, not %d", i, to[i], from[i]);
                    break;
                }
            }
            fill_piece(from, ++copies);
        } while (__in(PORT_STATUS) == 1);
        __out(PORT_PENDING, 9);
        if (__in(PORT_STATUS)) {
            fail("Sector %d cannot be read", sector);
        }
        interrupts_on();
        {
            int place = same_block(once, again, SECTORS * PAGE);
            if (place >= 0) {
                fail("Sector %d is different while the block mover works", sector + place / PAGE);
            }
        }
        progress(round, rounds);
    }
    if (taken < rounds) {
        fail("%d interrupts during %d transfers, not at least %d", taken, rounds, rounds);
    }
    free(block);
    note("%d copies, %d interrupts in %d transfers", copies, taken, rounds);
}

/* ---------------------------------------------------------------- wires on the header */

#define PULSES 50
#define PERIOD 2000

/* Each counter gives pulses once, and the two others count the edges at their pin IN. Returns the number of wires, and
   writes the last two that belong together. -1: another program uses a counter. */
static int counter_wires(int *source, int *target)
{
    int wires = 0;
    for (int giver = -1; giver <= 1; giver++) {
        for (int n = -1; n <= 1; n++) {
            if (counter_start(n, n == giver ? PERIOD : 100000, n == giver ? PERIOD / 2 : 0, n == giver ? COUNT_CYCLES : COUNT_EDGES) < 0) {
                while (--n >= -1) {
                    counter_stop(n);
                }
                return -1;
            }
        }
        {
            int start = read_cycles();
            while (read_cycles() - start < PULSES * PERIOD) {
            }
        }
        for (int n = -1; n <= 1; n++) {
            int edges = n == giver ? 0 : 100000 - counter_read(n);
            if (edges > 1) {               /* one comes from the other listener, whose own pin goes up as it starts */
                wires++;
                *source = giver;
                *target = n;
                if (edges < PULSES - 2 || edges > PULSES + 5) {
                    fail("Counter %d gives %d pulses, and counter %d counts %d", giver, PULSES, n, edges);
                }
            }
        }
        for (int n = -1; n <= 1; n++) {
            counter_stop(n);
        }
    }
    return wires;
}

/* On the bench somebody can put a wire from one pin of J10 to another. Each pin is an output once, and those that follow
   it are connected. Without a wire there is nothing to test, and "Pins" has tested the outputs. */
void test_wires(void)
{
    int found = 0;
    int first = -1;
    int second = -1;
    int source;
    int target;
    int counters = counter_wires(&source, &target);
    if (counters < 0) {
        skip("another program uses a counter");
        return;
    }
    if (pins_mode(-MAX_WORD) < 0) {
        skip("another program uses pins");
        return;
    }
    for (int pin = 0; pin < 18; pin++) {
        int follows = MAX_WORD;            /* + for each pin that was always as this one */
        int mine = PIN_TRIT(pin);
        pins_mode(2 * mine - MAX_WORD);
        for (int level = -1; level <= 1; level++) {
            int now;
            pins_write(mine, level * mine);
            dos_yield();
            now = pins_read();
            if (__trit(now, pin) != level) {
                fail("Pin %d is %d, not %d", pin, __trit(now, pin), level);
            }
            for (int other = 0; other < 18; other++) {
                if (__trit(now, other) != level && __trit(follows, other) == 1) {
                    follows -= PIN_TRIT(other);
                }
            }
        }
        follows -= __trit(follows, pin) == 1 ? mine : 0;
        for (int other = 0; other < 18; other++) {
            if (__trit(follows, other) == 1) {
                found++;
                first = first < 0 ? pin : first;
                second = second < 0 ? other : second;
            }
        }
        pins_write(mine, 0);
    }
    pins_mode(-MAX_WORD);
    if (found == 0 && counters == 0) {
        skip("no wire from one pin to another");
        return;
    }
    if (found == 0) {
        note("counter %d counts what %d gives", target, source);
        return;
    }
    if (found % 2) {
        fail("The wire between pin %d and pin %d leads only one way", first, second);
    }
    note("%d wires, the first from pin %d to %d%s", found / 2, first, second, counters ? "; counters too" : "");
}

/* ---------------------------------------------------------------- the disk copies by itself */

#define COPY_SECTORS 3
#define OWN      6                         /* sectors of our file */
#define TOO_NEAR 2                         /* sectors from one place to the other, for a copy of three */

/* The disk must have in the sectors of our file what `right` says: for each of them, which sector of `first` it is like. */
static void has_sectors(int sector, const char *first, char *room, const char *right, const char *what)
{
    transfer(1, sector, (int)room, OWN);
    for (int i = 0; i < OWN; i++) {
        if (memcmp(room + i * PAGE, first + right[i] * PAGE, PAGE)) {
            fail("%s: sector %d of 6 should be %s", what, i + 1, right[i] == i ? "as before" : "a copy");
            return;
        }
    }
}

/* Order 3. All sectors here belong to one file of ours, so even a chip that gets everything wrong spoils nothing else, as
   long as it writes where it is told to. */
void test_copies(void)
{
    static const char before[] = { 0, 1, 2, 3, 4, 5 };
    static const char after[] = { 0, 1, 2, 0, 1, 5 };
    char path[20];
    struct dirent entry;
    char *block = malloc(2 * OWN * PAGE);
    char *room = block + OWN * PAGE;
    int file;
    if (block == NULL) {
        skip("too little memory is free");
        return;
    }
    sprintf(path, "C:\\DIAG%d.TMP", dos_getpid());
    for (int i = 0; i < OWN * PAGE; i++) {
        block[i] = 7 * i + i / PAGE - 9000;    /* no two sectors are alike */
    }
    file = dos_open(path, O_CREATE);
    dos_temporary(path);
    if (file < 0 || dos_write(file, block, OWN * PAGE) != OWN * PAGE || dos_close(file) < 0 || dos_sync() < 0
        || dos_stat(path, &entry) < 0 || entry.cluster <= 0) {
        skip("no file can be written to drive C");
        dos_delete(path);
        free(block);
        return;
    }
    alone();
    if (transfer(1, entry.cluster, (int)room, OWN) || memcmp(block, room, OWN * PAGE)) {
        interrupts_on();                   /* some of these sectors are not ours: hands off */
        skip("no six free sectors in a row on drive C");
    } else {
        is_register("STATUS after a copy", PORT_STATUS, transfer(3, entry.cluster, entry.cluster + 3, 2));
        is_register("STATUS after a copy", PORT_STATUS, 0);
        is_register("SECTOR after a copy", PORT_SECTOR, entry.cluster + 2);
        is_register("ADDRESS after a copy", PORT_ADDRESS, entry.cluster + 5);
        is_register("COUNT after a copy", PORT_SECTORS, 0);
        has_sectors(entry.cluster, block, room, after, "Copied");
        interrupts_on();
        alone();
        transfer(2, entry.cluster, (int)block, OWN);
        for (int back = 0; back < 2; back++) {
            int from = entry.cluster + (back ? TOO_NEAR : 0);
            int to = entry.cluster + (back ? 0 : TOO_NEAR);
            if (transfer(3, from, to, COPY_SECTORS) != -1) {
                fail("A copy over its own source is not refused");
            }
            has_sectors(entry.cluster, block, room, before, "Refused");
        }
        transfer(2, entry.cluster, (int)block, OWN);
        interrupts_on();
        note("two sectors copied, two overlaps refused");
    }
    dos_delete(path);
    free(block);
}

/* ---------------------------------------------------------------- the math chip */

#define MATH         144                   /* COMMAND, STATUS; then A, B, RESULT and the trits of a mantissa */
#define MATH_A       145
#define MATH_B       146
#define MATH_RESULT  147
#define MATH_THERE   148
#define MATH_TELL    9                     /* added to an order: interrupt line 11 when it is done */
#define MATH_LINE    11

/* The library without the chip. A float travels as the word it is stored in. */
int __fadd_soft(int a, int b);
int __fsub_soft(int a, int b);
int __fmul_soft(int a, int b);
int __fdiv_soft(int a, int b);
int __fcmp(int a, int b);
int __ffrom(int n);
int __fint(int a);

/* One order from beginning to end. The kernel uses the chip as well, for other programs, so interrupts are off. */
static int calculate(int order, int a, int b, int *status)
{
    int start;
    interrupts_off();
    __out(MATH_A, a);
    __out(MATH_B, b);
    __out(MATH, order);
    start = read_cycles();
    while ((*status = __in(MATH)) > 0) {
        if (read_cycles() - start > 1000) {
            fail("Order %d never ends, STATUS is %d", order, *status);
            break;
        }
    }
    a = __in(MATH_RESULT);
    interrupts_on();
    return a;
}

static void calculates(int order, const char *sign, int a, int b, int right)
{
    int status;
    int level;
    int result = calculate(order, a, b, &status);
    if (result != right) {
        fail("%d %s %d is %d, not %d", a, sign, b, result, right);
    }
    level = order == 2 || order == -4 || order == -2 ? (right > 0) - (right < 0) : __fcmp(right, 0);
    if (__trit(status, 0) != level) {
        fail("%d %s %d: the sign in STATUS is %d", a, sign, b, __trit(status, 0));
    }
}

static void all_orders(int a, int b)
{
    calculates(1, "+", a, b, __fadd_soft(a, b));
    calculates(-1, "-", a, b, __fsub_soft(a, b));
    calculates(3, "*", a, b, __fmul_soft(a, b));
    calculates(-3, "/", a, b, __fdiv_soft(a, b));
    calculates(2, "against", a, b, __fcmp(a, b));
    calculates(-4, "cut, and", a, b, __fint(a));
    calculates(4, "as a float, and", a, b, __ffrom(a));
}

static int as_word(float x)
{
    return *(int *)&x;
}

/* STATUS says what became of a result that does not fit. */
static void says(const char *what, int order, float a, float b, int place, int level)
{
    int status;
    calculate(order, as_word(a), as_word(b), &status);
    if (__trit(status, place) != level) {
        fail("%s: trit %d of STATUS is %d, not %d", what, place, __trit(status, place), level);
    }
}

void test_math(void)
{
    static const float edges[] = { 0.0, 1.0, -1.0, 1.5, 0.3333333, -2.75, 1594323.0, 1e19, -1e19, 1e-19, -1e-19, 193710244.0 };
    static const float halves[] = { 2.4, 2.6, -2.4, -2.6, 0.2, -0.7 };
    static const int nearest[] = { 2, 3, -2, -3, 0, -1 };
    int count = sizeof(edges) / sizeof(edges[0]);
    int rounds = quick ? 200 : 3000;
    int status;
    int there = __in(MATH_THERE);
    if (there == 0) {
        skip("U25 is not in its socket, see the Hardware page");
        return;
    }
    if (there != 14) {
        fail("Port 148 is %d, not 14", there);
    }
    for (int i = 0; i < count; i++) {
        for (int j = 0; j < count; j++) {
            all_orders(as_word(edges[i]), as_word(edges[j]));
        }
    }
    for (int i = 0; i < rounds; i++) {
        /* Whole numbers of all sizes, divided by each other, give every exponent and full mantissas. */
        int a = __ffrom((rand() * 19683 + rand()) >> (i % 17));
        int b = __ffrom((rand() * 19683 + rand()) >> (rand() % 17));
        all_orders(a, b);
        all_orders(__fdiv_soft(b, a), a);
        progress(i, rounds);
    }
    for (int i = 0; i < 6; i++) {
        calculates(-2, "rounded, and", as_word(halves[i]), 0, nearest[i]);
    }
    says("A product that is too large", 3, 1e19, 1e19, 1, 1);
    says("A product that is too small", 3, 1e-19, 1e-19, 1, -1);
    says("A product that fits", 3, 2.0, 3.0, 1, 0);
    says("A division by 0", -3, 1.0, 0.0, 2, 1);
    says("A division by 2", -3, 1.0, 2.0, 2, 0);

    interrupts_off();
    __out(PORT_PENDING2, 9);
    takes(MATH_LINE, 0);                   /* the first call makes the table of vectors */
    calculate(1, 0, 0, &status);
    interrupts_off();
    if (takes(MATH_LINE, 0)) {
        fail("Interrupt %d comes although nobody asked for it", MATH_LINE);
    }
    __out(PORT_PENDING2, 9);
    __out(MATH, -3 + MATH_TELL);
    while (__in(MATH) > 0) {               /* no HLT: a line that is broken would never wake us */
    }
    if (!takes(MATH_LINE, 0)) {
        fail("The end of a division makes no interrupt %d", MATH_LINE);
    }
    __out(PORT_PENDING2, 9);
    interrupts_on();
    note("%d results as the library has them, line 11", 7 * (count * count + 2 * rounds));
}

/* --- the binary coprocessor --- */

#define BIN          135
#define BIN_NUMBER   136
#define BIN_SECOND   137
#define BIN_HALF     138
#define BIN_BYTES    134
#define BIN_LOW      133
#define BIN_UPPER    132
#define BIN_THERE    131

static void binary(int port, int value)
{
    int start = read_cycles();
    __out(port, value);
    while (__in(BIN) > 0) {
        if (read_cycles() - start > 1000) {
            fail("A write of %d to port %d never ends", value, port);
            return;
        }
    }
}

/* One order with two numbers of 32 bits. The kernel uses the chip as well, for other programs, so interrupts are off. */
static void binary_order(int *r, const int *a, const int *b, int order)
{
    interrupts_off();
    for (int i = 1; i >= 0; i--) {
        binary(BIN_HALF, a[i]);
        binary(BIN_HALF + 1, b[i]);
    }
    binary(BIN, order);
    for (int i = 1; i >= 0; i--) {
        binary(BIN, -3);
        r[i] = __in(BIN_NUMBER);
    }
    interrupts_on();
}

static void same_bits(const char *what, const int *a, const int *b, const int *is, const int *right)
{
    if (is[0] != right[0] || is[1] != right[1]) {
        fail("%04x%04x %s %04x%04x is %04x%04x, not %04x%04x", a[1], a[0], what, b[1], b[0], is[1], is[0], right[1], right[0]);
    }
}

void test_binary(void)
{
    static const char text[] = "12345678";     /* its CRC-32 is 9AE0DAAF on every computer */
    int rounds = quick ? 60 : 600;
    int a[2], b[2], r[2], right[2], places[2];
    if (__in(BIN_THERE) != 32) {
        fail("Port %d is %d, not 32", BIN_THERE, __in(BIN_THERE));
    }
    for (int i = 0; i < rounds; i++) {
        int n = rand() * 2 - 193710244;
        for (int k = 0; k < 2; k++) {
            a[k] = i < 4 ? 65535 * ((k ? i / 2 : i) % 2) : rand() % 65536;
            b[k] = i < 4 ? 65535 - a[k] : rand() % 65536;
        }
        binary_order(r, a, b, 1);
        u32_and(right, a, b);
        same_bits("and", a, b, r, right);
        binary_order(r, a, b, 2);
        u32_or(right, a, b);
        same_bits("or", a, b, r, right);
        binary_order(r, a, b, 3);
        u32_xor(right, a, b);
        same_bits("exclusive or", a, b, r, right);
        binary_order(r, a, b, 5);
        u32_add(right, a, b);
        same_bits("+", a, b, r, right);
        binary_order(r, a, b, 6);
        u32_sub(right, a, b);
        same_bits("-", a, b, r, right);
        places[0] = i % 32;
        places[1] = 0;
        binary_order(r, a, places, 12);
        u32_rol(right, a, i % 32);
        same_bits("turned by", a, places, r, right);

        /* quotient * b + rest is a again, for all sizes of b */
        b[0] = b[0] % (i % 4 ? 256 : 65536) + 1;
        b[1] = i % 3 ? 0 : b[1];
        interrupts_off();
        binary(BIN_HALF, a[1]);
        binary(BIN_HALF, a[0]);
        binary(BIN_HALF + 1, b[1]);
        binary(BIN_HALF + 1, b[0]);
        binary(BIN, 8);
        binary(BIN, 13);                   /* the rest */
        for (int k = 1; k >= 0; k--) {
            binary(BIN, -3);
            places[k] = __in(BIN_NUMBER);
        }
        interrupts_on();
        if (u32_compare(places, b) >= 0) {
            fail("The rest of %04x%04x / %04x%04x is too large", a[1], a[0], b[1], b[0]);
        }
        binary_order(r, a, b, 8);
        binary_order(r, r, b, 7);
        u32_add(r, r, places);
        same_bits("divided and multiplied by", a, b, r, a);

        /* a whole number on its way in and out */
        interrupts_off();
        binary(BIN_NUMBER, n);
        binary(BIN, -2);
        n -= __in(BIN_NUMBER);
        interrupts_on();
        if (n) {
            fail("A whole number comes back from binary with a difference of %d", n);
        }
        progress(i, rounds);
    }
    interrupts_off();
    __out(BIN_LOW, 21523360);              /* 16 ones */
    __out(BIN_UPPER, 21523360);
    for (int i = 0; i < 8; i += 2) {
        binary(BIN_BYTES, text[i] + text[i + 1] * 19683);
    }
    binary(BIN, 4);
    r[0] = __in(BIN_LOW);
    r[1] = __in(BIN_UPPER);
    interrupts_on();
    if (r[0] != bits(0xDAAF) || r[1] != bits(0x9AE0)) {
        fail("The checksum of eight bytes is %t %t", r[1], r[0]);
    }
    note("%d results as the library has them, CRC-32", 9 * rounds);
}
