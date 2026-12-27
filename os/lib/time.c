/* time.c - dates. Day 0 is 1 January 2026, a Thursday. */
#include <time.h>
#include <stdlib.h>
#include <string.h>
#include <stdio.h>
#include <limits.h>
#include <sys.h>

#define DAY 86400
#define LAST_DAY (INT_MAX / DAY)           /* 2242: so many whole days fit in a word of seconds */
#define SANE (INT_MAX / 3)                 /* two of these can be added */

static struct tm shared;                   /* localtime returns this one every time, as in standard C */
static const char month_names[] = "JanFebMarAprMayJunJulAugSepOctNovDec";
static const char day_names[] = "SunMonTueWedThuFriSat";

static int is_leap(int year)
{
    return year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
}

static int days_in(int month, int year)
{
    if (month == 1) {
        return 28 + is_leap(year);
    }
    return month == 3 || month == 5 || month == 8 || month == 10 ? 30 : 31;
}

static int too_far(void)
{
    errno = E_INVALID;
    return -1;
}

int clock(void)
{
    return __syscall(SYS_MILLIS, 0, 0, 0, 0);
}

int time(int *result)
{
    struct datetime now;
    struct tm t;
    int seconds;
    __syscall(SYS_GETTIME, (int)&now, 0, 0, 0);
    t.tm_year = now.year - 1900;
    t.tm_mon = now.month - 1;
    t.tm_mday = now.day;
    t.tm_hour = now.hour;
    t.tm_min = now.minute;
    t.tm_sec = now.second;
    seconds = mktime(&t);
    if (result) {
        *result = seconds;
    }
    return seconds;
}

/* Fields may be outside their usual range, so "day + 30" works. Whatever does not fit in a word of seconds is refused,
   before anything can overflow. */
int mktime(struct tm *when)
{
    int year = when->tm_year;
    int month = when->tm_mon;
    int days = when->tm_mday;
    int hour = when->tm_hour;
    int minute = when->tm_min;
    int rest = when->tm_sec;
    int seconds;
    int i;
    if (abs(month) > SANE || abs(days) > SANE || abs(hour) > SANE || abs(minute) > SANE || abs(rest) > SANE ||
        abs(year) > SANE) {
        return too_far();
    }
    year += 1900 + month / 12;
    month %= 12;
    if (month < 0) {
        month += 12;
        year--;
    }
    if (year < 1 || year > 9999) {
        return too_far();
    }
    minute += rest / 60;
    hour += minute / 60;
    days += hour / 24 - 1;
    rest = hour % 24 * 3600 + minute % 60 * 60 + rest % 60;
    for (i = 2026; i < year; i++) {
        days += 365 + is_leap(i);
    }
    for (i = year; i < 2026; i++) {
        days -= 365 + is_leap(i);
    }
    for (i = 0; i < month; i++) {
        days += days_in(i, year);
    }
    /* Both parts get the same sign, so that neither the check nor the sum can overflow. */
    while (rest < 0 && days > 0) {
        rest += DAY;
        days--;
    }
    while (rest > 0 && days < 0) {
        rest -= DAY;
        days++;
    }
    if (abs(days) > LAST_DAY || abs(days * DAY) > INT_MAX - abs(rest)) {
        return too_far();
    }
    seconds = days * DAY + rest;
    *when = *localtime(&seconds);          /* fills in the day of the week and of the year */
    return seconds;
}

struct tm *localtime(const int *when)
{
    int days = *when / DAY;
    int rest = *when % DAY;
    int year = 2026;
    int month = 0;
    if (rest < 0) {                        /* before 2026: the division rounded towards 0 */
        rest += DAY;
        days--;
    }
    shared.tm_hour = rest / 3600;
    shared.tm_min = rest / 60 % 60;
    shared.tm_sec = rest % 60;
    shared.tm_wday = ((days + 4) % 7 + 7) % 7;
    while (days < 0) {
        year--;
        days += 365 + is_leap(year);
    }
    while (days >= 365 + is_leap(year)) {
        days -= 365 + is_leap(year);
        year++;
    }
    shared.tm_year = year - 1900;
    shared.tm_yday = days;
    while (days >= days_in(month, year)) {
        days -= days_in(month, year);
        month++;
    }
    shared.tm_mon = month;
    shared.tm_mday = days + 1;
    return &shared;
}

char *asctime(const struct tm *when)
{
    static char text[27];
    strftime(text, sizeof(text), "%a %b %d %H:%M:%S %Y\n", when);
    return text;
}

int strftime(char *to, int size, const char *format, const struct tm *when)
{
    int used = 0;
    while (*format) {
        char part[9];
        part[0] = *format;
        part[1] = 0;
        if (*format == '%' && format[1]) {
            format++;
            switch (*format) {
            case 'Y': sprintf(part, "%d", when->tm_year + 1900); break;
            case 'm': sprintf(part, "%02d", when->tm_mon + 1); break;
            case 'd': sprintf(part, "%02d", when->tm_mday); break;
            case 'H': sprintf(part, "%02d", when->tm_hour); break;
            case 'M': sprintf(part, "%02d", when->tm_min); break;
            case 'S': sprintf(part, "%02d", when->tm_sec); break;
            case 'j': sprintf(part, "%03d", when->tm_yday + 1); break;
            case 'a': strlcpy(part, day_names + 3 * when->tm_wday, 4); break;
            case 'b': strlcpy(part, month_names + 3 * when->tm_mon, 4); break;
            default:  part[0] = *format;
            }
        }
        if (used + strlen(part) >= size) {
            return 0;
        }
        strcpy(to + used, part);
        used += strlen(part);
        format++;
    }
    to[used] = 0;
    return used;
}
