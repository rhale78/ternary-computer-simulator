/* service.c - what programs without a system can ask the ROM for.
 *
 * INT 16 are the services of the BIOS: number in A, arguments in B to E, answer in A. os/lib/bios.h has functions for them.
 * INT 33 is the door of TernDOS. Behind it are the calls here that a simple program needs, so that printf, malloc and a key work as
 * usual; everything else gets E_INVALID. */
#include "rom.h"

/* --- time and sound --- */

/* When a second ends while we read, everything is read once more. */
int get_time(struct datetime *t)
{
    do {
        t->second = __in(PORT_SECOND);
        t->year = __in(PORT_YEAR);
        t->month = __in(PORT_MONTH);
        t->day = __in(PORT_DAY);
        t->hour = __in(PORT_HOUR);
        t->minute = __in(PORT_MINUTE);
        t->weekday = __in(PORT_WEEKDAY);
    } while (__in(PORT_SECOND) != t->second);
    t->millis = __in(PORT_MILLIS) % 1000;
    return 0;
}

static int days_of(int year, int month)
{
    return month == 2 ? 28 + (year % 4 == 0 && (year % 100 || year % 400 == 0)) : 30 + ((month + (month > 7)) % 2);
}

int set_time(struct datetime *t)
{
    int days = 2;                           /* 1 January 1980 was a Tuesday */
    if (t->year < 1980 || t->year > 2099 || t->month < 1 || t->month > 12 || t->day < 1 || t->day > days_of(t->year, t->month)
        || t->hour < 0 || t->hour > 23 || t->minute < 0 || t->minute > 59 || t->second < 0 || t->second > 59) return -1;
    for (int year = 1980; year < t->year; year++) days += 337 + days_of(year, 2);
    for (int month = 1; month < t->month; month++) days += days_of(t->year, month);
    __out(PORT_TIMECTL, 1);                 /* HOLD */
    __out(PORT_YEAR, t->year);
    __out(PORT_MONTH, t->month);
    __out(PORT_DAY, t->day);
    __out(PORT_HOUR, t->hour);
    __out(PORT_MINUTE, t->minute);
    __out(PORT_SECOND, t->second);
    __out(PORT_WEEKDAY, (days + t->day - 1) % 7);
    __out(PORT_TIMECTL, -1);
    return 0;
}

int sound(int voice, int hertz, int volume)
{
    __out(PORT_VOICE, voice);
    __out(PORT_ENVELOPE, 0);
    __out(PORT_SIDE, 0);
    __out(PORT_WAVE, -1);
    __out(PORT_VOLUME, volume);
    __out(PORT_FREQUENCY, hertz);
    return 0;
}

int quiet(void)
{
    for (int voice = -1; voice <= 1; voice++) sound(voice, 0, 0);
    return 0;
}

static int power(int what)
{
    __out(PORT_POWER, what);
    for (;;) {
    }
}

static int ended(int code)
{
    VARS->cause = 0;
    VARS->epc = code;
    VARS->back = 1;
    return rom_again();
}

static int upper_ram(void)
{
    int *p = (int *)UPPER_RAM;
    int kept = *p;
    int there;
    *p = 4711;
    there = *p == 4711;
    *p = kept;
    return there ? 4782969 : 0;
}

static int info(int what)
{
    switch (what) {
    case 0: return 1;                       /* the version of these services */
    case 1: return __in(PORT_CLOCK);
    case 2: return 1594323;
    case 3: return upper_ram();
    case 4: return __in(PORT_DISKSTATUS) == -2 ? 0 : __in(PORT_DISKSIZE);
    case 5: return VARS->first_free;
    }
    return -1;
}

/* Text in a colour, or 0 for the one that was used last. */
static int in_colour(int attr)
{
    if (attr) VARS->attr = attr;
    return 0;
}

int bios_service(int a, int b, int c, int d, int e)
{
    switch (a) {
    case 0:  return info(b);
    case 1:  in_colour(c); return put(b);
    case 2:  in_colour(c); return text((char *)b);
    case 3:  return b < 0 ? VARS->row * COLS + VARS->col : go(b, c);
    case 4:  return clear(b);
    case 5:  return key(b);
    case 6:  poll(); return b >= 0 && b < 243 ? VARS->down[b] : -1;
    case 7:  return disk(READ, b, c, d);
    case 8:  return disk(WRITE, b, c, d);
    case 9:  return get_time((struct datetime *)b);
    case 10: return set_time((struct datetime *)b);
    case 11: return wait_ms(b);
    case 12: return __in(PORT_MILLIS);
    case 13: return sound(b, c, d);
    case 14: return __in(PORT_RANDOM);
    case 15: return cursor(b);
    case 16: return ended(b);
    case 17: return b == 1 || b == 2 ? power(b) : -1;
    }
    return -1;
}

/* --- as in TernDOS --- */

static int dos_read_keys(char *to, int n)
{
    int i = 0;
    if (VARS->line_left == 0) {
        int length = read_line(VARS->line, COLS);
        put('\n');
        length = length < 0 ? 0 : length;
        VARS->line[length] = '\n';
        VARS->line_at = 0;
        VARS->line_left = length + 1;
    }
    while (i < n && VARS->line_left) {
        to[i++] = VARS->line[VARS->line_at++];
        VARS->line_left--;
    }
    return i;
}

/* Whole pages, one behind the other. Only the last block comes back: who ends gives back everything anyway. */
static int dos_alloc(int size)
{
    int at = VARS->heap;
    if (size < 1 || size > RAM_TOP - at - 10) return 0;
    *(int *)at = size;
    VARS->heap = at + 2 + size;
    return at + 2;
}

static int dos_free(int at)
{
    if (at <= VARS->first_free || at >= VARS->heap) return E_INVALID;
    if (at + ((int *)at)[-1] == VARS->heap) VARS->heap = at - 2;
    return 0;
}

static int dos_voice(int hertz, int wave, int volume, int voice)
{
    if (voice == 0) {                       /* dos_beep: hertz and milliseconds */
        sound(0, hertz, 9);
        wait_ms(wave);
        return sound(0, 0, 0);
    }
    if (voice < 1 || voice > 3 || hertz < 0 || volume < 0 || volume > 13) return E_INVALID;
    sound(voice - 2, hertz, volume);
    __out(PORT_WAVE, wave);
    return 0;
}

static int dos_screen(struct coninfo *i)
{
    i->cols = COLS;
    i->rows = ROWS;
    i->page = (int)SCREEN;
    i->attr = VARS->attr;
    i->col = VARS->col;
    i->row = VARS->row;
    i->console = 0;
    return 0;
}

int bios_dos(int a, int b, int c, int d, int e)
{
    switch (a) {
    case SYS_EXIT:     return ended(b);
    case SYS_GETPID:   return 1;
    case SYS_SLEEP:    return wait_ms(b);
    case SYS_YIELD:    return 0;
    case SYS_ALLOC:    return dos_alloc(b);
    case SYS_FREE:     return dos_free(b);
    case SYS_READ:     return b == 0 ? dos_read_keys((char *)c, d) : E_BADHANDLE;
    case SYS_WRITE:
        if (b != 1 && b != 2) return E_BADHANDLE;
        for (int i = 0; i < d; i++) put(((char *)c)[i]);
        return d;
    case SYS_CONINFO:  return dos_screen((struct coninfo *)b);
    case SYS_GOTOXY:   return go(b, c);
    case SYS_SETCOLOR: in_colour(b); return 0;
    case SYS_CLEAR:    return clear(0);
    case SYS_CURSOR:   return cursor(b);
    case SYS_READKEY:  return key(b != 0);
    case SYS_GETTIME:  return get_time((struct datetime *)b);
    case SYS_MILLIS:   return __in(PORT_MILLIS);
    case SYS_BEEP:     return dos_voice(b, c, d, e);
    case SYS_RANDOM:   return __in(PORT_RANDOM);
    case SYS_REBOOT:   return b == 1 || b == 2 ? power(b) : E_INVALID;
    case SYS_HELD:     poll(); return b >= 0 && b < 243 ? VARS->down[b] : E_INVALID;
    }
    return E_INVALID;
}
