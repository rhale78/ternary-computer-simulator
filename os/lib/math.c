/* math.c - the functions of math.h.
   The way is the same for all: use what the function does with large arguments to get to a small one, and add up a few
   terms of a series there. In base 3 the exponent goes in steps of 3, so exp and log are built around log(3). */
#include <math.h>
#include <float.h>
#include "internal.h"

#define WORD(x)     (*(int *)&(x))     /* the trits of a float variable */
#define MANTISSA(x) (WORD(x) @ 2391484)
#define EXPONENT(x) (WORD(x) >> 14)

/* 1 / n. Multiplying by it takes less than half the time of a division. */
static const float part[] = {
    0, 1, 1 / 2.0, 1 / 3.0, 1 / 4.0, 1 / 5.0, 1 / 6.0, 1 / 7.0, 1 / 8.0, 1 / 9.0, 1 / 10.0, 1 / 11.0, 1 / 12.0, 1 / 13.0
};

/* m * 3^(e - 13) */
static float make(int m, int e)
{
    int word = __fpack(m, e);
    return *(float *)&word;
}

float fabs(float x)
{
    return x < 0 ? -x : x;
}

/* From 3^13 / 2 on there is no trit left for a fraction. */
float trunc(float x)
{
    return EXPONENT(x) >= 13 ? x : (float)(int)x;
}

float floor(float x)
{
    float whole = trunc(x);
    return whole > x ? whole - 1 : whole;
}

float ceil(float x)
{
    float whole = trunc(x);
    return whole < x ? whole + 1 : whole;
}

float round(float x)
{
    return EXPONENT(x) >= 13 ? x : trunc(x < 0 ? x - 0.5 : x + 0.5);
}

/* What is left of a division, trit by trit on whole numbers, so that nothing is rounded. */
float fmod(float x, float y)
{
    int left = MANTISSA(x);
    int by = MANTISSA(y);
    int distance = EXPONENT(x) - EXPONENT(y);
    if (by == 0 || fabs(x) < fabs(y)) {
        return by ? x : 0;
    }
    left %= by;
    while (distance > 0) {
        int step = distance > 4 ? 4 : distance;
        left = (left << step) % by;
        distance -= step;
    }
    return make(left, EXPONENT(y));
}

/* Newton: if y is too large then x / y is too small, and their middle is much better than both. */
float sqrt(float x)
{
    int e = EXPONENT(x);
    int half = e / 2;
    float y;
    if (x <= 0) {
        return 0;
    }
    if (e < 2 * half) {
        half--;                        /* so that 0 or 1 is left */
    }
    x = make(MANTISSA(x), e - 2 * half);                   /* 0.5 to 4.5 */
    y = 0.5 + 0.42 * x;
    for (int i = 0; i < 3; i++) {
        y = (y + x / y) / 2;
    }
    return make(MANTISSA(y), EXPONENT(y) + half);
}

/* The exponent goes in steps of 3, so it is only divided. Newton on y^3 = x does the rest. */
float cbrt(float x)
{
    int e = EXPONENT(x);
    int third = e / 3;                 /* -2 to 2 is left */
    float y;
    if (x == 0) {
        return 0;
    }
    if (x < 0) {
        return -cbrt(-x);
    }
    e -= 3 * third;
    if (e < 0) {
        e += 3;
        third--;
    }
    x = make(MANTISSA(x), e);          /* 0.5 to 13.5 */
    y = e == 0 ? 0.65 + 0.35 * x : e == 1 ? 1.04 + 0.145 * x : 1.45 + 0.07 * x;
    for (int i = 0; i < 3; i++) {
        y = y - (y - x / (y * y)) * part[3];
    }
    return make(MANTISSA(y), EXPONENT(y) + third);
}

/* log(3) in two parts. The first one has so few trits that its product with a small whole number is exact. */
#define LOG3      (7208 / 6561.0)
#define LOG3_REST -7.2764038e-7

float exp(float x)
{
    int n;
    float sum = 0;
    if (x > 45) {
        return FLT_MAX;
    }
    if (x < -45) {
        return 0;
    }
    n = (int)round(x / (LOG3 + LOG3_REST));
    x = x - n * LOG3 - n * LOG3_REST;  /* -0.55 to 0.55 */
    for (int i = 9; i > 1; i--) {      /* 1 + x + x^2/2 + x^3/6 ... from the back */
        sum = (sum + 1) * x * part[i];
    }
    sum = 1 + (x + x * sum);
    return make(MANTISSA(sum), EXPONENT(sum) + n);
}

float log(float x)
{
    int n = EXPONENT(x);
    float s;
    float square;
    float sum = 0;
    if (x <= 0) {
        return x < 0 ? 0 : -FLT_MAX;
    }
    x = make(MANTISSA(x), 0);          /* 0.5 to 1.5 */
    s = (x - 1) / (x + 1);
    square = s * s;
    for (int i = 13; i > 1; i -= 2) {  /* log(x) = 2 (s + s^3/3 + s^5/5 ...) */
        sum = (sum + part[i]) * square;
    }
    return n * LOG3 + (2 * (s + s * sum) + n * LOG3_REST);
}

float log10(float x)
{
    return log(x) / 2.30258509;
}

/* x to a whole power, by squaring */
static float whole_power(float x, int n)
{
    int count = n < 0 ? -n : n;
    float power = 1;
    while (count) {
        if (count % 2) {
            power *= x;
        }
        count /= 2;
        if (count) {
            x *= x;
        }
    }
    return n < 0 ? 1 / power : power;
}

float log3(float x)
{
    if (x <= 0) {
        return x < 0 ? 0 : -FLT_MAX;
    }
    return EXPONENT(x) + log(make(MANTISSA(x), 0)) * 0.910239227;
}

/* A power of 2 has no short form in trits, so a result that is nearly whole is tried by multiplying. */
float log2(float x)
{
    float near;
    float result;
    if (x <= 0) {
        return x < 0 ? 0 : -FLT_MAX;
    }
    result = EXPONENT(x) * 1.5849625 + log(make(MANTISSA(x), 0)) * 1.44269504;
    near = round(result);
    return fabs(result - near) < 1e-4 && whole_power(2, (int)near) == x ? near : result;
}

/* An error in log(x) grows with y, so as much as possible is done by multiplying and only the rest by exp and log. */
float pow(float x, float y)
{
    float whole = round(y);
    if (y == whole && fabs(y) < 1000) {
        return whole_power(x, (int)y);
    }
    if (x <= 0) {
        return x == 0 && y < 0 ? FLT_MAX : 0;
    }
    if (fabs(whole) > 30) {
        return exp(y * log(x));
    }
    return whole_power(x, (int)whole) * exp((y - whole) * log(x));
}

/* pi / 2 in two parts, as log(3) above */
#define QUARTER      (10306 / 6561.0)
#define QUARTER_REST -8.0778825e-7

static float turn(float x, int quarters)
{
    float square;
    int n = (int)round(x / (QUARTER + QUARTER_REST));
    if (fabs(x) > 1e5) {
        return 0;                      /* so far out the trits say nothing about the angle */
    }
    x = x - n * QUARTER - n * QUARTER_REST;                /* -pi/4 to pi/4 */
    square = x * x;
    n = (n + quarters) % 4;
    if (n < 0) {
        n += 4;
    }
    if (n % 2) {
        x = 1 - square * (1 / 2.0 - square * (1 / 24.0 - square * (1 / 720.0 - square * (1 / 40320.0))));
    } else {
        x = x - x * square * (1 / 6.0 - square * (1 / 120.0 - square * (1 / 5040.0 - square * (1 / 362880.0))));
    }
    return n > 1 ? -x : x;
}

float sin(float x)
{
    return turn(x, 0);
}

float cos(float x)
{
    return turn(x, 1);
}

float tan(float x)
{
    return sin(x) / cos(x);
}

float atan(float x)
{
    float square;
    float sum = 0;
    float start = 0;
    if (x < 0) {
        return -atan(-x);
    }
    if (x > 1) {
        return PI / 2 - atan(1 / x);
    }
    if (x > 0.2679492) {               /* a twelfth of a turn less */
        x = (x * 1.73205081 - 1) / (x + 1.73205081);
        start = PI / 6;
    }
    square = x * x;
    for (int i = 11; i > 1; i -= 2) {  /* x - x^3/3 + x^5/5 ... */
        sum = (part[i] - sum) * square;
    }
    return start + (x - x * sum);
}

float atan2(float y, float x)
{
    float angle;
    if (x == 0) {
        return y > 0 ? PI / 2 : y < 0 ? -PI / 2 : 0;
    }
    angle = atan(y / x);
    return x > 0 ? angle : y < 0 ? angle - PI : angle + PI;
}

float asin(float x)
{
    return fabs(x) > 1 ? 0 : atan2(x, sqrt((1 - x) * (1 + x)));
}

float acos(float x)
{
    return fabs(x) > 1 ? 0 : atan2(sqrt((1 - x) * (1 + x)), x);
}

extern int __math_chip;                /* mathchip.asm */

int math_chip(int use)
{
    __math_chip = use ? 0 : -1;
    if (use) {
        __fmul(0, 0);                  /* the first use finds out whether there is a chip */
    }
    return __math_chip >= 0;
}
