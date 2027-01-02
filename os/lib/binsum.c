/* binsum.c - CRC-32, the sum of the Internet protocols and SHA-256 (binary.h).

   All three were made for machines with 32 bits in a register. Here the bits of a number lie in two words, 16 trits in
   each with one bit per trit (bits.h). Shifts, "and" and "or" are single instructions then, and "exclusive or" is two. */
#include <binary.h>
#include <string.h>
#include "internal.h"

/* --- the Internet's sum: pairs of bytes, and what runs over at the top comes in again at the bottom --- */

int bin_sum16(int *sum, const char *bytes, int count)
{
    int n = *sum;
    while (count > 0) {
        int high = bytes[0];
        int low = count > 1 ? bytes[1] : 0;
        if (high < 0 || high > 255 || low < 0 || low > 255) {
            return 0;
        }
        n += high * 256 + low;
        if (n > 65535) {
            n -= 65535;
        }
        bytes += 2;
        count -= 2;
    }
    *sum = n;
    return 1;
}

/* --- CRC-32 --- */

static int table[256][2];              /* what a byte does to the sum; bits as trits, the lower 16 first */

static void make_table(void)
{
    static const int polynomial[2] = { 0t1000001100100000, 0t1110110110111000 };       /* 0x8320, 0xEDB8 */
    __bits_ready();
    for (int i = 0; i < 256; i++) {
        int low = __coded[i];
        int high = 0;
        for (int k = 0; k < 8; k++) {
            int bit = __trit(low, 0);
            low = (low >> 1) + (__trit(high, 0) << 15);
            high >>= 1;
            if (bit) {
                low = (low ^ polynomial[0]) | 0;
                high = (high ^ polynomial[1]) | 0;
            }
        }
        table[i][0] = low;
        table[i][1] = high;
    }
}

/* One byte after the other: it goes into the lowest 8 bits, these 8 choose a line of the table, and the rest moves down. */
static int crc_bytes(int *low, int *high, const char *bytes, int count)
{
    int l = *low;
    int h = *high;
    while (count--) {
        int c = *bytes++;
        int upper;
        const int *t;
        if (c < 0 || c > 255) {
            return 0;
        }
        l = (l ^ __coded[c]) | 0;
        upper = l >> 8;
        t = &table[0][0] + 2 * __plain[l - (upper << 8)];
        c = h >> 8;
        l = ((upper + (h - (c << 8) << 8)) ^ t[0]) | 0;
        h = (c ^ t[1]) | 0;
    }
    *low = l;
    *high = h;
    return 1;
}

#define ONES 21523360                  /* 16 ones: exclusive or with them turns every bit round */

int bin_crc32(int *crc, const char *bytes, int count)
{
    int low;
    int high;
    int done = __checksum(crc, bytes, count);              /* 2027-01-01: by the binary coprocessor, if there is somebody to ask */
    if (done >= 0) {
        return done;
    }
    if (table[255][1] == 0) {             /* the last one to be written */
        make_table();
    }
    low = ONES - __u16_code(crc[0]);   /* a finished sum is stored with all bits turned round */
    high = ONES - __u16_code(crc[1]);
    if (!crc_bytes(&low, &high, bytes, count)) {
        return 0;
    }
    crc[0] = __u16_decode(ONES - low);
    crc[1] = __u16_decode(ONES - high);
    return 1;
}

/* --- SHA-256 --- */

#define SUMS __SHA_SUMS

static const int constants[128] = {    /* the lower 16 bits first */
    0x2F98, 0x428A, 0x4491, 0x7137, 0xFBCF, 0xB5C0, 0xDBA5, 0xE9B5,
    0xC25B, 0x3956, 0x11F1, 0x59F1, 0x82A4, 0x923F, 0x5ED5, 0xAB1C,
    0xAA98, 0xD807, 0x5B01, 0x1283, 0x85BE, 0x2431, 0x7DC3, 0x550C,
    0x5D74, 0x72BE, 0xB1FE, 0x80DE, 0x06A7, 0x9BDC, 0xF174, 0xC19B,
    0x69C1, 0xE49B, 0x4786, 0xEFBE, 0x9DC6, 0x0FC1, 0xA1CC, 0x240C,
    0x2C6F, 0x2DE9, 0x84AA, 0x4A74, 0xA9DC, 0x5CB0, 0x88DA, 0x76F9,
    0x5152, 0x983E, 0xC66D, 0xA831, 0x27C8, 0xB003, 0x7FC7, 0xBF59,
    0x0BF3, 0xC6E0, 0x9147, 0xD5A7, 0x6351, 0x06CA, 0x2967, 0x1429,
    0x0A85, 0x27B7, 0x2138, 0x2E1B, 0x6DFC, 0x4D2C, 0x0D13, 0x5338,
    0x7354, 0x650A, 0x0ABB, 0x766A, 0xC92E, 0x81C2, 0x2C85, 0x9272,
    0xE8A1, 0xA2BF, 0x664B, 0xA81A, 0x8B70, 0xC24B, 0x51A3, 0xC76C,
    0xE819, 0xD192, 0x0624, 0xD699, 0x3585, 0xF40E, 0xA070, 0x106A,
    0xC116, 0x19A4, 0x6C08, 0x1E37, 0x774C, 0x2748, 0xBCB5, 0x34B0,
    0x0CB3, 0x391C, 0xAA4A, 0x4ED8, 0xCA4F, 0x5B9C, 0x6FF3, 0x682E,
    0x82EE, 0x748F, 0x636F, 0x78A5, 0x7814, 0x84C8, 0x0208, 0x8CC7,
    0xFFFA, 0x90BE, 0x6CEB, 0xA450, 0xA3F7, 0xBEF9, 0x78F2, 0xC671,
};

static const int beginning[16] = {
    0xE667, 0x6A09, 0xAE85, 0xBB67, 0xF372, 0x3C6E, 0xF53A, 0xA54F,
    0x527F, 0x510E, 0x688C, 0x9B05, 0xD9AB, 0x1F83, 0xCD19, 0x5BE0,
};

/* For binsha.asm, which explains them. */
#ifndef __SHARED__
char __sha_sums[6561];
char __sha_code[SUMS];
char __sha_low[SUMS];
char __sha_carry[SUMS];                /* not static: the assembler parts use these */
#endif
int  __sha_words[64 * 6];
int  __sha_regs[68 * 8];
void __sha256_rounds(void);

/* The two bytes of half a number, one in each tryte of the word. */
static int lanes(int half)
{
    int high = half / 256;
    return half - high * 256 + (high << 9);
}

void __sha_tables(void)
{
    int size = 1;
    if (__sha_words[6 * 63 + 5]) {         /* the last one to be written */
        return;
    }
    __bits_ready();
#ifndef __SHARED__
    for (int bit = 1; bit < 256; bit += bit) {             /* with every trit the table grows to three times its size */
        for (int i = 0; i < size; i++) {
            __sha_sums[size + i] = __sha_sums[i] + bit;
            __sha_sums[2 * size + i] = __sha_sums[i] + 2 * bit;
        }
        size *= 3;
    }
    for (int i = 0; i < SUMS; i++) {
        __sha_low[i] = i < 256 ? i : __sha_low[i - 256];
        __sha_carry[i] = i < 256 ? 0 : __sha_carry[i - 256] + 1;
        __sha_code[i] = __coded[__sha_low[i]];
    }
#endif
    for (int i = 0; i < 64; i++) {
        __sha_words[6 * i + 4] = lanes(constants[2 * i]);
        __sha_words[6 * i + 5] = lanes(constants[2 * i + 1]);
    }
}

/* Lanes as bits, in the upper 16 trits. */
static int bits_of(int word)
{
    int high = word >> 9;
    return (__coded[word - (high << 9)] << 2) + (__coded[high] << 10);
}

static int busy;                       /* the room for the words and registers is there once for all threads */

static void block(int *state, const char *p)
{
    int *r = __sha_regs;
    __enter(&busy);
    for (int *w = __sha_words; w < __sha_words + 6 * 16; w += 6) {
        w[2] = p[3] + (p[2] << 9);
        w[3] = p[1] + (p[0] << 9);
        w[0] = bits_of(w[2]);
        w[1] = bits_of(w[3]);
        p += 4;
    }
    for (int i = 3; i >= 0; i--) {     /* h and d are the oldest */
        for (int k = 8; k >= 0; k -= 8) {
            r[2] = state[k + 2 * i];
            r[3] = state[k + 2 * i + 1];
            r[0] = bits_of(r[2]);
            r[1] = bits_of(r[3]);
            r += 4;
        }
    }
    __sha256_rounds();
    r = __sha_regs + 64 * 8;
    for (int i = 3; i >= 0; i--) {
        for (int k = 8; k >= 0; k -= 8) {
            char *sum = (char *)&state[k + 2 * i];
            int carry = 0;
            state[k + 2 * i] += r[2];
            state[k + 2 * i + 1] += r[3];
            for (int b = 0; b < 4; b++) {
                int n = sum[b] + carry;
                carry = n > 255;
                sum[b] = carry ? n - 256 : n;
            }
            r += 4;
        }
    }
    __leave(&busy);
}

void bin_sha256_start(struct binsha *s)
{
    memset(s, 0, sizeof(*s));
    __sha_tables();
    for (int i = 0; i < 16; i++) {
        s->state[i] = lanes(beginning[i]);
    }
}

int bin_sha256(struct binsha *s, const char *bytes, int count)
{
    for (int i = 0; i < count; i++) {
        if (bytes[i] < 0 || bytes[i] > 255) {
            return 0;
        }
    }
    while (count > 0) {
        int n = 64 - s->count;
        if (n > count) {
            n = count;
        }
        memcpy(s->part + s->count, bytes, n);
        s->count += n;
        bytes += n;
        count -= n;
        if (s->count == 64) {
            block(s->state, s->part);
            s->count = 0;
            s->blocks++;
        }
    }
    return 1;
}

void bin_sha256_end(struct binsha *s, char *digest)
{
    int bits[2];
    int blocks[2];
    int more[2];
    u32_set(blocks, s->blocks / 65536, s->blocks % 65536);
    u32_shl(bits, blocks, 9);          /* 512 bits in a block; what falls off belongs into the upper half */
    u32_set(more, 0, 8 * s->count);
    u32_add(bits, bits, more);
    u32_shr(more, blocks, 23);
    s->part[s->count++] = 128;
    if (s->count > 56) {
        memset(s->part + s->count, 0, 64 - s->count);
        block(s->state, s->part);
        s->count = 0;
    }
    memset(s->part + s->count, 0, 56 - s->count);
    u32_write(s->part + 56, more, BIN_BIG);
    u32_write(s->part + 60, bits, BIN_BIG);
    block(s->state, s->part);
    for (int i = 0; i < 8; i++) {
        const char *b = (const char *)&s->state[2 * i];
        for (int k = 0; k < 4; k++) {
            digest[4 * i + k] = b[3 - k];
        }
    }
}
