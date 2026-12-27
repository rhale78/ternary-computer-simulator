/* real.c - adding, multiplying, dividing and comparing real numbers. The format is explained in real.h.

   While a result is being worked out it stands in two words: `high` with 18 trits and `low` with 13, which are
   the 9 trits that will be stored and 4 more. Whatever lies further right is cut off, which rounds it.
   x << n is x * 3^n without its leftmost trits. Where only the right end counts, as in the rest of a division,
   they need not be there. */
#include "real.h"

#define LOW_TRITS 13
#define EXTRA     4                    /* of these are cut off at the end */
#define TRIT17    129140163            /* 3^17, the weight of the first trit of a word */
#define NORMAL    64570081             /* the first trit of a word is 0 up to here: (3^17 - 1) / 2 */

/* Shifts the mantissa left until its first trit is not 0, cuts the extra trits off and stores the result. */
void real_pack(struct real *to, int high, int low, int exp)
{
    int carry = low >> LOW_TRITS;
    low -= carry << LOW_TRITS;
    high += carry;
    while (high <= NORMAL && high >= -NORMAL) {
        int size = high < 0 ? -high : high;
        int n;
        int top;
        if (high == 0) {
            if (low == 0) {
                to->high = 0;
                to->low = 0;
                to->exp = 0;
                return;
            }
            high = low;
            low = 0;
            exp -= LOW_TRITS;
            continue;
        }
        n = size > 7174453 ? 1 : size > 265720 ? 2 : size > 3280 ? 5 : 9;
        if (low) {
            top = low >> (LOW_TRITS - n);              /* the first n trits of low move over to high */
            low = (low << n) - (top << LOW_TRITS);
            high = (high << n) + top;
        } else {
            high <<= n;
        }
        exp -= n;
    }
    if (exp > 9841) {
        fail("The number is too large");
    }
    if (exp < -9841) {                                 /* too small to tell from 0 */
        high = 0;
        low = 0;
        exp = 0;
    }
    to->high = high;
    to->low = low >> EXTRA;
    to->exp = exp;
}

void real_from(struct real *to, int whole)
{
    real_pack(to, whole, 0, 17);
}

void real_neg(struct real *r)
{
    r->high = -r->high;
    r->low = -r->low;
}

void real_abs(struct real *r)
{
    if (r->high < 0) {
        real_neg(r);
    }
}

/* to = to + b * sign */
static void add(struct real *to, const struct real *b, int sign)
{
    int high = to->high;
    int low = to->low * 81;
    int exp = to->exp;
    int high2 = b->high * sign;
    int low2 = b->low * 81 * sign;
    int distance = exp - b->exp;
    int sum;
    if (high2 == 0) {
        return;
    }
    if (high == 0) {
        to->high = high2;
        to->low = b->low * sign;
        to->exp = b->exp;
        return;
    }
    if (distance < 0) {                                /* the first one shall be the larger one */
        sum = high;
        high = high2;
        high2 = sum;
        sum = low;
        low = low2;
        low2 = sum;
        exp = b->exp;
        distance = -distance;
    }
    if (distance > 31) {                               /* nothing would be left of the smaller one */
        to->high = high;
        to->low = low >> EXTRA;
        to->exp = exp;
        return;
    }
    /* Put the points above each other: shift the smaller one to the right. */
    while (distance) {
        int n = distance > LOW_TRITS ? LOW_TRITS : distance;
        int rest = high2 >> n;
        low2 = (low2 >> n) + (high2 << (LOW_TRITS - n)) - (rest << LOW_TRITS);
        high2 = rest;
        distance -= n;
    }
    low += low2;
    sum = low >> LOW_TRITS;
    low -= sum * 1594323;
    sum += high + high2;
    /* One trit more than a word holds? Then the sum has come out at the other end of the number line. */
    if (high > 0 ? sum <= 0 && high2 >= 0 : sum >= 0 && high2 <= 0) {
        int rest = sum >> 1;
        low = (low >> 1) + (sum - rest * 3) * 531441;
        sum = rest + (high > 0 ? TRIT17 : -TRIT17);
        exp++;
    }
    real_pack(to, sum, low, exp);
}

void real_add(struct real *to, const struct real *b)
{
    add(to, b, 1);
}

void real_sub(struct real *to, const struct real *b)
{
    add(to, b, -1);
}

/* The schoolbook way with the digits high and low:
       high * high                           36 trits, all of them count
     + high * low + low * high               9 places further right
     + low * low                             too small to be seen */
void real_mul(struct real *to, const struct real *b)
{
    int high = to->high;
    int high2 = b->high;
    int middle = __mulh(high, b->low * 19683) + __mulh(high2, to->low * 19683);
    real_pack(to, __mulh(high, high2), (high * high2 >> 5) + (middle >> 5), to->exp + b->exp + 1);
}

/* Long division as on paper, but with "digits" of 7 trits. The first 9 trits of both numbers tell the next digit
   nearly right. One that is a little too large or too small does no harm: what is left over may be negative,
   and so may the next digit, which then makes up for it. A binary computer needs a special trick for that. */
void real_div(struct real *to, const struct real *b)
{
    int b2 = b->high >> 9;                             /* the divisor in three pieces of 9 trits */
    int b1 = b->high - b2 * 19683;
    int b0 = b->low;
    int r2 = to->high >> 9;                            /* and what is left to divide */
    int r1 = to->high - r2 * 19683;
    int r0 = to->low;
    int digit[3];
    int i;
    if (b2 == 0) {
        fail("I cannot divide by zero");
    }
    if (to->high == 0) {
        return;
    }
    for (i = 0; i < 3; i++) {
        int q;
        int carry;
        r2 *= 2187;
        r1 *= 2187;
        q = (r2 + (r1 >> 9)) / b2;
        digit[i] = q;
        r0 = r0 * 2187 - q * b0;
        carry = r0 >> 9;
        r0 -= carry * 19683;
        r1 += carry - q * b1;
        carry = r1 >> 9;
        r1 -= carry * 19683;
        r2 += carry - q * b2;
    }
    i = digit[2] >> 5;
    real_pack(to, digit[0] * 19683 + digit[1] * 9 + i,
              (digit[2] - i * 243) * 6561 + (r2 * 6561 + (r1 >> 2)) / b2, to->exp - b->exp + 1);
}

/* Numbers that differ by less than 1 in about 10^11 count as equal, so that a loop with STEP 0.1 meets its end and
   a / 2 * 2 is a. PRINT shows them alike, too. (The language APL has always done this.) */
int real_compare(const struct real *a, const struct real *b)
{
    int sign = a->high <=> 0;
    int other = b->high <=> 0;
    int far = a->exp - b->exp;
    int high;
    if (sign != other || sign == 0) {
        return sign <=> other;
    }
    if (far) {
        /* 0.1111 and 1.---- are neighbours although their exponents differ */
        const struct real *small = far < 0 ? a : b;
        if (far <= 1 && far >= -1 && small->high * sign > 193710242) {
            struct real difference;
            difference = *a;
            add(&difference, b, -1);
            if (difference.high == 0 || difference.exp < small->exp - 23) {
                return 0;
            }
        }
        return (far <=> 0) * sign;
    }
    high = a->high - b->high;
    if (high > 1 || high < -1) {
        return high <=> 0;
    }
    high = high * 19683 + a->low - b->low;
    return high > 9 ? 1 : high < -9 ? -1 : 0;
}

/* Rounding to a whole number: cut off everything behind the point. Only a half needs care. It is 0.1111 ... for ever, and
   whether 2.5 is stored a little below or a little above depends on where it comes from. So halves are found, and all of
   them are rounded away from zero, as people expect it. */
int real_whole(const struct real *r)
{
    int n = 17 - r->exp;                               /* trits of high that lie behind the point */
    int whole;
    int rest;
    int half;
    if (n < 0) {
        fail("The number is too large for a whole number (193710244 is the limit)");
    }
    if (n > 18) {
        return 0;
    }
    whole = n > 13 ? r->high >> 13 >> (n - 13) : r->high >> n;
    half = n < 5 ? 121 >> (5 - n) : 193710244 >> (18 - n);              /* n trits + */
    rest = r->high - (n > 13 ? whole << 13 << (n - 13) : whole << n);
    if (rest == half && r->low > 9831 && whole >= 0) {
        whole++;
    } else if (rest == -half && r->low < -9831 && whole <= 0) {
        whole--;
    }
    return whole;
}

void real_round(struct real *r)
{
    int n = 26 - r->exp;
    if (n <= 0) {
        return;
    }
    if (n >= 27) {
        r->high = 0;
        r->low = 0;
        r->exp = 0;
    } else if (n > 9) {
        n -= 9;
        r->low = 0;
        if (n > 13) {
            r->high = r->high >> 13 >> (n - 13) << 13 << (n - 13);
        } else {
            r->high = r->high >> n << n;
        }
    } else {
        r->low = r->low >> n << n;
    }
}

int real_is_whole(const struct real *r)
{
    struct real whole;
    whole = *r;
    real_round(&whole);
    return whole.high == r->high && whole.low == r->low;
}

void real_floor(struct real *r)
{
    struct real whole;
    whole = *r;
    real_round(&whole);
    if (real_compare(&whole, r) > 0) {                 /* it was rounded up; 2.99999999999 counts as 3 */
        struct real one;
        real_from(&one, 1);
        real_sub(&whole, &one);
    }
    *r = whole;
}

void real_fix(struct real *r)
{
    if (r->high < 0) {
        real_neg(r);
        real_floor(r);
        real_neg(r);
    } else {
        real_floor(r);
    }
}
