/* series.c - square root, exponential, logarithm and the functions of angles.

   All of them work the same way. First the number is brought into a small range by an exact rule; there a short
   polynomial gives the answer. The base of the format helps: the natural steps are thirds, not halves. */
#include "real.h"

/* Constants as { high, low, exp }. They were worked out with 50 digits and rounded to 27 trits. */
static const struct real log3 = { 141874970, 638, 0 };
static const struct real half_pi = { 67617631, 0, 1 };   /* the first 18 trits of pi / 2 */
static const struct real half_pi2 = { 88085758, 7117, -17 };   /* and the rest of it */
static const struct real two_by_pi = { 82213181, 3397, 0 };
static const struct real root3 = { 74559108, -2534, 1 };
static const struct real pi6 = { 67617631, 4475, 0 };

/* --- the short polynomials ---
   Here the numbers are known to be small, so their points can stay in one place, and the slow part of adding and
   multiplying, moving the point, falls away. A `wide` is worth (high + low / 3^13) / 3^16. */
struct wide {
    int high;
    int low;
};

/* 3^k / (2k + 1)!, for sin(x) / x with y = -x * x / 3 */
static const struct wide for_sin[7] = {
    { 43046721, 0 },
    { 21523361, -797161 },
    { 3228504, 119574 },
    { 230607, 691822 },
    { 9609, -569045 },
    { 262, 85938 },
    { 5, 62973 }
};

/* 3^k / (2k)!, for cos(x) with y = -x * x / 3 */
static const struct wide for_cos[8] = {
    { 43046721, 0 },
    { 64570082, -797161 },
    { 16142520, 597871 },
    { 1614252, 59787 },
    { 86478, -338438 },
    { 2883, -649010 },
    { 66, -775677 },
    { 1, 127374 }
};

/* 3^k / (k + 1)!, for (e^x - 1) / x with y = x / 3 */
static const struct wide for_exp[14] = {
    { 43046721, 0 },
    { 64570082, -797161 },
    { 64570082, -797161 },
    { 48427561, 199290 },
    { 29056537, -518155 },
    { 14528268, 538084 },
    { 6226401, -452674 },
    { 2334900, 428118 },
    { 778300, 142706 },
    { 233490, 42812 },
    { 63679, 156614 },
    { 15920, -359427 },
    { 3674, -328225 },
    { 787, 385187 }
};

/* 1 / (2k + 1), for the logarithm with y = z * z and for the angle with y = -x * x */
static const struct wide by_odd[13] = {
    { 43046721, 0 },
    { 14348907, 0 },
    { 8609344, 318865 },
    { 6149532, -683281 },
    { 4782969, 0 },
    { 3913338, 434815 },
    { 3311286, 367921 },
    { 2869781, 637729 },
    { 2532160, 93784 },
    { 2265617, -167823 },
    { 2049844, -227760 },
    { 1871597, -693184 },
    { 1721869, -255092 }
};

static const struct real one = { 129140163, 0, 0 };
static const struct real half = { 193710244, 9841, -1 };

/* sum = table[0] + y * table[1] + y * y * table[2] ... with count terms, from the inside out. y is y * 3^shift and
   not larger than a half; as a fixed-point number it has 18 trits behind the point, so that a high multiplication
   gives the product with its point in the right place. */
static void polynomial(struct real *sum, const struct real *y, int shift, const struct wide *table, int count)
{
    int y_high = y->high;
    int y_low = y->low * 81;
    int high;
    int low;
    shift = -1 - y->exp - shift;
    if (shift > 31) {                          /* nothing of y is left */
        shift = 0;
        y_high = 0;
        y_low = 0;
    }
    while (shift > 0) {
        int n = shift > 13 ? 13 : shift;
        int rest = y_high >> n;
        y_low = (y_low >> n) + (y_high << (13 - n)) - (rest << 13);
        y_high = rest;
        shift -= n;
    }
    table += count - 1;
    high = table->high;
    low = table->low;
    while (--count > 0) {
        int product = high * y_high;
        table--;
        low = table->low + (product >> 5) + __mulh(high, y_low) + __mulh(y_high, low);
        high = table->high + __mulh(high, y_high);
    }
    real_pack(sum, high, low, 1);
}

/* The root of a word comes quickly with whole numbers: 8 trits behind the point after two steps of Newton's method,
   (g + m / g) / 2, and 15 after a third one that only works out the change. The last change, from what the square of
   this guess lacks, doubles that once more. */
void real_sqrt(struct real *r)
{
    struct real guess;
    struct real lacks;
    int odd = r->exp % 2 != 0;
    int half = (r->exp - odd) / 2;             /* the number is x * 3^(2 * half) with x from 0.5 to 4.5 */
    int m;
    int g;
    int rest;
    if (r->high < 0) {
        fail("There is no square root of a negative number");
    }
    if (r->high == 0) {
        return;
    }
    if (r->exp < 0 && odd) {
        half = (r->exp - 1) / 2;
    }
    m = odd ? r->high : r->high >> 1;          /* x * 3^16 */
    g = 4059 + __mulh(m, 20873);               /* the line 0.619 + 0.3535 * x is never far from the root */
    g = (g + m / g) / 2;
    g = (g + m / g) / 2;
    rest = odd ? (m - g * g) * 3 : r->high - g * g * 3;
    real_pack(&guess, g * 2187 + rest * 729 / (2 * g), 0, 2 + half);
    lacks = guess;
    real_mul(&lacks, &guess);
    real_sub(r, &lacks);
    real_div(r, &guess);
    r->high = __mulh(r->high, 193710244);      /* a half of it; it is so small that its low part does not matter */
    r->low = 0;
    real_add(r, &guess);
}

/* e^x = 3^n * e^rest. The factor 3^n only changes the exponent. The rest is at most 0.55 and needs 14 terms. */
void real_exp(struct real *r)
{
    struct real part;
    struct real power;
    int n;
    part = *r;
    real_div(&part, &log3);
    if (part.exp > 9) {
        if (r->high > 0) {
            fail("The number is too large");
        }
        real_from(r, 0);
        return;
    }
    n = real_whole(&part);
    real_from(&part, n);
    real_mul(&part, &log3);
    real_sub(r, &part);
    polynomial(&power, r, -1, for_exp, 14);
    real_mul(r, &power);
    real_add(r, &one);
    real_pack(r, r->high, r->low * 81, r->exp + n);
}

/* r = m * 3^n with m from 0.5 to 1.5. With z = (m - 1) / (m + 1) the logarithm of m is
   2 * (z + z^3 / 3 + z^5 / 5 + ...), and z is at most a third. */
void real_log(struct real *r)
{
    struct real z;
    struct real below;
    struct real square;
    int n = r->exp;
    if (r->high <= 0) {
        fail("There is a logarithm only for numbers above 0");
    }
    z = *r;
    z.exp = 0;
    below = z;
    real_sub(&z, &one);
    real_add(&below, &one);
    real_div(&z, &below);
    square = z;
    real_mul(&square, &z);
    polynomial(&below, &square, 0, by_odd, 13);
    real_mul(&z, &below);
    below = z;
    real_add(&z, &below);
    real_from(r, n);
    real_mul(r, &log3);
    real_add(r, &z);
}

/* The exponent counts the threes already. */
void real_log3(struct real *r)
{
    struct real part = *r;
    int n = r->exp;
    if (r->high > 0) {
        part.exp = 0;
    }
    real_log(&part);
    real_div(&part, &log3);
    real_from(r, n);
    real_add(r, &part);
}

/* A power of 2 has no short form in trits, so a whole number beside the result is tried. */
void real_log2(struct real *r)
{
    struct real two;
    struct real near;
    struct real power;
    struct real given = *r;
    int n;
    real_from(&two, 2);
    power = two;
    real_log(r);
    real_log(&two);
    real_div(r, &two);
    near = *r;
    real_round(&near);
    if (near.exp < 9) {
        n = real_whole(&near);
        two = power;
        real_from(&power, n);
        real_power(&two, &power);
        if (real_compare(&two, &given) == 0) {
            *r = near;
        }
    }
}

/* exp(log(x) / 3) is right to nine digits. One step of Newton's method, y - (y - x / y^2) / 3, doubles that. */
void real_cbrt(struct real *r)
{
    struct real given = *r;
    struct real three;
    struct real y;
    struct real near;
    int sign = r->high <=> 0;
    if (sign == 0) {
        return;
    }
    real_from(&three, 3);
    real_abs(&given);
    y = given;
    real_log(&y);
    real_div(&y, &three);
    real_exp(&y);
    *r = given;
    real_div(r, &y);
    real_div(r, &y);
    real_sub(r, &y);
    real_div(r, &three);
    real_add(r, &y);
    near = *r;
    real_round(&near);
    y = near;
    real_mul(&y, &near);
    real_mul(&y, &near);
    if (real_compare(&y, &given) == 0) {
        *r = near;
    }
    if (sign < 0) {
        real_neg(r);
    }
}

/* Takes quarter turns off until the angle lies between -45 and 45 degrees. Returns how many, 0 to 3. Half of pi is
   used in two pieces, so that the difference stays exact when it is small. */
static int quarter_turns(struct real *r)
{
    struct real turns;
    struct real part;
    int n;
    if (r->exp < 0) {                          /* less than a half is less than 45 degrees */
        return 0;
    }
    turns = *r;
    real_mul(&turns, &two_by_pi);
    if (turns.exp > 15) {
        fail("The angle is too large");
    }
    n = real_whole(&turns);
    if (n == 0) {
        return 0;
    }
    real_from(&turns, n);
    part = turns;
    real_mul(&part, &half_pi);
    real_sub(r, &part);
    real_mul(&turns, &half_pi2);
    real_sub(r, &turns);
    n %= 4;
    return n < 0 ? n + 4 : n;
}

static void wave(struct real *r, int turns)
{
    struct real square;
    struct real sum;
    square = *r;
    real_mul(&square, r);
    real_neg(&square);
    if (turns % 2) {
        polynomial(r, &square, -1, for_cos, 8);
    } else {
        polynomial(&sum, &square, -1, for_sin, 7);
        real_mul(r, &sum);
    }
    if (turns % 4 >= 2) {
        real_neg(r);
    }
}

void real_sin(struct real *r)
{
    int turns = quarter_turns(r);
    wave(r, turns);
}

void real_cos(struct real *r)
{
    int turns = quarter_turns(r);
    wave(r, turns + 1);
}

void real_tan(struct real *r)
{
    struct real below;
    int turns = quarter_turns(r);
    below = *r;
    wave(r, turns);
    wave(&below, turns + 1);
    real_div(r, &below);
}

/* Two exact rules make x small: atan(x) = pi/2 - atan(1/x), and for x above 0.27 (15 degrees)
   atan(x) = pi/6 + atan((root3 * x - 1) / (root3 + x)). */
void real_atan(struct real *r)
{
    struct real square;
    struct real sum;
    int negative = r->high < 0;
    int turned = 0;
    int shifted = 0;
    real_abs(r);
    if (real_compare(r, &one) > 0) {
        sum = one;
        real_div(&sum, r);
        *r = sum;
        turned = 1;
    }
    sum = *r;
    real_mul(&sum, &root3);
    if (r->exp >= -1 && sum.high && real_compare(&sum, &half) > 0) {
        real_sub(&sum, &one);
        square = root3;
        real_add(&square, r);
        real_div(&sum, &square);
        *r = sum;
        shifted = 1;
    }
    square = *r;
    real_mul(&square, r);
    real_neg(&square);
    polynomial(&sum, &square, 0, by_odd, 11);
    real_mul(r, &sum);
    if (shifted) {
        real_add(r, &pi6);
    }
    if (turned) {
        real_neg(r);
        real_add(r, &half_pi);
        real_add(r, &half_pi2);
    }
    if (negative) {
        real_neg(r);
    }
}

void real_power(struct real *r, const struct real *to)
{
    struct real result;
    struct real left;
    left = *to;
    if (real_is_whole(to) && to->exp <= 16) {          /* multiply: exact as long as the digits suffice */
        int n = real_whole(to);
        int times = n < 0 ? -n : n;
        result = one;
        if (n < -40) {                                 /* 2 ^ 20000 is too large, but 0.5 ^ 20000 is just 0 */
            real_div(&result, r);
            *r = result;
            result = one;
            n = times;
        }
        while (times) {
            if (times % 2) {
                real_mul(&result, r);
            }
            times /= 2;
            if (times) {
                left = *r;
                real_mul(r, &left);
            }
        }
        if (n < 0) {
            *r = one;
            real_div(r, &result);
        } else {
            *r = result;
        }
        return;
    }
    if (r->high == 0 && to->high > 0) {
        return;
    }
    if (r->high <= 0) {
        fail("Only whole powers of 0 and of negative numbers exist");
    }
    real_log(r);
    real_mul(r, &left);
    real_exp(r);
}
