/* binreal.c - real numbers of binary computers (binary.h).

   A binary number is m * 2^e, a float of ours m * 3^e, and what people write is m * 10^e. No two of them have the same
   numbers in between, so a conversion has to round. To round only once, a number is held here as an exact fraction of two
   long whole numbers, in pieces of 8 trits as in fltread.c, and its digits are taken out one by one. */
#include <binary.h>
#include <wide.h>
#include <string.h>
#include "internal.h"

#define PIECES 117                     /* 936 trits: a double reaches down to 2^-1074, which is 3^-678 */
#define SMALL  16                      /* enough for everything a float can be */

struct format {
    int bits;                          /* of the mantissa, with the first one that is never stored */
    int least;                         /* the lowest exponent of numbers that have them all */
    int most;                          /* the stored exponent of infinity */
};

static const struct format half = { 11, -14, 31 };
static const struct format single = { 24, -126, 255 };
static const struct format twice = { 53, -1022, 2047 };

static const struct format *format_of(int size)
{
    return size == 2 ? &half : size == 4 ? &single : size == 8 ? &twice : NULL;
}

static void clear(int *a, int value, int count)
{
    memset(a, 0, count * sizeof(int));
    __grow(a, count, 1, value);
}

/* a = a * base^times */
static void raise(int *a, int count, int base, int times)
{
    int many = base == 2 ? 14 : base == 3 ? 9 : 4;         /* as many at once as __grow can take */
    int step = base == 2 ? 16384 : base == 3 ? 19683 : 10000;
    for (; times >= many; times -= many) {
        __grow(a, count, step, 0);
    }
    while (times-- > 0) {
        __grow(a, count, base, 0);
    }
}

/* Pieces up to the highest one that is not 0. */
static int length(const int *a, int count)
{
    while (count && a[count - 1] == 0) {
        count--;
    }
    return count;
}

/* Multiplies one side by base until 1 <= top / bottom < base, and returns the exponent that makes up for it. */
static int balance(int *top, int *bottom, int count, int base)
{
    int many = base == 2 ? 12 : base == 3 ? 7 : 3;         /* at most one piece at once, so it cannot go too far */
    int e = 0;
    while (length(top, count) > length(bottom, count) + 1) {
        raise(bottom, count, base, many);
        e += many;
    }
    while (length(bottom, count) > length(top, count) + 1) {
        raise(top, count, base, many);
        e -= many;
    }
    while (__big_compare(top, bottom, count) >= 0) {
        __grow(bottom, count, base, 0);
        e++;
    }
    while (__big_compare(top, bottom, count) < 0) {
        __grow(top, count, base, 0);
        e--;
    }
    return e;
}

/* Takes the bytes apart: the number is top * 2^*e. Returns REAL_NUMBER, REAL_INFINITE, REAL_NAN or -1. */
static int split(int *top, int count, int *e, int *negative, const char *bytes, int size, int how)
{
    const struct format *f = format_of(size);
    int big = __trit(how, 1);
    int first = size == 8 ? 16 : size == 4 ? 128 : 4;      /* where the mantissa begins in the byte below the exponent */
    int stored;
    if (f == NULL) {
        return -1;
    }
    for (int i = 0; i < size; i++) {
        if (bytes[i] < 0 || bytes[i] > 255) {
            return -1;
        }
    }
    memset(top, 0, count * sizeof(int));
    stored = bytes[big ? 0 : size - 1];
    *negative = stored > 127;
    stored %= 128;
    for (int i = 1; i < size; i++) {
        int c = bytes[big ? i : size - 1 - i];
        if (i == 1) {                  /* exponent and mantissa share a byte: this one, or the first one */
            if (size == 2) {
                __grow(top, count, 1, stored % first);
                stored /= first;
            } else {
                stored = stored * (256 / first) + c / first;
                c %= first;
            }
        }
        __grow(top, count, 256, c);
    }
    if (stored == f->most) {
        return length(top, count) ? REAL_NAN : REAL_INFINITE;
    }
    if (stored) {                      /* the bit that is not stored: 2^(bits - 1) */
        int hidden[8];
        int carry = 0;
        clear(hidden, 1, 8);
        raise(hidden, 8, 2, f->bits - 1);
        for (int i = 0; i < count; i++) {
            int n = top[i] + carry + (i < 8 ? hidden[i] : 0);
            carry = n >= 6561;
            top[i] = carry ? n - 6561 : n;
        }
        stored--;
    }
    *e = stored + f->least - f->bits + 1;
    return REAL_NUMBER;
}

/* top / bottom as the nearest binary number, and of two that are equally near the even one. */
static int join(char *bytes, int *top, int *bottom, int count, int negative, int size, int how)
{
    const struct format *f = format_of(size);
    char bit[80];                      /* the whole number, highest bit first: 16 to 64 */
    int bits = f->bits;
    int places = 8 * size;
    int start = places - bits;         /* the first bit of the mantissa stands where the last one of the exponent goes */
    int e = 0;
    int stored;
    int result = REAL_NUMBER;
    int up;
    memset(bit, 0, sizeof(bit));
    if (length(top, count)) {
        e = balance(top, bottom, count, 2);
        if (e < f->least - bits - 1) {
            memset(top, 0, count * sizeof(int));           /* far below the smallest one */
            e = f->least;
            result = REAL_SMALL;
        }
        if (e < f->least) {
            raise(bottom, count, 2, f->least - e);
            e = f->least;
        }
        for (int i = 0; i < bits; i++) {
            if (__big_compare(top, bottom, count) >= 0) {
                __big_subtract(top, bottom, count);
                bit[start + i] = 1;
            }
            __grow(top, count, 2, 0);
        }
        up = __big_compare(top, bottom, count);            /* what is left, twice */
        if (up > 0 || up == 0 && bit[places - 1]) {
            int i = places - 1;
            while (i >= start && bit[i]) {
                bit[i--] = 0;
            }
            if (i >= start) {
                bit[i] = 1;
            } else {                   /* all were 1: the next power of two */
                bit[start] = 1;
                e++;
            }
        }
        if (result == REAL_NUMBER && memchr(bit, 1, places) == NULL) {
            result = REAL_SMALL;
        }
        stored = bit[start] ? e - f->least + 1 : 0;
        if (stored >= f->most) {
            stored = f->most;
            memset(bit, 0, sizeof(bit));
            result = REAL_LARGE;
        }
        for (int i = start; i > 0; i--) {
            bit[i] = stored % 2;
            stored /= 2;
        }
    }
    bit[0] = negative;
    for (int i = 0; i < size; i++) {
        int c = 0;
        for (int k = 0; k < 8; k++) {
            c = c * 2 + bit[8 * i + k];
        }
        bytes[__trit(how, 1) ? i : size - 1 - i] = c;
    }
    return result;
}

int bin_read_real(float *value, const char *bytes, int size, int how)
{
    int top[SMALL];
    int bottom[SMALL];
    int negative;
    int e;
    int m = 1;
    int power = 99;                    /* __fpack makes the largest number of this */
    int result = split(top, SMALL, &e, &negative, bytes, size, how);
    if (result < 0) {
        return -1;
    }
    if (result == REAL_NAN || result == REAL_NUMBER && length(top, SMALL) == 0) {
        *(int *)value = 0;
        return result;
    }
    if (result == REAL_NUMBER) {
        if (e > 64) {
            result = REAL_LARGE;       /* 2^65 or more, and a float ends below 2^64 */
        } else if (e < -119) {
            result = REAL_SMALL;       /* less than 2^-66; the smallest float is about 2^-64 */
            power = -99;
        } else {
            clear(bottom, 1, SMALL);
            raise(e < 0 ? bottom : top, SMALL, 2, e < 0 ? -e : e);
            m = __big_nearest(top, bottom, SMALL, &power);
            result = power > 40 ? REAL_LARGE : power < -40 ? REAL_SMALL : REAL_NUMBER;
        }
    }
    *(int *)value = __fpack(negative ? -m : m, power);
    return result;
}

int bin_write_real(char *bytes, float value, int size, int how)
{
    int top[SMALL];
    int bottom[SMALL];
    int word = *(int *)&value;
    int m = word @ 2391484;            /* the low 14 trits */
    int e = (word >> 14) - 13;
    if (format_of(size) == NULL) {
        return -1;
    }
    clear(top, m < 0 ? -m : m, SMALL);
    clear(bottom, 1, SMALL);
    raise(e < 0 ? bottom : top, SMALL, 3, e < 0 ? -e : e);
    return join(bytes, top, bottom, SMALL, m < 0, size, how);
}

/* r = r * by + low, for by up to 10. Returns 0 when it does not fit; r is spoiled then. */
static int extend(int *r, int words, int by, int low)
{
    while (words--) {
        int part = *r * by;
        int high = __mulh(*r, by);
        *r = part + low;
        if (low > 0 && *r < part) {    /* went round */
            high++;
        } else if (low < 0 && *r > part) {
            high--;
        }
        r++;
        low = high;
    }
    return low == 0;
}

/* r = r / by if nothing is left over, otherwise it stays. */
static int shorten(int *r, int words, int by)
{
    int quotient[WIDE_MOST];
    int carry[WIDE_MOST + 1];
    int rest = 0;
    memset(carry, 0, sizeof(carry));
    for (int i = words - 1; i >= 0; i--) {                 /* tryte by tryte, as on paper */
        int high = r[i] >> 9;
        int low = r[i] - (high << 9);
        high += rest * 19683;
        low += high % by * 19683;
        high /= by;
        rest = low % by;
        low /= by;
        if (low > 9841 || low < -9841) {                   /* a digit beyond half a tryte: one more in the place above */
            high += low <=> 0;
            low -= (low <=> 0) * 19683;
        }
        if (high > 9841 || high < -9841) {
            carry[i + 1] = high <=> 0;
            high -= (high <=> 0) * 19683;
        }
        quotient[i] = (high << 9) + low;
    }
    if (rest) {
        return 0;
    }
    wide_add(r, quotient, carry, words);
    return 1;
}

/* The largest number has a + in every trit. With a little more it would not fit, also after rounding. */
static int is_largest(const int *r, int words)
{
    while (words && *r == 193710244) {
        r++;
        words--;
    }
    return words == 0;
}

int bin_read_digits(int *r, int words, int *exponent, const char *bytes, int size, int how, int base)
{
    int top[PIECES];
    int bottom[PIECES];
    int next[WIDE_MOST];
    int negative;
    int e;
    int count = PIECES;
    int result;
    int digit;
    if (words < 1 || words > WIDE_MOST || base != 10 && base != 3) {
        return -1;
    }
    result = split(top, SMALL, &e, &negative, bytes, size, how);
    if (result < 0) {
        return -1;
    }
    wide_set(r, 0, words);
    *exponent = 0;
    if (result != REAL_NUMBER || length(top, SMALL) == 0) {
        return result;
    }
    count = ((e < 0 ? -e : e) * 5 / 8 + 80) / 8;           /* 2 is less than 3^(5/8 + 0.006); most numbers are short */
    if (count < SMALL) {
        count = SMALL;
    }
    memset(top + SMALL, 0, (PIECES - SMALL) * sizeof(int));
    clear(bottom, 1, count);
    raise(e < 0 ? bottom : top, count, 2, e < 0 ? -e : e);
    e = balance(top, bottom, count, base) + 1;
    while (length(top, count)) {       /* digit by digit, as long as there is something left and it fits */
        digit = 0;
        while (__big_compare(top, bottom, count) >= 0) {
            __big_subtract(top, bottom, count);
            digit++;
        }
        memcpy(next, r, words * sizeof(int));
        if (!extend(next, words, base, digit) || is_largest(next, words) && length(top, count)) {
            int twice_left = base - 2 * digit;             /* more than a half of the last place? */
            __grow(top, count, 2, 0);
            if (twice_left < 0 || twice_left == 0 && length(top, count)
                || twice_left == 1 && __big_compare(top, bottom, count) > 0) {
                wide_set(next, 1, words);
                wide_add(r, r, next, words);
            }
            result = REAL_ROUNDED;
            break;
        }
        memcpy(r, next, words * sizeof(int));
        e--;
        __grow(top, count, base, 0);
    }
    while (shorten(r, words, base)) {
        e++;
    }
    if (negative) {
        wide_neg(r, r, words);
    }
    *exponent = e;
    return result;
}

int bin_write_digits(char *bytes, const int *a, int words, int exponent, int size, int how, int base)
{
    int top[PIECES];
    int bottom[PIECES];
    int count;
    int negative = 0;
    int most = base == 10 ? 310 : 660; /* beyond this every number is infinity, and below least 0, whatever a is */
    int least = base == 10 ? -400 : -830;
    if (words < 1 || words > WIDE_MOST || base != 10 && base != 3 || format_of(size) == NULL) {
        return -1;
    }
    for (int i = words - 1; i >= 0 && !negative; i--) {
        negative = a[i] <=> 0;
    }
    exponent = exponent > most ? most : exponent < least ? least : exponent;
    count = (18 * words + (exponent < 0 ? -exponent : exponent) * (base == 10 ? 17 : 8) / 8 + 64) / 8;
    if (count > PIECES) {
        count = PIECES;
    }
    clear(top, 0, count);
    clear(bottom, 1, count);
    for (int i = words - 1; i >= 0; i--) {                 /* tryte by tryte from the top */
        int n = negative < 0 ? -a[i] : a[i];
        int high = n >> 9;
        __grow(top, count, 19683, high);
        __grow(top, count, 19683, n - (high << 9));
    }
    raise(exponent < 0 ? bottom : top, count, base, exponent < 0 ? -exponent : exponent);
    return join(bytes, top, bottom, count, negative < 0, size, how);
}
