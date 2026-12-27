/* decimal.c - real numbers from and to decimal text. */
#include <string.h>
#include "real.h"

#define DIGITS 12                      /* a real holds this many decimal digits for certain */
#define SHOWN  10                      /* and PRINT shows this many, so that 0.1 + 0.2 is 0.3 */

static struct real tens[13];           /* 10^0 to 10^12, all exact */

/* For whole numbers from 10^11 to 10^12, whose exponents are 23 to 25 */
static const int per_million[3] = { 282430, 847289, 2541866 };         /* 3^(exponent + 1) / 1,000,000 */

/* r = r * 10^n */
static void scale(struct real *r, int n)
{
    struct real factor;
    struct real power;
    int left = n < 0 ? -n : n;
    if (left > 4600) {                 /* 10^4700 is too large for a real, although 1E-4690 * 10^4700 is not */
        scale(r, n / 2);
        n -= n / 2;
        left = n < 0 ? -n : n;
    }
    if (tens[0].high == 0) {
        real_from(&tens[0], 1);
        real_from(&power, 10);
        for (int i = 1; i <= 12; i++) {
            tens[i] = tens[i - 1];
            real_mul(&tens[i], &power);
        }
    }
    if (left <= 12) {
        factor = tens[left];
    } else {                           /* 10^29 = 10^5 * 10^8 * 10^16: square 10^8 again and again */
        factor = tens[left % 8];
        power = tens[8];
        for (left /= 8; left; left /= 2) {
            if (left % 2) {
                real_mul(&factor, &power);
            }
            if (left > 1) {
                struct real again;
                again = power;
                real_mul(&power, &again);
            }
        }
    }
    if (n < 0) {
        real_div(r, &factor);
    } else {
        real_mul(r, &factor);
    }
}

/* Reads "12", "1.5", ".5E-3". The digits are collected as one whole number of up to 12 digits, so there is only one
   rounding, in the division by a power of ten at the end. */
int real_parse(struct real *r, const char *text)
{
    const char *p = text;
    int parts[2];
    struct real rest;
    int used = 0;                      /* digits taken */
    int seen = 0;                      /* digits read */
    int power = 0;
    int behind = 0;
    int negative = 0;
    parts[0] = 0;
    parts[1] = 0;
    if (*p == '-' || *p == '+') {
        negative = *p++ == '-';
    }
    for (;; p++) {
        if (*p == '.' && !behind) {
            behind = 1;
        } else if (*p >= '0' && *p <= '9') {
            seen++;
            if (used < DIGITS) {
                if (used || *p != '0') {
                    parts[used / 6] = parts[used / 6] * 10 + *p - '0';
                    used++;
                }
                power -= behind;
            } else {
                power += !behind;
            }
        } else {
            break;
        }
    }
    if (seen == 0) {
        return 0;
    }
    if (*p == 'E' || *p == 'e') {
        const char *q = p + 1;
        int down = 0;
        int n = 0;
        if (*q == '-' || *q == '+') {
            down = *q++ == '-';
        }
        if (*q >= '0' && *q <= '9') {
            while (*q >= '0' && *q <= '9') {
                n = n < 10000 ? n * 10 + *q - '0' : n;
                q++;
            }
            power += down ? -n : n;
            p = q;
        }
    }
    real_from(r, parts[0]);
    if (used > 6) {
        scale(r, used - 6);
        real_from(&rest, parts[1]);
        real_add(r, &rest);
    }
    if (r->high && power) {
        if (power > 4700) {
            fail("The number is too large");
        }
        if (power < -4720) {
            r->high = 0;
            r->low = 0;
            r->exp = 0;
        } else {
            scale(r, power);
        }
    }
    if (negative) {
        real_neg(r);
    }
    return p - text;
}

static void put_digits(char *to, int number)
{
    for (int i = 5; i >= 0; i--) {
        int rest = number / 10;
        to[i] = '0' + number - rest * 10;
        number = rest;
    }
}

/* The value is 0.d1 d2 ... d12 * 10^point. The sign is left out. */
int real_digits(const struct real *r, char *digits)
{
    struct real t;
    struct real whole;
    int point;
    int first;
    int second;
    digits[DIGITS] = 0;
    if (r->high == 0) {
        memset(digits, '0', DIGITS);
        return 1;
    }
    t = *r;
    real_abs(&t);
    point = t.exp * 4771 / 10000;      /* the logarithm of 3 is 0.4771 */
    scale(&t, DIGITS - 1 - point);
    for (;;) {                         /* the guess may be wrong by one */
        whole = t;
        real_round(&whole);
        if (real_compare(&whole, &tens[DIGITS]) >= 0) {
            real_div(&t, &tens[1]);
            point++;
        } else if (real_compare(&whole, &tens[DIGITS - 1]) < 0) {
            real_mul(&t, &tens[1]);
            point--;
        } else {
            break;
        }
    }
    /* A whole number of 12 digits, cut into two halves. For the first one, 18 trits are enough to divide by a million.
       The second one is what is left. Both parts of that difference are larger than a word, but what a word loses at its
       left end is the same in both: words count in a circle. */
    first = __mulh(whole.high, per_million[whole.exp - 23]);
    second = (whole.high << (whole.exp - 17)) + (whole.low >> (26 - whole.exp)) - first * 1000000;
    if (second < 0) {
        second += 1000000;
        first--;
    } else if (second >= 1000000) {
        second -= 1000000;
        first++;
    }
    put_digits(digits, first);
    put_digits(digits + 6, second);
    return point + 1;
}

/* Keeps so many digits and rounds the last one of them. */
int round_digits(char *digits, int keep, int point)
{
    int i = keep;
    if (keep >= DIGITS) {
        return point;
    }
    if (keep < 0) {
        memset(digits, '0', DIGITS);
        return point;
    }
    if (digits[keep] >= '5') {
        while (i > 0 && digits[i - 1] == '9') {
            digits[--i] = '0';
        }
        if (i > 0) {
            digits[i - 1]++;
        } else {                       /* 999 has become 1000 */
            digits[0] = '1';
            point++;
            keep = keep ? keep : 1;
        }
    }
    memset(digits + keep, '0', DIGITS - keep);
    return point;
}

void real_format(const struct real *r, char *text)
{
    char digits[DIGITS + 1];
    int point = real_digits(r, digits);
    int count = DIGITS;
    int exponent = 0;
    int shown = 0;
    if (point > DIGITS || !real_is_whole(r)) {
        point = round_digits(digits, SHOWN, point);
    }
    while (count > 1 && digits[count - 1] == '0') {
        count--;
    }
    if (r->high < 0) {
        *text++ = '-';
    }
    if (point > DIGITS || point < -3) {
        exponent = point - 1;
        point = 1;
    }
    if (point <= 0) {
        *text++ = '0';
        *text++ = '.';
        while (point++ < 0) {
            *text++ = '0';
        }
        point = 99;
    }
    while (shown < count || shown < point && point < 99) {
        if (shown == point) {
            *text++ = '.';
        }
        *text++ = shown < count ? digits[shown] : '0';
        shown++;
    }
    if (exponent) {
        char number[6];
        int n = 0;
        *text++ = 'E';
        *text++ = exponent < 0 ? '-' : '+';
        if (exponent < 0) {
            exponent = -exponent;
        }
        while (exponent || n < 2) {
            number[n++] = '0' + exponent % 10;
            exponent /= 10;
        }
        while (n) {
            *text++ = number[--n];
        }
    }
    *text = 0;
}
