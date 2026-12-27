/* clocktext.c - reads a date or a time that somebody has typed. For DATE, TIME and BASIC. */
#include <dos.h>
#include <stdlib.h>
#include <string.h>

/* Numbers of at most `digits` digits with one of the signs between them. Returns how many there are, 0 when it is something
   else. lengths: of each number */
static int numbers(const char *p, const char *signs, int digits, int *values, int *lengths)
{
    for (int count = 0; count < 3; p++) {
        int length = strspn(p, "0123456789");
        if (length == 0 || length > digits) {
            return 0;
        }
        values[count] = atoi(p);
        lengths[count++] = length;
        p += length;
        if (*p == 0) {
            return count;
        }
        if (strchr(signs, *p) == NULL) {
            return 0;
        }
    }
    return 0;
}

int date_read(const char *text, struct datetime *t)
{
    int n[3];
    int lengths[3];
    int first;                         /* 1: the year comes first */
    int year;
    if (numbers(text, "-/", 4, n, lengths) != 3) {
        return 0;
    }
    first = lengths[0] == 4;
    year = first ? 0 : 2;
    if (lengths[year] % 2 || lengths[first] > 2 || lengths[first + 1] > 2) {
        return 0;
    }
    t->year = n[year] + (lengths[year] == 4 ? 0 : n[year] < 80 ? 2000 : 1900);
    t->month = n[first];
    t->day = n[first + 1];
    return 1;
}

int time_read(const char *text, struct datetime *t)
{
    int n[3] = { 0, 0, 0 };
    int lengths[3];
    if (numbers(text, ":", 2, n, lengths) == 0) {
        return 0;
    }
    t->hour = n[0];
    t->minute = n[1];
    t->second = n[2];
    return 1;
}
