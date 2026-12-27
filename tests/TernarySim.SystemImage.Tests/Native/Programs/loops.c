#include <stdio.h>
int data[50];
char text[50];
/* Loops as programs write them: counters, pointers, searching, nested, and with early ends. */
int find(const int *p, int n, int what)
{
    for (int i = 0; i < n; i++) {
        if (p[i] == what) return i;
    }
    return -1;
}

void sort(int *a, int n)
{
    int swapped;
    do {
        swapped = 0;
        for (int i = 1; i < n; i++) {
            if (a[i - 1] > a[i]) {
                int t = a[i];
                a[i] = a[i - 1];
                a[i - 1] = t;
                swapped = 1;
            }
        }
    } while (swapped);
}

int gcd(int a, int b)
{
    while (b) {
        int r = a % b;
        a = b;
        b = r;
    }
    return a;
}

int main(void)
{
    int seed = 7, sum = 0, *p;
    for (int i = 0; i < 50; i++) {
        seed = (seed * 137 + 41) % 1009;
        data[i] = seed - 500;
        text[i] = 'a' + i % 26;
    }
    text[49] = 0;
    sort(data, 50);
    for (p = data; p < data + 50; p += 7) printf("%d ", *p);
    for (int i = 49; i >= 0; i -= 3) sum += data[i] * (i & 1 ? 1 : 2);
    printf("\n%d %d %d %d\n", sum, find(data, 50, data[31]), find(data, 50, 5000), gcd(1071, 462));
    for (char *a = text, *z = text + 48; a < z; a++, z--) { char t = *a; *a = *z; *z = t; }
    puts(text);
    return 0;
}
