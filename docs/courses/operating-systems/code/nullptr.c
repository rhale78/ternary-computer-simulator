/* nullptr.c - writes through a pointer that points nowhere */
#include <stdio.h>

int main(void)
{
    int *p = 0;

    printf("before\n");
    *p = 5;
    printf("after\n");
    return 0;
}
