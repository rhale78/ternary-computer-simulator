/* SECDUMP.C - read one sector straight from the disk controller and show it (a trusted program)
   SECDUMP n [from [count]]   shows trytes from .. from + count - 1 of sector n, nine to a row */
#include <stdio.h>
#include <stdlib.h>

#define SECTOR 729
#define PORT_COMMAND 54
#define PORT_SECTOR 55
#define PORT_ADDRESS 56
#define PORT_COUNT 57
#define PORT_STATUS 58

static char buffer[SECTOR];

int main(int argc, char **argv)
{
    int n;
    int from = 0;
    int count = 54;
    int i;

    asm(".equ __trusted, 1");
    if (argc < 2) {
        fprintf(stderr, "usage: SECDUMP sector [from [count]]\n");
        return 1;
    }
    n = atoi(argv[1]);
    if (argc > 2) {
        from = atoi(argv[2]);
    }
    if (argc > 3) {
        count = atoi(argv[3]);
    }
    __out(PORT_SECTOR, n);
    __out(PORT_ADDRESS, (int)buffer);
    __out(PORT_COUNT, 1);
    __out(PORT_COMMAND, 1);
    while (__in(PORT_STATUS) > 0) {
    }
    if (__in(PORT_STATUS) < 0) {
        fprintf(stderr, "the disk could not be read\n");
        return 2;
    }
    for (i = from; i < from + count && i < SECTOR; i++) {
        if ((i - from) % 9 == 0) {
            printf("%4d:", i);
        }
        printf(" %5d", buffer[i]);
        if ((i - from) % 9 == 8 || i == from + count - 1) {
            printf("\n");
        }
    }
    return 0;
}
