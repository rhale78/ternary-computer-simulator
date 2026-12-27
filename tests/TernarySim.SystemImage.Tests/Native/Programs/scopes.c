#include <stdio.h>
int x = 1;
static int hidden = 10;
extern int later;

int counter(void)
{
    static int n;
    static int step = 2;
    n += step;
    return n;
}

int other(void)
{
    static int n = 100;
    return n++;
}

int shadow(int x)
{
    int r = x;
    { int x = 5; r += x; { extern int x; r += x * 1000; } }
    return r;
}

int main(void)
{
    int X = 3, a = 4, sp = 5, b = 6;
    enum { LOW, MIDDLE = 5, HIGH } colour = HIGH;
    typedef int number;
    number n = 7;
    counter();
    counter();
    other();
    printf("%d %d\n", counter(), other());
    printf("%d %d %d\n", shadow(2), hidden, later);
    printf("%d %d %d %d %d %d\n", X, a, sp, b, colour, n);
    { typedef char number; number n = 9842; printf("%d %d\n", n, (int)sizeof(number)); }
    printf("%d\n", LOW + MIDDLE);
    return 0;
}
int later = 33;
