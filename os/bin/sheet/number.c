/* number.c - decimal numbers with a fixed point. */
#include "sheet.h"
#include <wide.h>

#define MILLION 1000000

#define MOST_DIGITS 21                     /* with the sign; more than two words can hold */

static const int tens[PLACES + 1] = { 1, 10, 100, 1000, 10000, 100000, 1000000 };

void number_set(int *n, int value)
{
    int million[2];
    wide_set(million, MILLION, 2);
    wide_set(n, value, 2);
    wide_mul(n, n, million, 2);
}

int number_read(const char *s, int *n)
{
    char digits[MOST_DIGITS + PLACES + 1];
    int count = 0;
    int places = -1;                       /* behind the point; -1 before it */
    int i = *s == '-' || *s == '+';
    int any = 0;
    int up = 0;
    if (*s == '-') {
        digits[count++] = '-';
    }
    for (; s[i] >= '0' && s[i] <= '9' || s[i] == '.' && places < 0; i++) {
        if (s[i] == '.') {
            places = 0;
            continue;
        }
        any = 1;
        if (places == PLACES) {
            up = up ? up : s[i] >= '5' ? 1 : -1;            /* the seventh place decides, once */
            continue;
        }
        places += places >= 0;
        if (count == MOST_DIGITS) {
            return -1;
        }
        if (s[i] != '0' || count > (digits[0] == '-')) {
            digits[count++] = s[i];
        }
    }
    if (!any) {
        return 0;
    }
    for (places = places < 0 ? 0 : places; places < PLACES; places++) {
        digits[count++] = '0';
    }
    digits[count] = 0;
    if (count == (*s == '-')) {
        wide_set(n, 0, 2);
    } else if (wide_read(n, digits, 2) == 0) {
        return -1;
    }
    if (up > 0) {
        int one[2];
        wide_set(one, *s == '-' ? -1 : 1, 2);
        if (wide_add(n, n, one, 2)) {
            return -1;
        }
    }
    return i;
}

/* Divides four words by a number up to 9841, tryte by tryte as on paper, and returns the rest, which is the nearest one to 0.
   That is far quicker than wide_divide(). */
static int divide_small(int *x, int by)
{
    char *digit = (char *)x;
    int rest = 0;
    int carry = 0;
    int quotient[8];
    int half = (by - 1) / 2;
    for (int i = 7; i >= 0; i--) {
        int now = rest * 19683 + digit[i];
        int q = now / by;
        rest = now - q * by;
        if (rest > half) {
            rest -= by;
            q++;
        } else if (rest < -half) {
            rest += by;
            q--;
        }
        quotient[i] = q;
    }
    for (int i = 0; i < 8; i++) {
        int now = quotient[i] + carry;
        carry = now >> 9;
        digit[i] = now - (carry << 9);
    }
    return rest;
}

/* Divides by a * b and rounds to nearest, a half away from 0. */
static void divide(int *x, int a, int b)
{
    int zero[4];
    int one[4];
    int direction;
    int rest;
    wide_set(zero, 0, 4);
    direction = wide_compare(x, zero, 4);
    rest = divide_small(x, a);
    rest = divide_small(x, b) * a + rest;
    if (2 * rest > a * b || 2 * rest == a * b && direction > 0) {
        wide_set(one, 1, 4);
        wide_add(x, x, one, 4);
    } else if (2 * rest < -a * b || 2 * rest == -a * b && direction < 0) {
        wide_set(one, -1, 4);
        wide_add(x, x, one, 4);
    }
}

static void widen(int *to, const int *n)
{
    to[0] = n[0];
    to[1] = n[1];
    to[2] = to[3] = 0;                     /* the sign is in the trits already */
}

static int narrow(int *n, const int *from)
{
    n[0] = from[0];
    n[1] = from[1];
    return from[2] || from[3];
}

int number_mul(int *r, const int *a, const int *b)
{
    int x[4];
    int y[4];
    widen(x, a);
    widen(y, b);
    wide_mul(x, x, y, 4);
    divide(x, 1000, 1000);
    return narrow(r, x);
}

int number_div(int *r, const int *a, const int *b)
{
    int x[4];
    int y[4];
    int rest[4];
    int zero[4];
    int whole;
    wide_set(zero, 0, 4);
    widen(x, a);
    widen(y, b);
    if (wide_compare(y, zero, 4) < 0) {
        wide_neg(x, x, 4);
        wide_neg(y, y, 4);
    }
    memcpy(rest, y, sizeof(rest));
    if (divide_small(rest, 1000) == 0 && divide_small(rest, 1000) == 0 && rest[1] == 0 && rest[0] <= 9841) {
        whole = rest[0];                   /* a whole number: the million is in both of them */
        divide(x, whole, 1);
        return narrow(r, x);
    }
    wide_set(rest, MILLION, 4);
    wide_mul(x, x, rest, 4);
    whole = wide_compare(x, zero, 4);
    wide_divide(x, rest, x, y, 4);
    wide_add(rest, rest, rest, 4);
    if (whole < 0) {
        wide_neg(rest, rest, 4);
    }
    if (wide_compare(rest, y, 4) >= 0) {
        wide_set(rest, whole, 4);
        wide_add(x, x, rest, 4);
    }
    return narrow(r, x);
}

void number_text(const int *n, int places, char *to)
{
    char digits[30];
    int x[4];
    int zero[4];
    char *d = digits + sizeof(digits);
    int length;
    int whole;
    int shown = places < 0 ? PLACES : places;
    widen(x, n);
    wide_set(zero, 0, 4);
    if (shown < PLACES) {
        int away = PLACES - shown;
        divide(x, tens[away > 3 ? 3 : away], tens[away > 3 ? away - 3 : 0]);
    }
    if (wide_compare(x, zero, 4) < 0) {
        *to++ = '-';
        wide_neg(x, x, 4);
    }
    *--d = 0;
    do {                                   /* three digits at a time */
        int three = divide_small(x, 1000);
        if (three < 0) {
            int one[4];
            three += 1000;
            wide_set(one, -1, 4);
            wide_add(x, x, one, 4);
        }
        for (int i = 0; i < 3; i++) {
            *--d = '0' + three % 10;
            three /= 10;
        }
    } while (wide_compare(x, zero, 4) > 0);
    while (*d == '0') {
        d++;
    }
    length = strlen(d);
    whole = length - shown;
    if (whole <= 0) {
        *to++ = '0';
    }
    for (int i = 0; i < whole; i++) {
        *to++ = d[i];
    }
    if (shown) {
        char *point = to;
        *to++ = '.';
        for (int i = whole; i < length; i++) {
            *to++ = i < 0 ? '0' : d[i];
        }
        if (places < 0) {
            while (to[-1] == '0') {
                to--;
            }
            to = to == point + 1 ? point : to;
        }
    }
    *to = 0;
}
