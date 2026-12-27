/* tercet_big.c - big of Tercet: whole numbers of any size. Four decimal digits stand in each word, the lowest first. So the
   product of two of them and what is carried still fits into a word, and printing needs no division. */
#include <tercet.h>
#include <string.h>

#define PART 10000
#define MOST_PARTS 100000

struct big {
    int sign;                              /* -1, 0, 1 */
    int count;                             /* no zeros at the upper end, so 0 has none */
    int at[1];
};
#define BIG(p) ((struct big *)(p))

int t_int_of_real(int value, int line);
int t_int_of_dec(int value, int line);

static struct big *new_big(int count, int line)
{
    struct big *b;
    if (count > MOST_PARTS) {
        t_kind = T_NUMBER;
        t_failc("a big cannot have more than 400000 digits", line);
    }
    b = (struct big *)t_new(2 * (count + 2), 0, line);
    memset(b, 0, 2 * (count + 2));
    b->count = count;
    return b;
}

/* Takes the zeros away. */
static int done(struct big *b, int sign)
{
    while (b->count && b->at[b->count - 1] == 0) {
        b->count--;
    }
    b->sign = b->count ? sign : 0;
    return (int)b;
}

int t_big_from(int value)
{
    struct big *b = new_big(3, 0);
    int rest = value < 0 ? -value : value;
    for (int i = 0; i < 3; i++) {
        b->at[i] = rest % PART;
        rest /= PART;
    }
    return done(b, value <=> 0);
}

static struct big *copy(struct big *from, int sign)
{
    struct big *b = new_big(from->count, 0);
    memcpy(b->at, from->at, 2 * from->count);
    b->sign = sign;
    return b;
}

int t_big_of(int text, int line)
{
    struct t_text *t = (struct t_text *)t_trim(text);
    int from = t->length && (t->at[0] == '-' || t->at[0] == '+');
    int digits = t->length - from;
    struct big *b = new_big(digits / 4 + 1, line);
    int good = digits > 0;
    for (int i = from; i < t->length && good; i++) {
        int place = (t->length - 1 - i) / 4;
        good = t->at[i] >= '0' && t->at[i] <= '9';
        b->at[place] = 10 * b->at[place] + t->at[i] - '0';
    }
    if (!good) {
        int mark = t_open(line);
        t_put_quoted(text);
        t_puts(" is no whole number", 19);
        t_kind = T_NUMBER;
        t_fail(t_close(mark), line);
    }
    return done(b, from && t->at[0] == '-' ? -1 : 1);
}

int t_put_big(int value)
{
    struct big *b = BIG(value);
    if (b->sign <= 0) {
        t_putc(b->sign ? '-' : '0');
    }
    for (int i = b->count - 1; i >= 0; i--) {
        int n = b->at[i];
        if (i == b->count - 1) {
            t_put_int(n);
        } else {
            for (int by = PART / 10; by; by /= 10) {
                t_putc('0' + n / by % 10);
            }
        }
    }
    return 0;
}

/* Without the signs. */
static int order(struct big *a, struct big *b)
{
    if (a->count != b->count) {
        return a->count <=> b->count;
    }
    for (int i = a->count - 1; i >= 0; i--) {
        if (a->at[i] != b->at[i]) {
            return a->at[i] <=> b->at[i];
        }
    }
    return 0;
}

int t_compare_big(int a, int b, struct t_type *unused)
{
    return BIG(a)->sign != BIG(b)->sign ? BIG(a)->sign <=> BIG(b)->sign : BIG(a)->sign * order(BIG(a), BIG(b));
}

typedef int (*show)(int value, struct t_type *type);
struct t_type t_big_type = { (show)t_put_big, t_compare_big };

int t_big_sign(int a) { return BIG(a)->sign; }
int t_big_neg(int a)  { return (int)copy(BIG(a), -BIG(a)->sign); }
int t_big_abs(int a)  { return BIG(a)->sign < 0 ? t_big_neg(a) : a; }

/* The upper one has to be the larger one when by is -1. */
static int joined(struct big *a, struct big *b, int by, int sign, int line)
{
    struct big *r;
    int carry = 0;
    if (a->count < b->count) {
        struct big *c = a;
        a = b;
        b = c;
    }
    r = new_big(a->count + 1, line);
    for (int i = 0; i <= a->count; i++) {
        int n = carry + (i < a->count ? a->at[i] : 0) + (i < b->count ? by * b->at[i] : 0);
        carry = n < 0 ? -1 : n >= PART;
        r->at[i] = n - carry * PART;
    }
    return done(r, sign);
}

static int added(int a, int b, int sign, int line)
{
    int other = sign * BIG(b)->sign;
    if (BIG(a)->sign == 0 || other == 0) {
        return other ? sign < 0 ? t_big_neg(b) : b : a;
    }
    if (BIG(a)->sign == other) {
        return joined(BIG(a), BIG(b), 1, other, line);
    }
    return order(BIG(a), BIG(b)) >= 0 ? joined(BIG(a), BIG(b), -1, BIG(a)->sign, line) : joined(BIG(b), BIG(a), -1, other, line);
}

int t_big_add(int a, int b, int line) { return added(a, b, 1, line); }
int t_big_sub(int a, int b, int line) { return added(a, b, -1, line); }

int t_big_mul(int a, int b, int line)
{
    struct big *x = BIG(a);
    struct big *y = BIG(b);
    struct big *r = new_big(x->count + y->count, line);
    for (int i = 0; i < x->count; i++) {
        int by = x->at[i];
        int carry = 0;
        int *to = r->at + i;
        int *from = y->at;
        for (int left = y->count; left; left--) {
            int n = *to + by * *from++ + carry;
            carry = n / PART;
            *to++ = n - carry * PART;
        }
        *to = carry;
    }
    return done(r, x->sign * y->sign);
}

/* As on paper (Knuth, algorithm D): each digit of the quotient is guessed from the upper two or three of the others. What is
   left in `rest` is the remainder. */
static int divided(int a, int b, int want_rest, int line)
{
    struct big *x = BIG(a);
    struct big *y = BIG(b);
    struct big *rest;
    struct big *by;
    struct big *q;
    int n = y->count;
    int scale;
    int carry = 0;
    if (n == 0) {
        t_kind = T_NUMBER;
        t_failc("division by zero", line);
    }
    if (order(x, y) < 0) {
        return want_rest ? a : t_big_from(0);
    }
    q = new_big(x->count - n + 1, line);
    rest = new_big(x->count + 1, line);
    by = new_big(n, line);
    scale = PART / (y->at[n - 1] + 1);     /* now the highest digit of `by` is at least half of PART */
    for (int i = 0; i < x->count; i++) {
        int d = x->at[i] * scale + carry;
        carry = d / PART;
        rest->at[i] = d % PART;
    }
    rest->at[x->count] = carry;
    carry = 0;
    for (int i = 0; i < n; i++) {
        int d = y->at[i] * scale + carry;
        carry = d / PART;
        by->at[i] = d % PART;
    }
    for (int j = x->count - n; j >= 0; j--) {
        int *at = rest->at + j;
        int top = at[n] * PART + at[n - 1];
        int guess = top / by->at[n - 1];
        int left = top % by->at[n - 1];
        while (guess >= PART || n > 1 && guess * by->at[n - 2] > left * PART + at[n - 2]) {
            guess--;
            left += by->at[n - 1];
            if (left >= PART) {
                break;
            }
        }
        carry = 0;
        for (int i = 0; i < n; i++) {
            int d = at[i] - guess * by->at[i] + carry;     /* not above 9999 */
            carry = d / PART;
            d -= carry * PART;
            if (d < 0) {
                d += PART;
                carry--;
            }
            at[i] = d;
        }
        at[n] += carry;
        if (at[n] < 0) {                   /* one too many: rare */
            guess--;
            carry = 0;
            for (int i = 0; i < n; i++) {
                int d = at[i] + by->at[i] + carry;
                carry = d >= PART;
                at[i] = d - carry * PART;
            }
            at[n] += carry;
        }
        q->at[j] = guess;
    }
    if (!want_rest) {
        return done(q, x->sign * y->sign);
    }
    carry = 0;
    for (int i = n - 1; i >= 0; i--) {
        int d = carry * PART + rest->at[i];
        rest->at[i] = d / scale;
        carry = d % scale;
    }
    rest->count = n;
    return done(rest, x->sign);
}

int t_big_div(int a, int b, int line) { return divided(a, b, 0, line); }
int t_big_mod(int a, int b, int line) { return divided(a, b, 1, line); }

int t_big_power(int base, int exponent, int line)
{
    int result = t_big_from(1);
    if (exponent < 0) {
        t_kind = T_NUMBER;
        t_failc("a whole number to a negative power is not whole; write real(x) ** n", line);
    }
    while (exponent) {
        if (exponent % 2) {
            result = t_big_mul(result, base, line);
        }
        exponent /= 2;
        if (exponent) {
            base = t_big_mul(base, base, line);
        }
    }
    return result;
}

int t_int_of_big(int a, int line)
{
    struct big *b = BIG(a);
    int most = t_big_from(193710244);
    int n = 0;
    if (order(b, BIG(most)) > 0) {
        int mark = t_open(line);
        t_put_big(a);
        t_puts(" does not fit into an int", 25);
        t_kind = T_NUMBER;
        t_fail(t_close(mark), line);
    }
    for (int i = b->count - 1; i >= 0; i--) {
        n = n * PART + b->at[i];
    }
    return b->sign * n;
}

int t_real_of_big(int a)
{
    struct big *b = BIG(a);
    float f = 0.0;
    int low = b->count > 4 ? b->count - 4 : 0;             /* four are more than a real can hold */
    for (int i = b->count - 1; i >= low; i--) {
        f = f * 10000.0 + b->at[i];
    }
    while (low--) {
        f = f * 10000.0;
    }
    f = b->sign * f;
    return *(int *)&f;
}

/* Every real above 3^14 is a whole number times a power of three, and dividing by three loses nothing. */
int t_big_of_real(int value, int line)
{
    float f = *(float *)&value;
    int power = 0;
    int whole;
    while (f > 4782969.0 || f < -4782969.0) {
        f = f / 3.0;
        power++;
    }
    whole = t_big_from(t_int_of_real(*(int *)&f, line));
    return power ? t_big_mul(whole, t_big_power(t_big_from(3), power, line), line) : whole;
}

int t_big_of_dec(int value, int line)
{
    return t_big_from(t_int_of_dec(value, line));
}

int t_big_sum(int list, int line)
{
    struct t_list *l = (struct t_list *)list;
    int sum = t_big_from(0);
    for (int i = 0; i < l->count; i++) {
        sum = t_big_add(sum, l->at[i], line);
    }
    return sum;
}
