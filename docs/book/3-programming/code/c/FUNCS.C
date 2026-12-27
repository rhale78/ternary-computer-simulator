/* FUNCS.C - functions, an array, a string */
#include <stdio.h>
#include <string.h>

int gcd(int a, int b)
{
    return b == 0 ? a : gcd(b, a % b);
}

int largest(int list[], int count)
{
    int best = list[0];
    int i;

    for (i = 1; i < count; i++) {
        if (list[i] > best) {
            best = list[i];
        }
    }
    return best;
}

int main(void)
{
    int numbers[6] = { 12, 7, 99, 42, 3, 64 };
    char word[20] = "ternary";
    int i;

    printf("gcd(84, 36) = %d\n", gcd(84, 36));
    printf("largest = %d\n", largest(numbers, 6));
    printf("%s has %d letters\n", word, strlen(word));
    for (i = strlen(word) - 1; i >= 0; i--) {
        putchar(word[i]);
    }
    putchar('\n');
    return 0;
}
