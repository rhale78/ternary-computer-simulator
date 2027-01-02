/* binary.c - checksums with the binary coprocessor U27. Single calculations have a trap of their own, INT 35 in trap.asm.
 *
 * The chip remembers nothing for anybody: whoever uses it writes first and reads at the end, and no interrupt comes between.
 * So a long row of bytes goes through in pieces, and the sum goes back into variables after each of them. */
#include "kernel.h"

#define PIECE 81                        /* words with two bytes: about 1,800 cycles without interrupts */

#define PORT_BINARY  135
#define PORT_SECONDNUMBER  137
#define PORT_HALF    138
#define PORT_BITSLOW 133                /* the bits of A as they are, 16 in a word */
#define PORT_BITSUP  132
#define PORT_NUMBER  136
#define ORDER_XOR    3
#define ORDER_HALF   -3                 /* the upper 16 bits as a number, and A turns by 16 places */
#define POLY_LOW     0t1000001100100000 /* 0x8320 */
#define POLY_HIGH    0t1110110110111000 /* 0xEDB8 */

int chip_bytes(char *bytes, int words); /* trap.asm */

static void give(int port, int value)
{
    __out(port, value);
    while (__in(PORT_BINARY) > 0) { }
}

/* First whoever uses the ports by itself may finish: the chip does not listen while it works. */
static void put(int *sum)
{
    while (__in(PORT_BINARY) > 0) { }
    give(PORT_HALF, sum[1]);
    give(PORT_HALF, sum[0]);
}

static void get(int *sum)
{
    give(PORT_BINARY, ORDER_HALF);
    sum[1] = __in(PORT_NUMBER);
    give(PORT_BINARY, ORDER_HALF);
    sum[0] = __in(PORT_NUMBER);
}

/* The chip takes two bytes at once. For one alone it adds the byte without carry, and the eight steps are done here, on its bits: one in each
   trit, so that | 0 makes an exclusive or out of the sum modulo 3. */
static void one_byte(int byte)
{
    give(PORT_SECONDNUMBER, byte);
    give(PORT_BINARY, ORDER_XOR);
    int low = __in(PORT_BITSLOW);
    int high = __in(PORT_BITSUP);
    for (int i = 0; i < 8; i++) {
        int falls = __trit(low, 0);
        low = (low >> 1) + __trit(high, 0) * 14348907;      /* to place 15 */
        high >>= 1;
        if (falls) {
            low = (low ^ POLY_LOW) | 0;
            high = (high ^ POLY_HIGH) | 0;
        }
    }
    __out(PORT_BITSLOW, low);
    __out(PORT_BITSUP, high);
}

/* CRC-32 of bytes, one in each tryte. Returns 0 when something is no byte; then *result is as it was. The caller has looked at both places
   in memory. Others may run between two pieces, so afterwards they are looked at again. */
int checksum(int *result, char *bytes, int count)
{
    int sum[2];
    sum[0] = 65535 - result[0];         /* a finished sum is stored with all bits turned round */
    sum[1] = 65535 - result[1];
    while (count > 0) {
        int words = count / 2 > PIECE ? PIECE : count / 2;
        int fine = 1;
        int f = irq_off();
        put(sum);
        if (words) fine = chip_bytes(bytes, words);
        else if (*bytes < 0 || *bytes > 255) fine = 0;
        else one_byte(*bytes);
        get(sum);
        irq_restore(f);
        if (!fine) return 0;
        bytes += words ? 2 * words : 1;
        count -= words ? 2 * words : 1;
        if (count > 0 && need_resched) {
            yield();
            if (current->killed || bad_buffer(result, 2 * sizeof(int)) || not_readable(bytes, count)) return E_INTR;
        }
    }
    result[0] = 65535 - sum[0];
    result[1] = 65535 - sum[1];
    return 1;
}
