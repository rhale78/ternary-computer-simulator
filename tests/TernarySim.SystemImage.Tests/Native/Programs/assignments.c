#include <stdio.h>
char bytes[10];
int words[10];
trit signs[10];
int calls;

int next(void)
{
    return calls++;
}

int main(void)
{
    int x = 5;
    int *p = words;
    char *q = bytes;
    x += 3; x -= 1; x *= 7; x /= 2; x %= 13; x <<= 2; x >>= 1; x ^= 5; x |= 3; x &= 40; x @= 0t1111;
    printf("%d\n", x);
    for (int i = 0; i < 10; i++) {
        *p++ = i * i;
        *q++ = i * 3000;
        signs[i] = i;
    }
    while (p > words) {
        printf("%d ", *--p);
    }
    puts("");
    while (q > bytes) {
        printf("%d ", *--q);
    }
    puts("");
    words[next()] += 100;
    words[next()]++;
    ++words[next()];
    words[next()]--;
    x = words[next()]--;
    printf("%d %d %d %d %d %d %d\n", words[0], words[1], words[2], words[3], words[4], x, calls);
    x = bytes[3]++ + ++bytes[4];
    printf("%d %d %d\n", x, bytes[3], bytes[4]);
    signs[0]++; signs[0]++; signs[1] = signs[0]--;
    printf("%d %d\n", signs[0], signs[1]);
    x = calls = words[5] = bytes[5] = 9842;
    printf("%d %d %d %d\n", x, calls, words[5], bytes[5]);
    p = words + 2;
    *p++ += 7;
    *p-- *= 3;
    printf("%d %d %d\n", (int)(p - words), words[2], words[3]);
    return 0;
}
