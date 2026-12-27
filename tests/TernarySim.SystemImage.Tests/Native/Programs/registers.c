#include <stdio.h>
/* Names that are also registers, and more values at once than there are registers. */
int a = 1, b = 2, c = 3, d = 4, e = 5, x = 6, y = 7, sp = 8, fp = 9;
int A(int B) { return B + a; }

int deep(int p, int q, int r, int s)
{
    return ((p + q) * (r - s)) - ((p - q) * (r + s)) + (((p ^ r) + (q & s)) * ((p | s) - (q @ 0t11)))
        + (((p + 1) * (q + 2)) - ((r + 3) * (s + 4))) * (((p + 5) - (q + 6)) * ((r + 7) - (s + 8)));
}

int calls(int p, int q)
{
    return (p + A(q)) * (A(p) - q) + (A(A(p)) + A(q) * (p + A(p + q * A(1))));
}

int many(int n)
{
    int i, j, k, l, m, o, u = 0;
    for (i = 0; i < n; i++)
        for (j = i; j < n; j++) {
            k = i * j; l = k + i; m = l - j; o = m ^ k;
            u += k + l * m - o;
        }
    return u;
}

int main(void)
{
    x = a + b * c - d / e + x * y - sp % fp;
    printf("%d %d %d\n", x, A(4), a + A(b));
    printf("%d %d\n", deep(11, -7, 5, 23), deep(-100, 200, 300, -400));
    printf("%d\n", calls(3, 4));
    printf("%d\n", many(12));
    return 0;
}
