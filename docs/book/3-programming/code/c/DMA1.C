/* DMA1.C - the block mover: fill 3000 trytes, copy them, compare */
#include <stdio.h>
#include <string.h>
#include <dos.h>

int main(void)
{
    static char source[3000];
    static char target[3000];
    struct blockmove fill;
    struct blockmove copy;

    memset(&fill, 0, sizeof(fill));
    fill.to = (int)source;
    fill.count = 3000;
    fill.rows = 1;
    fill.fill = 1;
    fill.value = 7;
    printf("fill: %d\n", dos_blockmove(&fill));

    memset(&copy, 0, sizeof(copy));
    copy.to = (int)target;
    copy.from = (int)source;
    copy.count = 3000;
    copy.rows = 1;
    printf("copy: %d\n", dos_blockmove(&copy));
    printf("source[0]=%d source[2999]=%d target[0]=%d target[2999]=%d\n", source[0], source[2999], target[0], target[2999]);
    printf("equal: %d\n", memcmp(source, target, 3000) == 0);
    return 0;
}
