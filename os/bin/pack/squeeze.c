/* squeeze.c - finds what came before, and writes the rest with short codes. */
#include "pack.h"
#include <stdlib.h>
#include <string.h>

#define HEADS 6561                         /* 3^8 lists of places that may begin alike */
#define NONE  -9841
#define TRIES 9                            /* places of a list that are looked at */

struct work {
    int  head[HEADS];                      /* the last place of each list, or -1 */
    char back[BLOCK];                      /* how far the place before it in the list is, - 9841 so that it fits a tryte */
    char lengths[BLOCK];                   /* what was found: 0 one tryte, or the length of a repetition */
    char values[BLOCK];                    /* that tryte, or the distance - 9841 */
    int  main_counts[MAIN_SYMBOLS];
    int  low_counts[LOW_SYMBOLS];
    int  far_counts[FAR_SYMBOLS];
    char main_lengths[MAIN_SYMBOLS];
    char low_lengths[LOW_SYMBOLS];
    char far_lengths[FAR_SYMBOLS];
    int  main_codes[MAIN_SYMBOLS];
    int  low_codes[LOW_SYMBOLS];
    int  far_codes[FAR_SYMBOLS];
};

/* A number from 1 on: 1 and 2 have a symbol each. From 3 on, each range up to the next power of three has six symbols,
   and further trits say which number of the sixth it is. */
static int symbol;
static int more;                           /* how many trits follow */
static int rest;                           /* and their value, balanced */

static void split_number(int value)
{
    int k = 1;
    int step;
    if (value < 3) {
        symbol = value - 1;
        more = 0;
        return;
    }
    while (value >= powers[k + 1]) {
        k++;
    }
    step = powers[k - 1];
    value -= powers[k];
    symbol = 2 + 6 * (k - 1) + value / step;
    more = k - 1;
    rest = value % step - (step - 1) / 2;
}

/* --- finding --- */

static int slot(const char *p)
{
    return ((p[0] << 6 ^ p[1] << 3 ^ p[2]) @ 0t11111111) + (HEADS - 1) / 2;
}

static int distance;

static int longest(const struct work *w, const char *from, int at, int length)
{
    int best = 0;
    int place = w->head[slot(from + at)];
    int limit = length - at < LONGEST ? length - at : LONGEST;
    for (int tries = 0; tries < TRIES && place >= 0 && at - place <= FARTHEST; tries++) {
        const char *a = from + at;
        const char *b = from + place;
        if (best == 0 || a[best] == b[best]) {
            int same = 0;
            while (same < limit && a[same] == b[same]) {
                same++;
            }
            /* Three trytes from far away cost more than they save. */
            if (same > best && (same > LEAST || same == LEAST && at - place < 729)) {
                best = same;
                distance = at - place;
                if (same == limit) {
                    break;
                }
            }
        }
        if (w->back[place] == NONE) {
            break;
        }
        place -= w->back[place] + 9841;
    }
    return best;
}

static void remember(struct work *w, const char *from, int at)
{
    int *head = &w->head[slot(from + at)];
    int away = at - *head;
    w->back[at] = *head < 0 || away > FARTHEST ? NONE : away - 9841;
    *head = at;
}

/* Cuts the block into single trytes and repetitions. Returns how many there are. */
static int find_repetitions(struct work *w, const char *from, int length)
{
    int count = 0;
    int at = 0;
    int last = length - LEAST;             /* the last place where a repetition may begin */
    for (int i = 0; i < HEADS; i++) {
        w->head[i] = -1;
    }
    while (at < length) {
        int found = at <= last ? longest(w, from, at, length) : 0;
        int value = from[at];
        if (at <= last) {
            remember(w, from, at);
        }
        if (found && found < 27 && at < last) {
            int now = distance;
            /* One tryte later there may be a longer one. */
            if (longest(w, from, at + 1, length) > found + 1) {
                found = 0;
            }
            distance = now;
        }
        if (found) {
            int end = at + found;
            split_number(found - LEAST + 1);
            w->main_counts[MAIN_LENGTH + symbol]++;
            split_number(distance);
            w->far_counts[symbol]++;
            w->lengths[count] = found;
            w->values[count++] = distance - 9841;
            while (++at < end) {
                if (at <= last) {
                    remember(w, from, at);
                }
            }
        } else {
            int upper = value >> 5;
            if (upper) {
                w->main_counts[MAIN_UPPER + 40 + upper]++;
                w->low_counts[value - (upper << 5) + 121]++;
            } else {
                w->main_counts[value + 121]++;
            }
            w->lengths[count] = 0;
            w->values[count++] = value;
            at++;
        }
    }
    return count;
}

/* --- writing trits, the highest of a number first --- */

static char *out;
static char *out_end;                      /* no use in going on behind it */
static int waiting;                        /* trits that do not fill a tryte yet */
static int waiting_count;

static void put(int value, int trits)
{
    waiting = (waiting << trits) + value;
    waiting_count += trits;
    if (waiting_count >= 9) {
        int above = waiting_count - 9;
        int full = waiting >> above;
        if (out < out_end) {
            *out = full;
        }
        out++;
        waiting -= full << above;
        waiting_count = above;
    }
}

/* A code with the digits 0 to 2 becomes one with the trits T to 1. */
static void put_code(int code, int length)
{
    put(code - (powers[length] - 1) / 2, length);
}

static void put_lengths(const char *lengths, int symbols)
{
    for (int i = 0; i < symbols; i++) {
        put(lengths[i] - 4, 2);
        if (lengths[i] == 0) {             /* and how many more zeros there are */
            int run = 0;
            while (run < 26 && i + 1 < symbols && lengths[i + 1] == 0) {
                i++;
                run++;
            }
            put(run - 13, 3);
        }
    }
}

static void put_number(int value, const char *lengths, const int *codes)
{
    split_number(value);
    put_code(codes[symbol], lengths[symbol]);
    if (more) {
        put(rest, more);
    }
}

int squeeze(const char *from, int length, char *to)
{
    struct work *w = calloc(1, sizeof(struct work));
    int count;
    if (w == NULL) {
        return E_NOMEM;
    }
    count = find_repetitions(w, from, length);
    tree_lengths(w->main_counts, MAIN_SYMBOLS, w->main_lengths);
    tree_lengths(w->low_counts, LOW_SYMBOLS, w->low_lengths);
    tree_lengths(w->far_counts, FAR_SYMBOLS, w->far_lengths);
    tree_codes(w->main_lengths, MAIN_SYMBOLS, w->main_codes);
    tree_codes(w->low_lengths, LOW_SYMBOLS, w->low_codes);
    tree_codes(w->far_lengths, FAR_SYMBOLS, w->far_codes);
    out = to;
    out_end = to + length;
    waiting = 0;
    waiting_count = 0;
    put_lengths(w->main_lengths, MAIN_SYMBOLS);
    put_lengths(w->low_lengths, LOW_SYMBOLS);
    put_lengths(w->far_lengths, FAR_SYMBOLS);
    for (int i = 0; i < count && out < out_end; i++) {
        int value = w->values[i];
        if (w->lengths[i]) {
            put_number(w->lengths[i] - LEAST + 1, w->main_lengths + MAIN_LENGTH, w->main_codes + MAIN_LENGTH);
            put_number(value + 9841, w->far_lengths, w->far_codes);
        } else {
            int upper = value >> 5;
            int s = upper ? MAIN_UPPER + 40 + upper : value + 121;
            put_code(w->main_codes[s], w->main_lengths[s]);
            if (upper) {
                s = value - (upper << 5) + 121;
                put_code(w->low_codes[s], w->low_lengths[s]);
            }
        }
    }
    if (waiting_count) {
        put(0, 9 - waiting_count);
    }
    free(w);
    return out - to < length ? out - to : 0;
}
