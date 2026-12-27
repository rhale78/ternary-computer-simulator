#include <stdio.h>
#define SIZE 2000
char composite[SIZE];

int main(void)
{
    int count = 0;
    int last = 0;
    for (int i = 2; i < SIZE; i++) {
        if (!composite[i]) {
            count++;
            last = i;
            for (int k = i * i; k < SIZE; k += i) {
                composite[k] = 1;
            }
        }
    }
    printf("%d primes, the last is %d\n", count, last);
    return 0;
}
