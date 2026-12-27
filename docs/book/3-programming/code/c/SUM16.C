/* SUM16 - the check sum of an IP header, by hand: all pairs of bytes added, what is above 65535 carried round. */
#include <stdio.h>

int main(void)
{
    static char head[20] = { 69, 0, 0, 28, 0, 9, 64, 0, 64, 17, 0, 0, 10, 18, 0, 1, 10, 18, 0, 2 };
    int sum = 0;
    for (int i = 0; i < 20; i += 2) {
        sum += head[i] * 256 + head[i + 1];
    }
    printf("sum %d", sum);
    while (sum > 65535) {
        sum = sum % 65536 + sum / 65536;
    }
    printf(", carried round %d", sum);
    sum = 65535 - sum;
    printf(", check sum %d = bytes %d %d\n", sum, sum / 256, sum % 256);

    head[10] = sum / 256;
    head[11] = sum % 256;
    sum = 0;
    for (int i = 0; i < 20; i += 2) {
        sum += head[i] * 256 + head[i + 1];
    }
    printf("whoever gets it adds everything: %d, carried round %d\n", sum, sum % 65536 + sum / 65536);
    return 0;
}
