/* time.h - dates and the stopwatch.
   An 18-trit word counts to 193 million, which is only about 6 years of seconds. So time() counts from the
   start of 2026 instead of 1970, and works from 11 November 2019, 23:35:56 to 21 February 2032, 00:24:04.
   The difference of two times that are more than 2242 days apart does not fit in a word either. */
#ifndef TIME_H
#define TIME_H

typedef int time_t;
typedef int clock_t;
#define CLOCKS_PER_SEC 1000

struct tm {
    int tm_sec;
    int tm_min;
    int tm_hour;
    int tm_mday;                   /* 1..31 */
    int tm_mon;                    /* 0..11 */
    int tm_year;                   /* years since 1900 */
    int tm_wday;                   /* 0 = Sunday */
    int tm_yday;                   /* 0..365 */
};

int   time(int *result);           /* -1 when the clock is set to a date outside this range */
int   clock(void);                 /* milliseconds since the machine was switched on */
int   mktime(struct tm *when);     /* outside this range: -1, errno is E_INVALID, and *when stays as it was */
struct tm *localtime(const int *when);
char *asctime(const struct tm *when);                 /* "Sun Mar 01 12:30:45 2026\n" */
int   strftime(char *to, int size, const char *format, const struct tm *when);   /* %Y %m %d %H %M %S %a %b %j %% */

#endif
