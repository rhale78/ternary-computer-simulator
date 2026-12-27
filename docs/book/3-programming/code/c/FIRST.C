/* FIRST.C - variables, a loop, and a decision */
#include <stdio.h>

int main(void)
{
    int sum = 0;
    int i;

    for (i = 1; i <= 10; i++) {
        sum += i;
    }
    printf("The sum of 1 to 10 is %d\n", sum);
    printf("In balanced ternary that is %t\n", sum);
    if (sum > 50) {
        puts("big");
    } else {
        puts("small");
    }
    return 0;
}
