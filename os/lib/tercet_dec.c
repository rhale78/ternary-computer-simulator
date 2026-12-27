/* tercet_dec.c - decimal of Tercet: two words with six decimal digits each, three trits a digit, four of the twelve behind
   the point. All digits have the sign of the number, so -x turns it round and words compare as numbers do. Sums are made
   by DAA in tercet_fast.asm; products and quotients go through whole numbers of three words. */
#include <tercet.h>
#include <tcd.h>
#include <wide.h>
#include <string.h>
#include "internal.h"

struct dec {
    int high;
    int low;
};

#define DEC(p) ((struct dec *)(p))
#define NINES  0z999999

int __t_dec_sum(int *r, const int *a, const int *b, int carry);    /* none of them negative -> carry */

static int new_dec(int high, int low)
{
    struct dec *d = (struct dec *)t_new(sizeof(struct dec), 0, 0);
    d->high = high;
    d->low = low;
    return (int)d;
}

static void too_large(int line)
{
    t_failc("this is too large for a decimal, which has eight digits in front of the point", line);
}

int t_compare_dec(int a, int b, struct t_type *unused)
{
    return DEC(a)->high == DEC(b)->high ? DEC(a)->low <=> DEC(b)->low : DEC(a)->high <=> DEC(b)->high;
}

int t_dec_sign(int a)
{
    return DEC(a)->high ? DEC(a)->high <=> 0 : DEC(a)->low <=> 0;
}

int t_dec_neg(int a)
{
    return new_dec(-DEC(a)->high, -DEC(a)->low);
}

int t_dec_abs(int a)
{
    return t_dec_sign(a) < 0 ? t_dec_neg(a) : a;
}

int t_dec_add(int a, int b, int line)
{
    int sign = t_dec_sign(a);
    int other = t_dec_sign(b);
    struct dec x;
    struct dec y;
    int sum;
    if (sign == 0 || other == 0) {
        return sign ? a : b;
    }
    x.high = sign * DEC(a)->high;
    x.low = sign * DEC(a)->low;
    y.high = other * DEC(b)->high;
    y.low = other * DEC(b)->low;
    sum = new_dec(0, 0);
    if (sign == other) {
        if (__t_dec_sum((int *)sum, (int *)&x, (int *)&y, 0)) {
            too_large(line);
        }
    } else {
        /* The smaller one is taken away by adding its nine's complement and 1; the carry out of the top is dropped. */
        if (x.high < y.high || x.high == y.high && x.low < y.low) {
            struct dec z = x;
            x = y;
            y = z;
            sign = other;
        }
        y.high = NINES - y.high;
        y.low = NINES - y.low;
        __t_dec_sum((int *)sum, (int *)&x, (int *)&y, 1);
    }
    DEC(sum)->high *= sign;
    DEC(sum)->low *= sign;
    return sum;
}

int t_dec_sub(int a, int b, int line)
{
    return t_dec_add(a, t_dec_neg(b), line);
}

/* --- as whole numbers of ten-thousandths, three words --- */

#define WORDS 3

static void to_wide(int *r, int a)
{
    int million[WORDS];
    int low[WORDS];
    wide_set(r, tcd_int(DEC(a)->high), WORDS);
    wide_set(million, 1000000, WORDS);
    wide_set(low, tcd_int(DEC(a)->low), WORDS);
    wide_mul(r, r, million, WORDS);
    wide_add(r, r, low, WORDS);
}

static int from_wide(const int *a, int line)
{
    int million[WORDS];
    int high[WORDS];
    int low[WORDS];
    wide_set(million, 1000000, WORDS);
    wide_divide(high, low, a, million, WORDS);
    if (high[1] || high[2] || high[0] > 999999 || high[0] < -999999) {
        too_large(line);
    }
    return new_dec(tcd(high[0]), tcd(low[0]));
}

/* a / b to the nearest, halves away from zero. */
static void nearest(int *a, const int *b)
{
    int rest[WORDS];
    int twice[WORDS];
    int one[WORDS];
    int least[WORDS];
    int zero[WORDS];
    int sign;
    wide_set(zero, 0, WORDS);
    sign = wide_compare(a, zero, WORDS) * wide_compare(b, zero, WORDS);
    wide_divide(a, rest, a, b, WORDS);
    wide_add(twice, rest, rest, WORDS);
    memcpy(least, b, sizeof(least));
    if (wide_compare(twice, zero, WORDS) < 0) {
        wide_neg(twice, twice, WORDS);
    }
    if (wide_compare(least, zero, WORDS) < 0) {
        wide_neg(least, least, WORDS);
    }
    if (wide_compare(twice, least, WORDS) >= 0) {
        wide_set(one, sign, WORDS);
        wide_add(a, a, one, WORDS);
    }
}

int t_dec_mul(int a, int b, int line)
{
    int x[WORDS];
    int y[WORDS];
    int places[WORDS];
    to_wide(x, a);
    to_wide(y, b);
    wide_mul(x, x, y, WORDS);
    wide_set(places, 10000, WORDS);
    nearest(x, places);
    return from_wide(x, line);
}

int t_dec_div(int a, int b, int line)
{
    int x[WORDS];
    int y[WORDS];
    int places[WORDS];
    if (t_dec_sign(b) == 0) {
        t_failc("division by zero", line);
    }
    to_wide(x, a);
    to_wide(y, b);
    wide_set(places, 10000, WORDS);
    wide_mul(x, x, places, WORDS);
    nearest(x, y);
    return from_wide(x, line);
}

int t_dec_from(int n)
{
    /* n = high * 100 + the last two digits, and those stand in front of the four places */
    int high = n / 100;
    if (high > 999999 || high < -999999) {
        too_large(0);
    }
    return new_dec(tcd(high), tcd(n % 100 * 10000));
}

int t_dec_power(int base, int exponent, int line)
{
    int result = t_dec_from(1);
    int n = exponent < 0 ? -exponent : exponent;
    while (n--) {
        result = t_dec_mul(result, base, line);
    }
    return exponent < 0 ? t_dec_div(t_dec_from(1), result, line) : result;
}

int t_int_of_dec(int a, int line)
{
    return tcd_int(DEC(a)->high) * 100 + tcd_int(DEC(a)->low) / 10000;
}

int t_real_of_dec(int a)
{
    int high = __fmul(__ffrom(tcd_int(DEC(a)->high)), __ffrom(100));
    return __fadd(high, __fdiv(__ffrom(tcd_int(DEC(a)->low)), __ffrom(10000)));
}

/* --- to text and back --- */

/* All twelve digits, then places of them behind the point; places -1: at least two, and as many as are not 0. */
static int put(int a, int places)
{
    char digits[16];
    int first = 0;
    int sign = t_dec_sign(a);
    int high = DEC(a)->high;
    int low = DEC(a)->low;
    for (int i = 11; i >= 0; i--) {
        int *word = i > 5 ? &low : &high;
        int digit = *word @ 0t111;
        digits[i] = '0' + (digit < 0 ? -digit : digit);
        *word >>= 3;
    }
    if (sign < 0) {
        t_putc('-');
    }
    while (first < 7 && digits[first] == '0') {
        first++;
    }
    t_puts(digits + first, 8 - first);
    if (places < 0) {
        places = digits[11] != '0' ? 4 : digits[10] != '0' ? 3 : 2;
    }
    if (places) {
        t_putc('.');
        t_puts(digits + 8, places < 4 ? places : 4);
        while (places-- > 4) {
            t_putc('0');
        }
    }
    return 0;
}

int t_put_dec(int a)
{
    return put(a, -1);
}

static int add_half(int a, int half, int line)
{
    return t_dec_add(a, new_dec(0, t_dec_sign(a) * half), line);
}

int t_put_dec_places(int a, int places)
{
    static const int halves[] = { 0z5000, 0z500, 0z50, 0z5 };
    if (places < 4 && t_dec_sign(a)) {
        a = add_half(a, halves[places], 0);
    }
    return put(a, places);
}

static int show(int a, struct t_type *unused)
{
    return put(a, -1);
}

struct t_type t_dec_type = { show, t_compare_dec };

/* 12, -3.5, 0.0001: at most eight digits, a point and four more. 0 when it is something else. */
static int read(int text)
{
    struct t_text *t = (struct t_text *)t_trim(text);
    char *p = t->at;
    int sign = 1;
    int digits[12];
    int count = 0;
    int behind = 0;
    int high = 0;
    int low = 0;
    memset(digits, 0, sizeof(digits));
    if (*p == '-') {
        sign = -1;
        p++;
    }
    if (*p < '0' || *p > '9') {
        return 0;
    }
    for (; *p >= '0' && *p <= '9'; p++) {
        if (count || *p != '0') {
            if (count++ == 8) {
                return 0;
            }
            memmove(digits, digits + 1, 14);
            digits[7] = *p - '0';
        }
    }
    if (*p == '.') {
        for (p++; *p >= '0' && *p <= '9'; p++) {
            if (behind == 4) {
                return 0;
            }
            digits[8 + behind++] = *p - '0';
        }
    }
    if (*p) {
        return 0;
    }
    for (int i = 0; i < 6; i++) {
        high = (high << 3) + digits[i];
        low = (low << 3) + digits[i + 6];
    }
    return new_dec(sign * high, sign * low);
}

int t_dec_of(int text, int line)
{
    int value = read(text);
    if (value == 0) {
        int mark = t_open(line);
        t_put_quoted(text);
        t_puts(" is not a decimal", 17);
        t_fail(t_close(mark), line);
    }
    return value;
}

int t_dec_of_real(int a, int line)
{
    int mark = t_open(line);
    int text;
    t_put_places(a, 4);
    text = read(t_close(mark));
    if (text == 0) {
        too_large(line);
    }
    return text;
}

int t_dec_sum(int list, int line)
{
    struct t_list *l = (struct t_list *)list;
    int sum = t_dec_from(0);
    for (int i = 0; i < l->count; i++) {
        sum = t_dec_add(sum, l->at[i], line);
    }
    return sum;
}
