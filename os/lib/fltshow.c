/* fltshow.c - %f, %e and %g of printf.
   A float is a whole number times a power of three. To see its decimal digits it is written as a long number with 13
   pieces of 8 trits, of which the lowest 7 stand behind the point. Dividing the part before the point by ten gives its
   digits from the last one to the first; multiplying the part behind the point by ten pushes out one digit after the
   other. Nothing is lost on the way, so every digit is right. */
#include <string.h>
#include <ctype.h>
#include "internal.h"

#define PIECES   13
#define FRACTION 7                     /* so many of them are behind the point */
#define BASE     6561                  /* 3^8 */
#define MOST     40                    /* places behind the point that are worked out; zeros follow */
#define ROOM     70                    /* 20 digits before the point, 40 behind it, and some to spare */

/* The digits of size (a float above 0), rounded: `places` behind the point, or in all when `counted` is set. Returns
   how many there are. *point is where the point belongs: behind so many digits, or that many zeros before them. */
static int digits_of(int size, char *digits, int places, int counted, int *point)
{
    int n[PIECES];
    int mantissa = size @ 2391484;
    int shift = (size >> 14) - 13 + 8 * FRACTION;
    int count = 0;
    int wanted;
    int up;
    int next;
    int high = PIECES - 1;             /* the highest piece that is not 0 */
    memset(n, 0, sizeof(n));
    n[shift / 8] = mantissa;
    next = PIECES - shift / 8;         /* 14 trits, moved by 7 at most: three pieces */
    if (next > 3) {
        next = 3;
    }
    __grow(n + shift / 8, next, 1, 0);
    __grow(n + shift / 8, next, 1 << shift % 8, 0);
    while (high >= FRACTION && n[high] == 0) {
        high--;
    }
    /* Before the point: the digits come out backwards. */
    for (;;) {
        int rest = 0;
        int any = 0;
        for (int i = high; i >= FRACTION; i--) {
            int part = rest * BASE + n[i];
            n[i] = part / 10;
            rest = part - n[i] * 10;
            any |= n[i];
        }
        if (rest == 0 && !any) {
            break;                     /* no number of a float ends here with a 0 in front: that one is not wanted */
        }
        memmove(digits + 1, digits, count);
        digits[0] = rest;
        count++;
        if (!any) {
            break;
        }
    }
    *point = count;
    wanted = counted ? places : count + places;
    if (counted && count == 0) {       /* 0.00012: the first digit is the first one that is not 0 */
        while ((next = __grow(n, FRACTION, 10, 0)) == 0) {
            --*point;
        }
        digits[count++] = next;
    }
    if (count > wanted) {              /* some digits before the point are too many */
        next = digits[wanted];
        up = next > 5;
        if (next == 5) {
            up = digits[wanted - 1] % 2;                   /* exactly a half goes to the even number, */
            for (int i = wanted + 1; i < count; i++) {
                up |= digits[i];                           /* but is it exactly a half? */
            }
            for (int i = 0; i < FRACTION; i++) {
                up |= n[i];
            }
        }
    } else {
        while (count < wanted) {
            digits[count++] = __grow(n, FRACTION, 10, 0);
        }
        up = __grow(n, FRACTION, 2, 0);                    /* a half never ends in ternary, so there is no "exactly" */
    }
    if (up) {
        int i = wanted;
        while (--i >= 0 && digits[i] == 9) {
            digits[i] = 0;
        }
        if (i >= 0) {
            digits[i]++;
        } else {                       /* 9.99 became 10.00 */
            memmove(digits + 1, digits, wanted);
            digits[0] = 1;
            ++*point;
            wanted += !counted;
        }
    }
    return wanted;
}

/* Writes a float without its sign. kind is e, f or g, or a capital one. Returns the length. */
static int show(int value, char *to, int kind, int precision)
{
    char digits[ROOM];
    char *start = to;
    int letter = tolower(kind);
    int point = 1;
    int count = 0;
    int zeros = 0;                     /* asked for, but behind everything that is worked out */
    if (precision < 0) {
        precision = 6;
    }
    if (letter == 'g' && precision == 0) {
        precision = 1;
    }
    if (precision > MOST) {
        zeros = precision - MOST;
        precision = MOST;
    }
    if (value << 4 < 0) {              /* the shift drops the exponent; what stays has the sign */
        value = __fneg(value);
    }
    memset(digits, 0, ROOM);
    if (value) {
        count = digits_of(value, digits, precision + (letter == 'e'), letter != 'f', &point);
    } else {
        count = precision + (letter != 'g');
    }
    if (letter == 'g') {
        while (count > 1 && digits[count - 1] == 0) {
            count--;
        }
        zeros = 0;
        letter = point < -3 || point > precision ? 'e' : 'f';
        precision = letter == 'e' ? count - 1 : count > point ? count - point : 0;
    }
    if (letter == 'e') {
        int power = point - 1;
        *to++ = '0' + digits[0];
        if (precision) {
            *to++ = '.';
        }
        for (int i = 1; i <= precision; i++) {
            *to++ = '0' + digits[i];
        }
        memset(to, '0', zeros);
        to += zeros;
        *to++ = isupper(kind) ? 'E' : 'e';
        *to++ = power < 0 ? '-' : '+';
        power = power < 0 ? -power : power;
        *to++ = '0' + power / 10;
        *to++ = '0' + power % 10;
        return to - start;
    }
    if (point <= 0) {
        *to++ = '0';
    }
    for (int i = point < 0 ? point : 0; i < point + precision; i++) {
        if (i == point) {
            *to++ = '.';
        }
        *to++ = i >= 0 && i < count ? '0' + digits[i] : '0';
    }
    memset(to, '0', zeros);
    return to + zeros - start;
}

/* The compiler sends every float through this function on its way to a function with "...", such as printf. So
   printf can do without this file in all programs that show no floats, and there it stays out of the .EXE. */
int __fpass(int value)
{
    __show_float = show;
    return value;
}
