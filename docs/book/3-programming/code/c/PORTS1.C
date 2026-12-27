/* PORTS1.C - talk to chips with IN and OUT (a trusted program) */
#include <stdio.h>

int main(void)
{
    int first;
    int later;
    volatile int spin;

    asm(".equ __trusted, 1");
    printf("clock port: %d kHz\n", __in(103));
    first = __in(72);                 /* milliseconds since the machine started */
    for (spin = 0; spin < 20000; spin++) {
    }
    later = __in(72);
    printf("20000 empty loops took %d ms of machine time\n", later - first);
    printf("pin A0 now: %d\n", __in(0));
    return 0;
}
