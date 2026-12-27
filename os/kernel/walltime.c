/* walltime.c - the date and the time of day. The chip U23 keeps them, so all that is here is reading it, setting it, and
 * its one alarm for all who wait for a time. (Until 2026-12-26 nothing could set the clock, and the difference was here.) */
#include "kernel.h"

static char month_days[] = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };
static int alarm_on;            /* somebody waits for the chip's alarm, which is set to ... */
static int alarm_day;
static int alarm_second;

static int days_of(int year, int month)
{
    return month_days[month - 1] + (month == 2 && year % 4 == 0 && (year % 100 || year % 400 == 0));
}

/* Days since the start of 1900, which was a Monday */
static int day_number(struct datetime *t)
{
    int days = t->day - 1;
    for (int year = 1900; year < t->year; year++) days += 337 + days_of(year, 2);
    for (int month = 1; month < t->month; month++) days += days_of(t->year, month);
    return days;
}

static int second_number(struct datetime *t)
{
    return (t->hour * 60 + t->minute) * 60 + t->second;
}

/* When a second ends while we read, everything is read once more: 13:59:59 must not become 13:00:00. */
void wall_time(struct datetime *t)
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
}

static int bad_time(struct datetime *t)
{
    return bad_source(t, sizeof(struct datetime))
        || t->year < 1980 || t->year > 2099 || t->month < 1 || t->month > 12 || t->day < 1 || t->day > days_of(t->year, t->month)
        || t->hour < 0 || t->hour > 23 || t->minute < 0 || t->minute > 59 || t->second < 0 || t->second > 59;
}

/* Into the clock or into its alarm, whichever the ports lead to. */
static void write_fields(struct datetime *t)
{
    __out(PORT_YEAR, t->year);
    __out(PORT_MONTH, t->month);
    __out(PORT_DAY, t->day);
    __out(PORT_HOUR, t->hour);
    __out(PORT_MINUTE, t->minute);
    __out(PORT_SECOND, t->second);
}

/* From 1980 to 2099. NULL: the time of the host again. */
int set_wall_time(struct datetime *t)
{
    if (t == NULL) {
        __out(PORT_TIMECTL, TIME_HOST);
        return 0;
    }
    if (bad_time(t)) return E_INVALID;
    int f = irq_off();
    __out(PORT_TIMECTL, TIME_HOLD);
    write_fields(t);
    __out(PORT_WEEKDAY, (day_number(t) + 1) % 7);
    __out(PORT_TIMECTL, -TIME_HOLD);
    irq_restore(f);
    return 0;
}

/* Sleeps until the clock shows this time or a later one. The alarm is set to the earliest time that anybody waits for. When it
   goes off, all wake up and compare for themselves; who is too early sets it again. So a clock that is set back does no harm. */
int wait_until(struct datetime *when)
{
    struct datetime now;
    int result = 0;
    if (bad_time(when)) return E_INVALID;
    struct datetime end = *when;
    int day = day_number(&end);
    int second = second_number(&end);
    int f = irq_off();
    for (;;) {
        wall_time(&now);
        int today = day_number(&now);
        if (result < 0 || today > day || (today == day && second_number(&now) >= second)) break;
        if (!alarm_on || day < alarm_day || (day == alarm_day && second < alarm_second)) {
            alarm_on = 1;
            alarm_day = day;
            alarm_second = second;
            __out(PORT_TIMECTL, TIME_ALARM - TIME_ARMED);       /* not armed while only half of it is there */
            write_fields(&end);
            __out(PORT_TIMECTL, TIME_ARMED - TIME_ALARM);
        }
        result = sleep_on(&alarm_on, 1);
    }
    irq_restore(f);
    return result;
}

/* The alarm has gone off. It does so at once when its time was over already as it was set, so nobody waits for what is past.
   (Until 2026-12-26 the chip had no interrupt line, and the timer looked once a second.) */
void alarm_interrupt(void)
{
    __out(PORT_TIMECTL, -TIME_RANG);
    alarm_on = 0;
    wakeup(&alarm_on);
}
