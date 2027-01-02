/* binnum.c - whole numbers in bytes, and arithmetic with 32 bits (binary.h). */
#include <binary.h>
#include <wide.h>
#include <string.h>
#include "internal.h"

#define CHUNK 16777216                 /* three bytes, 2^24 */
#define PARTS 4                        /* words that hold 64 bits, and one more */

/* The lowest byte comes first in here. Returns 0 when something is no byte. */
static int take_bytes(char *to, const char *from, int size, int how)
{
    int big = __trit(how, 1);
    if (size < 1 || size > 8) {
        return 0;
    }
    for (int i = 0; i < size; i++) {
        int c = from[big ? size - 1 - i : i];
        if (c < 0 || c > 255) {
            return 0;
        }
        to[i] = c;
    }
    return 1;
}

static void put_bytes(char *to, const char *b, int size, int how)
{
    int big = __trit(how, 1);
    for (int i = 0; i < size; i++) {
        to[big ? size - 1 - i : i] = b[i];
    }
}

int bin_read(int *value, const char *bytes, int size, int how)
{
    char b[8];
    int n;
    if (!take_bytes(b, bytes, size, how)) {
        return 0;
    }
    n = b[--size];
    if (n > 127 && __trit(how, 0)) {
        n -= 256;
    }
    while (size--) {
        int c = b[size];
        /* 193710244 is 756680 * 256 + 164, and the lowest word is -756681 * 256 + 92 */
        if (n > 756679 && (n > 756680 || c > 164) || n < -756680 && (n < -756681 || c < 92)) {
            return 0;
        }
        n = n * 256 + c;               /* n * 256 alone may go round, and c brings it back */
    }
    *value = n;
    return 1;
}

int bin_write(char *bytes, int value, int size, int how)
{
    char b[8];
    int negative = value < 0;
    int n = negative ? -1 - value : value;       /* two's complement: the same bits, all turned round */
    if (size < 1 || size > 8 || negative && !__trit(how, 0)) {
        return 0;
    }
    for (int i = 0; i < size; i++) {
        int rest = n / 256;
        b[i] = n - rest * 256;
        n = rest;
    }
    if (n || b[size - 1] > 127 && __trit(how, 0)) {
        return 0;
    }
    if (negative) {
        for (int i = 0; i < size; i++) {
            b[i] = 255 - b[i];
        }
    }
    put_bytes(bytes, b, size, how);
    return 1;
}

/* With one word more than needed, so that nothing runs over on the way. The number fits when the words above are 0. */
int bin_read_wide(int *r, int words, const char *bytes, int size, int how)
{
    char b[9];
    int sum[PARTS];
    int chunk[PARTS];
    int part[PARTS];
    memset(b, 0, sizeof(b));
    if (words < 1 || !take_bytes(b, bytes, size, how)) {
        return 0;
    }
    if (b[size - 1] > 127 && __trit(how, 0)) {
        memset(b + size, 255, 9 - size);         /* as if it had been written with nine bytes */
    }
    wide_set(chunk, CHUNK, PARTS);
    wide_set(sum, b[8] == 255 ? -1 : 0, PARTS);
    for (int i = 6; i >= 0; i -= 3) {
        wide_mul(sum, sum, chunk, PARTS);
        wide_set(part, b[i] + 256 * b[i + 1] + 65536 * b[i + 2], PARTS);
        wide_add(sum, sum, part, PARTS);
    }
    for (int i = words; i < PARTS; i++) {
        if (sum[i]) {
            return 0;
        }
    }
    memset(r, 0, words * sizeof(int));
    memcpy(r, sum, (words < PARTS ? words : PARTS) * sizeof(int));
    return 1;
}

int bin_write_wide(char *bytes, const int *a, int words, int size, int how)
{
    char b[9];
    int left[PARTS];
    int part[PARTS];
    int chunk[PARTS];
    int negative = 0;
    int top = words;
    if (size < 1 || size > 8) {
        return 0;
    }
    while (top && a[top - 1] == 0) {
        top--;
    }
    if (top >= PARTS) {
        return 0;
    }
    memset(left, 0, sizeof(left));
    memcpy(left, a, top * sizeof(int));
    if (top && left[top - 1] < 0) {
        if (!__trit(how, 0)) {
            return 0;
        }
        negative = 1;                  /* -1 - a, as above */
        wide_neg(left, left, PARTS);
        wide_set(part, 1, PARTS);
        wide_sub(left, left, part, PARTS);
    }
    wide_set(chunk, CHUNK, PARTS);
    for (int i = 0; i < 9; i += 3) {
        wide_divide(left, part, left, chunk, PARTS);
        b[i] = part[0] % 256;
        b[i + 1] = part[0] / 256 % 256;
        b[i + 2] = part[0] / 65536;
    }
    for (int i = size; i < 9; i++) {
        if (b[i]) {
            return 0;
        }
    }
    if (left[0] || left[1] || b[size - 1] > 127 && __trit(how, 0)) {
        return 0;
    }
    for (int i = 0; negative && i < size; i++) {
        b[i] = 255 - b[i];
    }
    put_bytes(bytes, b, size, how);
    return 1;
}

/* --- 32 bits --- */

#ifdef __SHARED__
void __bits_ready(void) { }
#else
char __coded[256];                     /* the bits of a byte as 8 trits, see bits.h */
char __plain[3281];                    /* and back */

void __bits_ready(void)
{
    if (__coded[255]) {                  /* the last one to be written */
        return;
    }
    for (int i = 1; i < 256; i++) {    /* what is there already, moved by one place, and the new bit */
        int c = __coded[i / 2] * 3 + i % 2;
        __plain[c] = i;
        __coded[i] = c;
    }
}
#endif

int __u16_code(int half)
{
    int high = half / 256;
    return __coded[half - high * 256] + (__coded[high] << 8);
}

int __u16_decode(int c)
{
    int high = c >> 8;                 /* only 0 and 1 fall off, which is never a half */
    return __plain[c - (high << 8)] + __plain[high] * 256;
}

void u32_set(int *r, int high, int low)
{
    r[0] = low;
    r[1] = high;
}

void u32_add(int *r, const int *a, const int *b)
{
    int low = a[0] + b[0];
    int high = a[1] + b[1];
    if (low > 65535) {
        low -= 65536;
        high++;
    }
    r[0] = low;
    r[1] = high > 65535 ? high - 65536 : high;
}

void u32_sub(int *r, const int *a, const int *b)
{
    int low = a[0] - b[0];
    int high = a[1] - b[1];
    if (low < 0) {
        low += 65536;
        high--;
    }
    r[0] = low;
    r[1] = high < 0 ? high + 65536 : high;
}

/* 65535 * 65535 is more than a word holds, so one side goes byte by byte. */
static int times(int a, int b, int *carry)
{
    int first = a * (b % 256);
    int second = a * (b / 256);
    int low = first % 65536 + second % 256 * 256;
    *carry = first / 65536 + second / 256 + low / 65536;
    return low % 65536;
}

/* 2027-01-01: the binary coprocessor multiplies and divides, where there is one. All the others stay here: to bring two numbers into binary and one
   back takes longer than they do, which is 330 to 430 cycles with the chip. */
void u32_mul(int *r, const int *a, const int *b)
{
    int carry;
    int other;
    int low;
    int high;
    if (u32_order(r, a, b, U32_TIMES, NULL)) {
        return;
    }
    low = times(a[0], b[0], &carry);
    high = carry + times(a[0], b[1], &other) + times(a[1], b[0], &other);
    r[0] = low;
    r[1] = high % 65536;
}

void u32_and(int *r, const int *a, const int *b)
{
    __bits_ready();
    r[0] = __u16_decode(__u16_code(a[0]) & __u16_code(b[0]));
    r[1] = __u16_decode(__u16_code(a[1]) & __u16_code(b[1]));
}

void u32_or(int *r, const int *a, const int *b)
{
    __bits_ready();
    r[0] = __u16_decode(__u16_code(a[0]) | __u16_code(b[0]));
    r[1] = __u16_decode(__u16_code(a[1]) | __u16_code(b[1]));
}

void u32_xor(int *r, const int *a, const int *b)
{
    __bits_ready();
    r[0] = __u16_decode((__u16_code(a[0]) ^ __u16_code(b[0])) | 0);          /* 1 ^ 1 is -1, and the larger one of that and 0 is 0 */
    r[1] = __u16_decode((__u16_code(a[1]) ^ __u16_code(b[1])) | 0);
}

void u32_not(int *r, const int *a)
{
    r[0] = 65535 - a[0];
    r[1] = 65535 - a[1];
}

static int power(int n)
{
    int p = 1;
    while (n--) {
        p += p;
    }
    return p;
}

void u32_shl(int *r, const int *a, int n)
{
    int low = a[0];
    int high = a[1];
    int p;
    if (n >= 16) {
        high = low;
        low = 0;
        n -= 16;
    }
    if (n >= 16) {
        high = 0;
        n = 0;
    }
    p = power(16 - n);                 /* what is above moves on: high = the lower 16 - n bits, then n bits of low */
    r[1] = high % p * (65536 / p) + low / p;
    r[0] = low % p * (65536 / p);
}

void u32_shr(int *r, const int *a, int n)
{
    int low = a[0];
    int high = a[1];
    int p;
    if (n >= 16) {
        low = high;
        high = 0;
        n -= 16;
    }
    if (n >= 16) {
        low = 0;
        n = 0;
    }
    p = power(n);
    r[0] = low / p + high % p * (65536 / p);
    r[1] = high / p;
}

void u32_rol(int *r, const int *a, int n)
{
    int low = a[0];
    int high = a[1];
    int p;
    n %= 32;
    if (n < 0) {
        n += 32;
    }
    if (n >= 16) {
        low = a[1];
        high = a[0];
        n -= 16;
    }
    p = power(16 - n);
    r[0] = low % p * (65536 / p) + high / p;
    r[1] = high % p * (65536 / p) + low / p;
}

void u32_ror(int *r, const int *a, int n)
{
    u32_rol(r, a, -(n % 32));
}

/* As on paper, bit by bit: the rest moves up, takes the next bit of a, and where b fits into it, it is taken off. */
void u32_div(int *quotient, int *rest, const int *a, const int *b)
{
    int left[2];
    int r[2];
    if (u32_order(quotient, a, b, U32_DIVIDE, rest)) {
        return;
    }
    left[0] = a[0];
    left[1] = a[1];
    r[0] = r[1] = 0;
    for (int i = 0; i < 32; i++) {
        int over = r[1] >= 32768;      /* the 33rd bit of the rest */
        int c0 = left[0] >= 32768;
        int c1 = left[1] >= 32768;
        int c2 = r[0] >= 32768;
        r[1] = 2 * r[1] + c2 - over * 65536;
        r[0] = 2 * r[0] + c1 - c2 * 65536;
        left[1] = 2 * left[1] + c0 - c1 * 65536;
        left[0] = 2 * left[0] - c0 * 65536;
        if (over || r[1] > b[1] || r[1] == b[1] && r[0] >= b[0]) {
            u32_sub(r, r, b);
            left[0]++;
        }
    }
    quotient[0] = left[0];
    quotient[1] = left[1];
    rest[0] = r[0];
    rest[1] = r[1];
}

int u32_compare(const int *a, const int *b)
{
    return a[1] != b[1] ? a[1] <=> b[1] : a[0] <=> b[0];
}

int u32_read(int *r, const char *bytes, int how)
{
    char b[8];
    if (!take_bytes(b, bytes, 4, how)) {
        return 0;
    }
    r[0] = b[0] + 256 * b[1];
    r[1] = b[2] + 256 * b[3];
    return 1;
}

void u32_write(char *bytes, const int *a, int how)
{
    char b[4];
    b[0] = a[0] % 256;
    b[1] = a[0] / 256;
    b[2] = a[1] % 256;
    b[3] = a[1] / 256;
    put_bytes(bytes, b, 4, how);
}
