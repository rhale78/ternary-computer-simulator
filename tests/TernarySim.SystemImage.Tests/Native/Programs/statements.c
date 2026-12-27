#include <stdio.h>
int classify(int n)
{
    if (n < 0) {
        return -1;
    } else if (n == 0) {
        return 0;
    }
    return 1;
}

int main(void)
{
    int n = 0;
    int i;
    for (i = 0; ; i++) {
        if (i == 3) {
            continue;
        }
        if (i > 9) {
            break;
        }
        n += i;
    }
    printf("%d %d\n", n, i);
    while (n > 0) {
        n -= 7;
        if (n % 5 == 0) break;
    }
    printf("%d\n", n);
    do {
        n++;
        if (n < 10) continue;
        putchar('.');
    } while (n < 15);
    printf("\n%d\n", n);
    i = 0;
again:
    if (i < 3) {
        printf("%d;", i);
        i++;
        goto again;
    }
    for (int k = 0; k < 3; k++) {
        for (int m = 0; m < 3; m++) {
            if (m * k == 2) goto out;
            printf("[%d%d]", k, m);
        }
    }
out:
    puts("");
    printf("%d %d %d\n", classify(-5), classify(0), classify(77));
    ;
    { int n = 3; { int n = 4; printf("%d", n); } printf("%d", n); }
    printf(" %d\n", n);
    return 0;
}
