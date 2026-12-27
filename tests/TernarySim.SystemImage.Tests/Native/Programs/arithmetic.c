#include <stdio.h>
/* Every operator with values that are not known when the program is compiled. */
int a = 1234567;
int b = -89;
char c = 9841;
trit t = -1;

static void show(const char *what, int value)
{
    printf("%s=%d\n", what, value);
}

int main(void)
{
    show("add", a + b);
    show("sub", a - b);
    show("mul", a * b);
    show("div", a / b);
    show("mod", a % b);
    show("neg div", -a / 10);
    show("neg mod", -a % 10);
    show("min", a & b);
    show("max", a | b);
    show("sum3", a ^ b);
    show("mask", a @ 0t111);
    show("inv", ~a);
    show("shl", b << 5);
    show("shr", a >> 5);
    show("shl const 15", b << 15);
    show("shr const 14", a >> 14);
    show("shl gone", b << 18);
    show("wrap", 193710244 + (a > 0));
    show("char wrap", (char)(c + 1));
    show("trit", (trit)(t - 1));
    show("cmp", a <=> b);
    show("cmp2", b <=> a);
    show("cmp3", a <=> a);
    show("not", !a + !!b);
    show("logic", (a && b) + (a || 0) * 2 + (t && !t) * 4);
    for (int k = -30; k <= 30; k += 7) {
        printf("%d %d %d %d %d %d %d %d\n", k * 2, k * 3, k * 5, k * 7, k * 8, k * 10, k * 26, k * 100);
    }
    return a @ 0t1111;
}
