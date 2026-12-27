/* tercet_at.c - `at "12:30"`, a watch on the time of the day. Only a program with an `at` has this.

   It has a sleeper of its own. The alarm of the clock wakes it, so a program that waits only for a time of the day does
   nothing until then. It cannot be called back: what comes up for an earlier time is left to the clock thread. */
#include <tercet.h>
#include <string.h>
#include <stdlib.h>
#include <dos.h>
#include <thread.h>

#define DAY 86400000

static int alarm_day;                      /* a time of the day in seconds, and its day as days_of() counts them */
static int alarm_time;
static int alarm_waits;                    /* the thread sleeps until then */
static int alarm_runs;
static sem_t alarm_planned;

static int days_in(int year, int month)
{
    return month == 2 ? 28 + (year % 4 == 0) : month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
}

/* Days since 1 January 1980, up to the year 2099. */
static int days_of(const struct datetime *t)
{
    int days = (t->year - 1980) * 365 + (t->year - 1977) / 4 + t->day - 1;
    for (int m = 1; m < t->month; m++) {
        days += days_in(t->year, m);
    }
    return days;
}

static int alarm_thread(void *unused)
{
    for (;;) {
        struct datetime t;
        int days = alarm_day;              /* so many are left */
        memset(&t, 0, sizeof(t));
        t.year = 1980;
        while (days >= 365 + (t.year % 4 == 0)) {
            days -= 365 + (t.year++ % 4 == 0);
        }
        t.month = 1;
        while (days >= days_in(t.year, t.month)) {
            days -= days_in(t.year, t.month++);
        }
        t.day = days + 1;
        t.hour = alarm_time / 3600;
        t.minute = alarm_time / 60 % 60;
        t.second = alarm_time % 60;
        if (dos_wait_until(&t) < 0) {
            dos_sleep(500);
        }
        alarm_waits = 0;
        __t_tell();
        sem_wait(&alarm_planned);
    }
}

/* The next time of an `at`: w->there is the time of the day and w->maybe the day. */
static struct t_watch *next_alarm;
static int today;
static int second;

static void look_at_clock(struct datetime *t)
{
    dos_gettime(t);
    today = days_of(t);
    second = (t->hour * 60 + t->minute) * 60 + t->second;
}

/* "12:30" or "12:30:15" in seconds. */
static int time_of_day(int text, int line)
{
    char *p = ((struct t_text *)text)->at;
    int part[3];
    int count = 0;
    part[2] = 0;
    while (count < 3) {
        if (*p < '0' || *p > '9') {
            break;
        }
        part[count++] = strtol(p, &p, 10);
        if (*p != ':') {
            break;
        }
        p++;
    }
    if (count < 2 || *p || p[-1] == ':' || part[0] > 23 || part[1] > 59 || part[2] > 59) {
        t_failc("'at' needs a time like \"12:30\" or \"12:30:15\"", line);
    }
    return (part[0] * 60 + part[1]) * 60 + part[2];
}

/* AT_BEGIN: `argument` is the text with the time. AT_LOOK: has its time come? -> the reaction.
   AT_PLAN: when has the clock thread to look? In so many ms, or AT_SLEEPS: the sleeper sees to it. It is sent to sleep only when
   the program waits (`argument`), as nobody can call it back. AT_PLANNED: all have been asked. */
static int at(struct t_watch *w, int what, int argument)
{
    struct datetime t;
    int left;
    if (what == AT_PLANNED) {
        if (next_alarm) {
            alarm_day = next_alarm->maybe;
            alarm_time = next_alarm->there;
            alarm_waits = 1;
            next_alarm = NULL;
            if (alarm_runs) {
                sem_post(&alarm_planned);
            } else {
                __t_thread(alarm_thread, &alarm_runs);
            }
        }
        return 0;
    }
    look_at_clock(&t);
    if (what == AT_BEGIN) {
        w->there = time_of_day(argument, w->site->line);
        w->maybe = today + (second >= w->there);
        return 0;
    }
    left = w->maybe - today;
    if (what == AT_LOOK) {
        int come = left < 0 || left == 0 && second >= w->there;
        if (come || left > 2) {            /* more than two days: somebody has set the clock back, it had been wrong */
            w->maybe = today + (second >= w->there);
        }
        return come ? w->yes : 0;
    }
    left = left > 1 ? DAY : left < 0 ? 0 : left * DAY + (w->there - second) * 1000 - t.millis;
    if (left <= 0) {
        return 0;
    }
    if (alarm_waits) {
        return alarm_day < w->maybe || alarm_day == w->maybe && alarm_time <= w->there ? AT_SLEEPS : left;
    }
    if (!argument) {
        return left;
    }
    if (next_alarm == NULL || w->maybe < next_alarm->maybe || w->maybe == next_alarm->maybe && w->there < next_alarm->there) {
        next_alarm = w;
    }
    return AT_SLEEPS;
}

/* At the start of a program with an `at`. */
int t_at_on(void)
{
    __t_at = at;
    return 0;
}
