/* rec.c - a function that calls itself without an end: the stack runs out */
#include <stdio.h>

int f(int n)
{
    return f(n + 1) + 1;
}

int main(void)
{
    printf("start\n");
    printf("%d\n", f(0));
    return 0;
}
