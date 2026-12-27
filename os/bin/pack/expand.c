/* expand.c - the way back. Nothing that stands in the archive is trusted: a damaged block gives 0 and never writes
   outside of its place. */
#include "pack.h"
#include <string.h>

#define QUICK 5                            /* codes up to this length are found with one look into a table */

struct tree {
    char quick_symbol[243];                /* by the next five trits, + 121 */
    char quick_length[243];                /* 0: a longer code, or none */
    char symbols[MOST_SYMBOLS];            /* in the order of their codes */
    int  counts[DEEPEST + 1];              /* codes of each length */
};

static struct tree main_tree;
static struct tree low_tree;
static struct tree far_tree;

static const char *in;
static const char *in_end;
static int coming;                         /* the next trits, the first one at the top of the word */
static int coming_count;
static int missing;                        /* trytes that were read behind the end, as zeros */

static void fill(void)
{
    while (coming_count <= 9) {
        if (in < in_end) {
            coming += *in++ << (9 - coming_count);
        } else {
            missing++;
        }
        coming_count += 9;
    }
}

/* Up to nine trits as a number. */
static int take(int trits)
{
    int value;
    fill();
    value = coming >> 9 >> (9 - trits);
    coming <<= trits;
    coming_count -= trits;
    return value;
}

static int read_tree(struct tree *t, int symbols)
{
    static char lengths[MOST_SYMBOLS];
    int code = 0;
    int place = 0;
    memset(t, 0, sizeof(struct tree));
    for (int i = 0; i < symbols; i++) {
        lengths[i] = take(2) + 4;
        if (lengths[i] == 0) {
            int run = take(3) + 13;
            if (i + run >= symbols) {
                return 0;
            }
            while (run-- > 0) {
                lengths[++i] = 0;
            }
        }
    }
    for (int length = 1; length <= DEEPEST; length++) {
        code *= 3;
        for (int i = 0; i < symbols; i++) {
            if (lengths[i] != length) {
                continue;
            }
            if (code >= powers[length]) {
                return 0;                  /* more codes than there can be */
            }
            t->counts[length]++;
            t->symbols[place++] = i;
            if (length <= QUICK) {
                int first = code * powers[QUICK - length];
                memset(t->quick_symbol + first, i, powers[QUICK - length]);
                memset(t->quick_length + first, length, powers[QUICK - length]);
            }
            code++;
        }
    }
    return 1;
}

/* The next symbol, or -1. */
static int next(const struct tree *t)
{
    int look;
    int length;
    if (coming_count <= 9) {
        fill();
    }
    look = (coming >> 13) + 121;
    length = t->quick_length[look];
    if (length) {
        coming <<= length;
        coming_count -= length;
        return t->quick_symbol[look];
    }
    {
        int code = 0;                      /* its digits so far, less the first code of that length */
        int place = 0;
        for (length = 1; length <= DEEPEST; length++) {
            code = code * 3 + (coming >> 13 >> 4) + 1;
            coming <<= 1;
            coming_count--;
            if (code < t->counts[length]) {
                return t->symbols[place + code];
            }
            code -= t->counts[length];
            place += t->counts[length];
        }
    }
    return -1;
}

/* The number behind a symbol of split_number() in squeeze.c. */
static int number(int symbol)
{
    int k;
    int step;
    if (symbol < 2) {
        return symbol + 1;
    }
    k = (symbol - 2) / 6 + 1;
    step = powers[k - 1];
    return powers[k] + (symbol - 2) % 6 * step + (k > 1 ? take(k - 1) + (step - 1) / 2 : 0);
}

int expand(const char *from, int packed, char *to, int length)
{
    char *p = to;
    char *end = to + length;
    in = from;
    in_end = from + packed;
    coming = coming_count = missing = 0;
    if (!read_tree(&main_tree, MAIN_SYMBOLS) || !read_tree(&low_tree, LOW_SYMBOLS) || !read_tree(&far_tree, FAR_SYMBOLS)) {
        return 0;
    }
    while (p < end) {
        int s = next(&main_tree);
        if (s < 0) {
            return 0;
        }
        if (s < MAIN_UPPER) {
            *p++ = s - 121;
        } else if (s < MAIN_LENGTH) {
            int low = next(&low_tree);
            int value = (s - MAIN_UPPER - 40) * 243 + low - 121;
            if (low < 0) {
                return 0;
            }
            *p++ = value;
        } else {
            int count = number(s - MAIN_LENGTH) + LEAST - 1;
            int away = next(&far_tree);
            if (away < 0) {
                return 0;
            }
            away = number(away);
            if (away > p - to || count > end - p) {
                return 0;
            }
            /* One tryte after the other: a repetition may begin in what it writes itself. */
            for (const char *source = p - away; count > 0; count--) {
                *p++ = *source++;
            }
        }
    }
    return missing * 9 <= coming_count && in == in_end;
}
