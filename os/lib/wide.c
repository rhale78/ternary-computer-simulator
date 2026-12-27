/* wide.c - whole numbers of several words. The sums are in widesum.asm. */
#include <wide.h>
#include <string.h>
#include <ctype.h>
#include <sys.h>

void wide_set(int *r, int value, int words)
{
    memset(r, 0, words * sizeof(int));
    *r = value;                        /* a negative number needs nothing more either */
}

void wide_neg(int *r, const int *a, int words)
{
    while (words--) {
        *r++ = -*a++;
    }
}

/* The highest word that differs decides, because the words below it cannot make up for one. */
int wide_compare(const int *a, const int *b, int words)
{
    while (words--) {
        if (a[words] != b[words]) {
            return a[words] <=> b[words];
        }
    }
    return 0;
}

static int sign(const int *a, int words)
{
    while (words--) {
        if (a[words]) {
            return a[words] <=> 0;
        }
    }
    return 0;
}

/* As on paper: a line for every word of b, moved by its place. Low and high halves of the products are added apart. */
int wide_mul(int *r, const int *a, const int *b, int words)
{
    int sum[2 * WIDE_MOST];
    int line[2 * WIDE_MOST];
    memset(sum, 0, sizeof(sum));
    for (int i = 0; i < words; i++) {
        if (b[i] == 0) {
            continue;
        }
        memset(line, 0, sizeof(line));
        for (int k = 0; k < words; k++) {
            line[i + k] = a[k] * b[i];
        }
        wide_add(sum, sum, line, 2 * words);
        memset(line, 0, sizeof(line));
        for (int k = 0; k < words; k++) {
            line[i + k + 1] = __mulh(a[k], b[i]);
        }
        wide_add(sum, sum, line, 2 * words);
    }
    memcpy(r, sum, words * sizeof(int));
    return sign(sum + words, words) != 0;
}

/* a = a * 3 + low, one trit to the left */
static void move_up(int *a, int low, int words)
{
    while (words--) {
        int high = __trit(*a, 17);     /* it moves into the next word */
        *a = *a * 3 + low;
        low = high;
        a++;
    }
}

/* Trit by trit from the top: bring down the next one, take b away as often as it goes, which is twice at most. */
int wide_divide(int *q, int *rest, const int *a, const int *b, int words)
{
    int top[WIDE_MOST];
    int by[WIDE_MOST + 1];             /* one word more, because three times the rest may not fit */
    int left[WIDE_MOST + 1];
    int quotient[WIDE_MOST];
    int sign_a = sign(a, words);
    int sign_b = sign(b, words);
    if (sign_b == 0) {
        return 0;
    }
    memset(by, 0, sizeof(by));
    memset(left, 0, sizeof(left));
    memset(quotient, 0, sizeof(quotient));
    memcpy(top, a, words * sizeof(int));
    memcpy(by, b, words * sizeof(int));
    if (sign_a < 0) {
        wide_neg(top, top, words);
    }
    if (sign_b < 0) {
        wide_neg(by, by, words);
    }
    for (int i = words - 1; i >= 0; i--) {
        for (int k = 17; k >= 0; k--) {
            int one[WIDE_MOST];
            int digit = 0;
            move_up(left, __trit(top[i], k), words + 1);
            if (sign(left, words + 1) < 0) {
                wide_add(left, left, by, words + 1);
                digit = -1;
            } else {
                while (wide_compare(left, by, words + 1) >= 0) {
                    wide_sub(left, left, by, words + 1);
                    digit++;
                }
            }
            move_up(quotient, digit < 2 ? digit : -1, words);
            if (digit == 2) {          /* 2 is 1T: one more in the place above */
                wide_set(one, 3, words);
                wide_add(quotient, quotient, one, words);
            }
        }
    }
    if (sign_a * sign_b < 0) {
        wide_neg(quotient, quotient, words);
    }
    if (sign_a < 0) {
        wide_neg(left, left, words);
    }
    memcpy(q, quotient, words * sizeof(int));
    memcpy(rest, left, words * sizeof(int));
    return 1;
}

char *wide_text(char *to, const int *a, int words)
{
    char digits[9 * WIDE_MOST + 2];
    char *p = digits + sizeof(digits);
    int left[WIDE_MOST];
    int million[WIDE_MOST];
    int six[WIDE_MOST];
    memcpy(left, a, words * sizeof(int));
    wide_set(million, 1000000, words);
    if (sign(a, words) < 0) {
        wide_neg(left, left, words);
    }
    *--p = 0;
    do {
        int n;
        int more;
        wide_divide(left, six, left, million, words);
        more = sign(left, words);
        n = *six;
        for (int i = 0; i < 6 && (more || n || i == 0); i++) {
            *--p = '0' + n % 10;
            n /= 10;
        }
        if (!more) {
            break;
        }
    } while (1);
    if (sign(a, words) < 0) {
        *--p = '-';
    }
    return strcpy(to, p);
}

int wide_read(int *r, const char *s, int words)
{
    const char *start = s;
    int ten[WIDE_MOST];
    int digit[WIDE_MOST];
    int negative = *s == '-';
    if (*s == '-' || *s == '+') {
        s++;
    }
    wide_set(ten, 10, words);
    wide_set(r, 0, words);
    if (!isdigit(*s)) {
        return 0;
    }
    while (isdigit(*s)) {
        wide_set(digit, *s++ - '0', words);
        if (wide_mul(r, r, ten, words) || wide_add(r, r, digit, words)) {
            wide_set(r, 0, words);
            return 0;
        }
    }
    if (negative) {
        wide_neg(r, r, words);
    }
    return s - start;
}
