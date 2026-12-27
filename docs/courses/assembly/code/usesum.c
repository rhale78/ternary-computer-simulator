/* usesum.c - calls a function that is written in assembly */
#include <stdio.h>

int sum_words(int *p, int n);

int main(void)
{
    int list[5] = { 10, 20, 30, 40, -5 };

    printf("sum_words(list, 5) = %d\n", sum_words(list, 5));
    printf("sum_words(list, 0) = %d\n", sum_words(list, 0));
    return 0;
}
