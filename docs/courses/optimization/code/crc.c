/* crc.c - one job on six levels: the CRC-32 of 2,000 bytes. All versions give the same number, and each is faster than the one before.

     tern cc crc.c crcfast.asm -o CRC.EXE          or, in TernDOS:   CC CRC.C CRCFAST.ASM

   Level 1 is how a textbook explains it. Level 6 is a chip. */
#include <binary.h>
#include <bits.h>
#include "measure.h"

#define SIZE 2000

static char data[SIZE];
static int sum[2];                     /* the result: the lower 16 bits, then the upper 16 */

/* --- 1: as in the textbook, with a library for numbers of 32 bits --- */

static void textbook(void)
{
    static const int polynomial[2] = { 0x8320, 0xEDB8 };
    int crc[2] = { 0xFFFF, 0xFFFF };
    for (int i = 0; i < SIZE; i++) {
        int byte[2] = { data[i], 0 };
        u32_xor(crc, crc, byte);
        for (int bit = 0; bit < 8; bit++) {
            int falls_out = crc[0] % 2;
            u32_shr(crc, crc, 1);
            if (falls_out) {
                u32_xor(crc, crc, polynomial);
            }
        }
    }
    u32_not(sum, crc);
}

/* --- 2: the same steps, but a number is kept in a form in which they are cheap: one bit in each trit --- */

static void as_trits(void)
{
    int poly_low = bits(0x8320);
    int poly_high = bits(0xEDB8);
    int low = bits(0xFFFF);
    int high = low;
    for (int i = 0; i < SIZE; i++) {
        low = low ^ bits(data[i]) | 0;
        for (int bit = 0; bit < 8; bit++) {
            int falls_out = low @ 1;
            low = (low >> 1) + (high @ 1) * 14348907;      /* to place 15 */
            high >>= 1;
            if (falls_out) {
                low = low ^ poly_low | 0;
                high = high ^ poly_high | 0;
            }
        }
    }
    sum[0] = 0xFFFF - bits_int(low);
    sum[1] = 0xFFFF - bits_int(high);
}

/* --- 3: eight steps at once: what they do depends only on one byte, so 256 answers are worked out before --- */

int crc_coded[256];                    /* a byte as bits in trits */
int crc_table[3281][2];                /* found with a byte in that form, so most places stay empty */

static void make_table(void)
{
    int poly_low = bits(0x8320);
    int poly_high = bits(0xEDB8);
    for (int i = 0; i < 256; i++) {
        int low = bits(i);
        int high = 0;
        crc_coded[i] = low;
        for (int bit = 0; bit < 8; bit++) {
            int falls_out = low @ 1;
            low = (low >> 1) + (high @ 1) * 14348907;
            high >>= 1;
            if (falls_out) {
                low = low ^ poly_low | 0;
                high = high ^ poly_high | 0;
            }
        }
        crc_table[crc_coded[i]][0] = low;
        crc_table[crc_coded[i]][1] = high;
    }
}

static void with_table(void)
{
    int low = bits(0xFFFF);
    int high = low;
    for (int i = 0; i < SIZE; i++) {
        int upper;
        const int *t;
        low = low ^ crc_coded[data[i]] | 0;
        upper = low >> 8;                                  /* the 8 bits that stay */
        t = crc_table[low - (upper << 8)];                 /* chosen by the 8 that leave */
        low = upper + (high << 10 >> 2) ^ t[0] | 0;        /* the lower half of high comes down */
        high = high >> 8 ^ t[1] | 0;
    }
    sum[0] = 0xFFFF - bits_int(low);
    sum[1] = 0xFFFF - bits_int(high);
}

/* --- 4: the same loop, tidied: pointers instead of indexes, two bytes in a round --- */

static void tidied(void)
{
    int low = bits(0xFFFF);
    int high = low;
    const char *p = data;
    for (int n = SIZE / 2; n > 0; n--) {
        int upper;
        const int *t;
        low = low ^ crc_coded[*p++] | 0;
        upper = low >> 8;
        t = crc_table[low - (upper << 8)];
        low = upper + (high << 10 >> 2) ^ t[0] | 0;
        high = high >> 8 ^ t[1] | 0;
        low = low ^ crc_coded[*p++] | 0;
        upper = low >> 8;
        t = crc_table[low - (upper << 8)];
        low = upper + (high << 10 >> 2) ^ t[0] | 0;
        high = high >> 8 ^ t[1] | 0;
    }
    sum[0] = 0xFFFF - bits_int(low);
    sum[1] = 0xFFFF - bits_int(high);
}

/* --- 5: in assembly, see crcfast.asm --- */

void crc_fast(int *low_and_high, const char *bytes, int count);

static void in_assembly(void)
{
    int crc[2];
    crc[0] = crc[1] = bits(0xFFFF);
    crc_fast(crc, data, SIZE);
    sum[0] = 0xFFFF - bits_int(crc[0]);
    sum[1] = 0xFFFF - bits_int(crc[1]);
}

/* --- 6: the binary coprocessor U27. The library asks the kernel, and the kernel feeds the chip --- */

static void with_the_chip(void)
{
    sum[0] = sum[1] = 0;
    bin_crc32(sum, data, SIZE);
}

int main(void)
{
    for (int i = 0; i < SIZE; i++) {
        data[i] = (i * 7 + i / 9) % 256;
    }
    printf("CRC-32 of %d bytes on six levels      cycles   each byte\n", SIZE);
    MEASURE(textbook());
    report("1 textbook, a library for 32 bits", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    MEASURE(as_trits());
    report("2 one bit in each trit", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    MEASURE(make_table());
    report("  making the table", 256);
    MEASURE(with_table());
    report("3 a table", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    MEASURE(tidied());
    report("4 the same, tidied", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    MEASURE(in_assembly());
    report("5 in assembly", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    MEASURE(with_the_chip());
    report("6 with the chip", SIZE);
    printf("  the sum is %04x%04x\n", sum[1], sum[0]);
    return 0;
}
