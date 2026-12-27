/* inflate.c - unpacks DEFLATE: codes of different lengths (Huffman) for letters and for "the same as so many bytes before".

   The bits come lowest first. They are kept as a coded binary number (bits.h): each bit is a trit, 0 or 1. So a shift by
   trits goes on by bits, `&` with ones takes some of them, and what is taken leads straight into a table. The tables have
   gaps, because the coded numbers of 8 bits lie between 0 and 3280.

   The packed data may come from a stranger. Nothing in it is trusted: every code, distance and length is looked at. */
#include <inflate.h>
#include <stdlib.h>
#include <string.h>
#include <sys.h>

#define WINDOW   32768                     /* so far back a repetition can reach */
#define OUT      (2 * WINDOW)
#define SPARE    300                       /* so much is free before anything is written: the longest repetition has 258 */
#define QUICK    8                         /* codes up to this length are found with one look into a table */
#define SPREAD   3281                      /* 11111111 as a coded number, and one more */
#define DEEPEST  15
#define SYMBOLS  288
#define FARS     32
#define ONES8    3280                      /* BITS(8) */

struct tree {
    char quick[SPREAD];                    /* by the next 8 bits: 27 * symbol + length. 0: a longer code, or none */
    char symbols[SYMBOLS];                 /* in the order of their codes */
    char counts[DEEPEST + 1];              /* codes of each length */
};

struct room {
    struct tree main;
    struct tree far;
    char coded[256];                       /* a byte as a coded number */
    char value[SPREAD];                    /* and back */
    char lengths[SYMBOLS + FARS];
    char out[OUT];
};

static const char length_base[29] = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
static const char length_more[29] = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
static const int far_base[30] = {
    1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289,
    16385, 24577
};
static const char far_more[30] = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
static const char ones[9] = { 0, 1, 4, 13, 40, 121, 364, 1093, 3280 };

static struct room *z;
static int (*more)(void *with, const char **piece);
static int (*take_out)(void *with, const char *bytes, int count);
static void *with;
static const char *in;
static const char *in_end;
static int ended;
static int hold;                           /* the next bits, the first one lowest */
static int held;                           /* so many */
static int missing;                        /* bytes that were read behind the end, as zeros */
static int bad;                            /* something was no byte, or the data has come to an end too early */
static char *at;                           /* in z->out: here the next byte goes */
static char *given;                        /* and up to here take() has them */
static int enough;
static int sum_a;                          /* the sum of ZLIB (Adler-32) */
static int sum_b;

/* --- bits --- */

/* The next byte, or 0 behind the end: some bits more than there are may be looked at, but not used. -1: no byte */
static int next_byte(void)
{
    if (in >= in_end && !ended) {
        int count = more(with, &in);
        ended = count <= 0;
        in_end = count > 0 ? in + count : in;
    }
    if (ended) {
        missing++;
        return 0;
    }
    return *in++;
}

/* At least 11 bits. */
static int fill(void)
{
    while (held <= 10) {
        int byte = in < in_end ? *in++ : next_byte();
        if (byte < 0 || byte > 255 || missing > 3) {
            bad = 1;
            return 0;
        }
        hold += UNCHECKED(z->coded[byte]) << held;      /* 0 to 255: looked at three lines above */
        held += 8;
    }
    return 1;
}

/* Up to 8 bits as a number. 0 and `bad` when there are none */
static int few(int bits)
{
    int v;
    if (held <= 10 && !fill()) {
        return 0;
    }
    v = z->value[hold & ones[bits]];
    hold >>= bits;
    held -= bits;
    return v;
}

static int number(int bits)
{
    int low;
    if (bits <= 8) {
        return few(bits);
    }
    low = few(8);
    return low + 256 * few(bits - 8);
}

/* --- the trees --- */

/* 0: more codes than there can be. Fewer are allowed; who meets a code that is not there finds out. */
static int make_tree(struct tree *t, const char *lengths, int count)
{
    int offsets[DEEPEST + 2];
    int left = 1;
    int code = 0;                          /* as it comes, its first bit in the lowest trit */
    int place = 0;
    memset(t, 0, sizeof(struct tree));
    for (int i = 0; i < count; i++) {
        t->counts[lengths[i]]++;
    }
    t->counts[0] = 0;
    offsets[1] = 0;
    for (int i = 1; i <= DEEPEST; i++) {
        left = 2 * left - t->counts[i];
        if (left < 0) {
            return 0;
        }
        offsets[i + 1] = offsets[i] + t->counts[i];
    }
    for (int i = 0; i < count; i++) {
        if (lengths[i]) {
            t->symbols[offsets[lengths[i]]++] = i;
        }
    }
    for (int length = 1; length <= QUICK; length++) {
        int top = 1 << length - 1;
        for (int n = t->counts[length]; n > 0; n--) {
            int entry = 27 * t->symbols[place++] + length;
            int bit = top;
            for (int i = 0; i < 256; i++) {
                int spot = code + (UNCHECKED(z->coded[i]) << length);      /* i: the head of the loop */
                if (spot >= SPREAD) {
                    break;
                }
                UNCHECKED(t->quick[spot]) = entry;      /* the line above; code and coded[] are never negative */
            }
            while (code & bit) {           /* one more, and the carry goes the other way */
                code -= bit;
                bit = bit / 3;
            }
            code += bit;
        }
    }
    return 1;
}

/* A code of more than 8 bits, bit by bit. -1: there is none */
static int long_symbol(const struct tree *t)
{
    int code = 0;
    int first = 0;
    int place = 0;
    for (int length = 1; length <= DEEPEST; length++) {
        int count = t->counts[length];
        if (held == 0 && !fill()) {
            return -1;
        }
        code += hold @ 1;
        hold >>= 1;
        held--;
        if (code - count < first) {
            return t->symbols[place + code - first];
        }
        place += count;
        first = 2 * (first + count);
        code *= 2;
    }
    return -1;
}

static int symbol(const struct tree *t)
{
    int entry;
    if (held <= 10 && !fill()) {
        return -1;
    }
    entry = t->quick[hold & ONES8];
    if (entry == 0) {
        return long_symbol(t);
    }
    hold >>= entry @ 0t111;
    held -= entry @ 0t111;
    return entry >> 3;                     /* rounds, and a length of 8 is little enough */
}

/* --- what comes out --- */

static void add_up(const char *p, int count)
{
    int a = sum_a;
    int b = sum_b;
    while (count > 0) {
        int some = count < 729 ? count : 729;       /* so many fit into a word before the remainder is taken */
        count -= some;
        for (; some > 0; some--) {
            a += *p++;
            b += a;
        }
        a %= 65521;
        b %= 65521;
    }
    sum_a = a;
    sum_b = b;
}

static void give(void)
{
    int count = at - given;
    if (count > 0 && !enough) {
        add_up(given, count);
        enough = !take_out(with, given, count);
    }
    given = at;
}

/* Gives away what is there, and keeps what a repetition may still need. */
static void make_room(void)
{
    give();
    if (at - z->out > WINDOW) {
        memmove(z->out, at - WINDOW, WINDOW);       /* the two overlap */
        at = given = z->out + WINDOW;
    }
}

/* --- blocks --- */

static int plain_block(void)
{
    int size;
    int check;
    hold >>= held % 8;                     /* the rest of this byte is nothing */
    held -= held % 8;
    size = number(16);
    check = number(16);
    if (bad || size + check != 65535) {
        return 0;
    }
    while (size > 0 && !enough) {
        int count;
        /* 2026-12-26: was looked at only behind the memcpy() below. Many blocks of one byte wrote behind the buffer. */
        if (at >= z->out + OUT - SPARE) {
            make_room();
        }
        if (held > 0) {                    /* one or two bytes are here already */
            if (8 * missing >= held) {
                return 0;
            }
            *at++ = z->value[hold & ONES8];
            hold >>= 8;
            held -= 8;
            size--;
            continue;
        }
        if (in >= in_end) {
            int byte = next_byte();
            if (ended || byte < 0 || byte > 255) {
                return 0;
            }
            *at++ = byte;
            size--;
        }
        count = in_end - in < size ? in_end - in : size;
        count = count < z->out + OUT - at ? count : z->out + OUT - at;
        for (int i = 0; i < count; i++) {
            if (in[i] < 0 || in[i] > 255) {
                return 0;
            }
        }
        memcpy(at, in, count);
        at += count;
        in += count;
        size -= count;
    }
    return 1;
}

static int packed_block(void)
{
    char *end = z->out + OUT - SPARE;
    while (!enough) {
        int s = symbol(&z->main);
        int count;
        int away;
        if (s < 0) {
            return 0;
        }
        if (at >= end) {
            make_room();
        }
        if (s < 256) {
            *at++ = s;
            continue;
        }
        if (s == 256) {
            return 1;
        }
        if (s > 285) {
            return 0;
        }
        count = length_base[s - 257];
        if (length_more[s - 257]) {
            count += few(length_more[s - 257]);
        }
        s = symbol(&z->far);
        if (s < 0 || s >= 30) {
            return 0;
        }
        away = far_base[s];
        if (far_more[s]) {
            away += number(far_more[s]);
        }
        if (away > at - z->out || bad) {
            return 0;
        }
        /* One byte after the other: a repetition may begin in what it writes itself. */
        {
            const char *from = at - away;
            char *to = at;
            at += count;
            do {
                *to++ = *from++;
            } while (--count > 0);
        }
    }
    return 1;
}

static int fixed_trees(void)
{
    memset(z->lengths, 8, 144);
    memset(z->lengths + 144, 9, 112);
    memset(z->lengths + 256, 7, 24);
    memset(z->lengths + 280, 8, 8);
    memset(z->lengths + SYMBOLS, 5, 32);
    return make_tree(&z->main, z->lengths, SYMBOLS) && make_tree(&z->far, z->lengths + SYMBOLS, 32);
}

static int own_trees(void)
{
    static const char order[19] = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
    int main_count = few(5) + 257;
    int far_count = few(5) + 1;
    int count = few(4) + 4;
    int all = main_count + far_count;
    if (bad || main_count > 286 || far_count > 30) {
        return 0;
    }
    memset(z->lengths, 0, 19);
    for (int i = 0; i < count; i++) {
        z->lengths[order[i]] = few(3);
    }
    if (!make_tree(&z->main, z->lengths, 19)) {
        return 0;
    }
    for (int i = 0; i < all;) {
        int s = symbol(&z->main);
        int again;
        int what = 0;
        if (s < 0) {
            return 0;
        }
        if (s < 16) {
            z->lengths[i++] = s;
            continue;
        }
        if (s == 16) {
            if (i == 0) {
                return 0;
            }
            what = z->lengths[i - 1];
        }
        again = s == 16 ? 3 + few(2) : s == 17 ? 3 + few(3) : 11 + few(7);
        if (again > all - i) {
            return 0;
        }
        memset(z->lengths + i, what, again);
        i += again;
    }
    return z->lengths[256] != 0 && make_tree(&z->main, z->lengths, main_count) && make_tree(&z->far, z->lengths + main_count, far_count);
}

static int work(int framed)
{
    int last = 0;
    if (framed) {
        int method = few(8);
        int flags = few(8);
        if (bad || method % 16 != 8 || method / 16 > 7 || (256 * method + flags) % 31 != 0 || flags / 32 % 2) {
            return 0;
        }
    }
    while (!last && !enough) {
        int kind;
        last = few(1);
        kind = few(2);
        if (bad) {
            return 0;
        }
        if (kind == 0 ? !plain_block() : kind == 3 || !(kind == 1 ? fixed_trees() : own_trees()) || !packed_block()) {
            give();
            return 0;
        }
    }
    give();
    if (framed && !enough) {
        int b;
        int a;
        hold >>= held % 8;
        held -= held % 8;
        b = 256 * few(8);
        b += few(8);
        a = 256 * few(8);
        a += few(8);
        return !bad && a == sum_a && b == sum_b && 8 * missing <= held;
    }
    return 1;
}

int inflate(int (*source)(void *with, const char **piece), int (*take)(void *with, const char *bytes, int count), void *argument, int framed)
{
    int result;
    z = malloc(sizeof(struct room));
    if (z == NULL) {
        return E_NOMEM;
    }
    for (int i = 0; i < 256; i++) {
        int coded = 0;
        for (int bit = 128, weight = 2187; bit > 0; bit /= 2, weight /= 3) {
            coded += i / bit % 2 * weight;
        }
        z->coded[i] = coded;
        z->value[coded] = i;
    }
    more = source;
    take_out = take;
    with = argument;
    in = in_end = NULL;
    ended = hold = held = missing = bad = enough = 0;
    sum_a = 1;
    sum_b = 0;
    at = given = z->out;
    result = work(framed);
    free(z);
    z = NULL;
    return result;
}
