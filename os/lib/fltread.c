/* fltread.c - from decimal text to float.
   The result is the float nearest to what is written, to the last trit. That needs whole numbers of up to 120 trits:
   the text is a fraction such as 15/10, and the fraction is divided digit by digit. The numbers are arrays of int
   with 8 trits in each, lowest first. */
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <sys.h>
#include "internal.h"

#define PIECES 16
#define BASE   6561                    /* 3^8 */
#define DIGITS 24                      /* decimal digits that are used; of the others only whether there is one counts */

/* a = a * by + carry. Returns what runs over at the top. */
int __grow(int *a, int count, int by, int carry)
{
    while (count--) {
        int n = *a * by + carry;
        carry = n >> 8;
        n -= carry << 8;
        if (n < 0) {                   /* >> goes to the nearest, but these digits shall not be negative */
            n += BASE;
            carry--;
        }
        *a++ = n;
    }
    return carry;
}

int __big_compare(const int *a, const int *b, int count)
{
    for (int i = count - 1; i >= 0; i--) {
        if (a[i] != b[i]) {
            return a[i] <=> b[i];
        }
    }
    return 0;
}

void __big_subtract(int *a, const int *b, int count)
{
    int borrow = 0;
    for (int i = 0; i < count; i++) {
        int n = a[i] - b[i] - borrow;
        borrow = n < 0;
        a[i] = borrow ? n + BASE : n;
    }
}

/* The float nearest to top / bottom: returns its mantissa and sets the exponent. Neither number may be 0. */
int __big_nearest(int *top, int *bottom, int count, int *exponent)
{
    int e = 0;
    int m = 0;
    int up;
    while (__big_compare(top, bottom, count) >= 0) {
        __grow(bottom, count, 3, 0);
        e++;
    }
    while (__big_compare(top, bottom, count) < 0) {
        __grow(top, count, 3, 0);
        e--;
    }
    /* Now the fraction is at least 1 and less than 3. */
    for (int i = 0; i < 14; i++) {
        if (i) {
            __grow(top, count, 3, 0);
        }
        m *= 3;
        while (__big_compare(top, bottom, count) >= 0) {
            __big_subtract(top, bottom, count);
            m++;
        }
    }
    __grow(top, count, 2, 0);
    up = __big_compare(top, bottom, count) > 0;     /* more than a half is left */
    if (m + up > 2391484) {
        int last = m % 3;
        m = m / 3 + (last == 2 || last == 1 && up);
        e++;
    } else {
        m += up;
    }
    *exponent = e;
    return m;
}

/* Like strtod: takes the number at the start of s, and end is set behind it. */
int __fread(const char *s, char **end)
{
    int top[PIECES];
    int bottom[PIECES];
    const char *start = s;
    const char *p;
    int negative;
    int seen = 0;                      /* any digit */
    int used = 0;                      /* significant digits taken into top */
    int rest = 0;                      /* a digit that is not 0 was left out */
    int point = 0;
    int e = 0;                         /* the power of ten that belongs to top */
    int written = 0;                   /* the exponent in the text */
    while (isspace(*s)) {
        s++;
    }
    negative = *s == '-';
    if (negative || *s == '+') {
        s++;
    }
    memset(top, 0, sizeof(top));
    memset(bottom, 0, sizeof(bottom));
    for (;; s++) {
        int c = *s;
        if (c == '.' && !point) {
            point = 1;
            continue;
        }
        if (c < '0' || c > '9') {
            break;
        }
        seen = 1;
        if (used < DIGITS) {
            if (used || c != '0') {
                used++;
                __grow(top, PIECES, 10, c - '0');
            }
            e -= point;
        } else {
            rest |= c != '0';
            e += !point;
        }
    }
    if (end) {
        *end = (char *)(seen ? s : start);
    }
    if (!seen) {
        return 0;
    }
    p = s + 1;
    if (*s == 'e' || *s == 'E') {
        int minus = *p == '-';
        if (minus || *p == '+') {
            p++;
        }
        if (*p >= '0' && *p <= '9') {
            while (*p >= '0' && *p <= '9') {
                if (written < 9999) {
                    written = written * 10 + *p - '0';
                }
                p++;
            }
            if (end) {
                *end = (char *)p;
            }
            e += minus ? -written : written;
        }
    }
    if (used == 0) {
        return 0;
    }
    if (rest) {                        /* it only has to be a little more */
        __grow(top, PIECES, 10, 1);
        used++;
        e--;
    }
    if (used + e < -20) {              /* less than 10^-20 */
        return 0;
    }
    if (used + e > 20) {
        errno = E_INVALID;
        return __fpack(negative ? -1 : 1, 99);
    }
    bottom[0] = 1;
    while (e > 0) {
        __grow(top, PIECES, 10, 0);
        e--;
    }
    while (e < 0) {
        __grow(bottom, PIECES, 10, 0);
        e++;
    }
    used = __big_nearest(top, bottom, PIECES, &e);
    return __fpack(negative ? -used : used, e);
}

float strtod(const char *s, char **end)
{
    int word = __fread(s, end);
    return *(float *)&word;            /* the same trits, seen as a float */
}

float atof(const char *s)
{
    return strtod(s, NULL);
}
