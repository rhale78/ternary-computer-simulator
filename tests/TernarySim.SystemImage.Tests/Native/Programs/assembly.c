#include <stdio.h>
asm("triple:\tLD\tA, [SP+2]\n\tMUL\tA, 3\n\tRET");
int triple(int n);

int flags(int a, int b)
{
    asm("\tLD\tA, [FP+4]\n\tLD\tB, [FP+6]\n\tCMP\tA, B\n\tMFS\tA, FLAGS\n\tMSK\tA, 1");
}

int main(void)
{
    int version[2] = { 0, 0 };
    printf("%d %d %d %d\n", triple(14), flags(1, 2), flags(2, 2), flags(3, 2));
    printf("%d\n", __syscall(1000, 1, 2) < 0);
    printf("%d\n", version[0]);
    return 0;
}
