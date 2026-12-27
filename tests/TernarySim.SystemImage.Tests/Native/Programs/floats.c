/* floats.c - every use of float that the language has. Values are shown as whole numbers and as the stored word. */
#include <stdio.h>

int calls;
float table[] = { 1.5, -2, 0.25f, 1e3, 5., .5, 3 };
static double single = -1.0 / 3;
struct point { char tag; float x, y; };
struct point origin = { 7, 1.25, -1.25 };

int word(float x) { return *(int *)&x; }
void show(float x) { printf("%d:%d ", word(x), (int)(x * 1000)); }
float half(float x) { return x / 2; }
float from(int n) { return n; }
int whole(float x) { return x; }
char small(float x) { return x; }
float next(void) { calls++; return calls + 0.5; }
int *place(int *p) { calls++; return p; }
float *spot(float *p) { calls++; return p; }
float average(float *list, int count) {
    float sum = 0;
    for (int i = 0; i < count; i++) { sum += list[i]; }
    return sum / count;
}
float sum(int count, ...) {
    float total = 0;
    va_list args;
    va_start(args, count);
    while (count--) { total += va_arg(args, float); }
    va_end(args);
    return total;
}
float power(float x, int n) { return n == 0 ? 1 : n % 2 ? x * power(x, n - 1) : power(x * x, n / 2); }

int main(void)
{
    float a = 2.5;
    float b = -0.75;
    int n = 7;
    char c = 100;
    trit t = -1;
    volatile float v = 1;
    float list[3] = { 1, a, b };
    struct point p;

    for (int i = 0; i < 7; i++) { show(table[i]); }
    show(single); show(origin.x + origin.y); show(origin.tag / 2.0);
    printf("\n");
    show(a + b); show(a - b); show(a * b); show(a / b); show(-a); show(+b); show(a + n); show(n - a); show(c * b); show(t * a);
    show(1 / 3.0 * 3); show(1.0 / 3); show(a * 0); show(0.5 * 2);
    printf("\n");
    printf("%d %d %d %d %d %d ", a < b, a <= b, a > b, a >= b, a == b, a != b);
    printf("%d %d %d %d ", a <=> b, b <=> a, a <=> 2.5, b < 0);
    printf("%d %d %d %d %d ", b >= 0, a > 0, 0 < a, 0 > b, n > a);
    printf("%d %d %d %d ", !a, !(a - a), a && b, a - a || 0);
    printf("%d %d\n", a - 2.5 == 0, 1.0 / 3 * 3 == 1);
    if (a) { printf("a "); }
    if (a - a) { printf("never "); } else { printf("zero "); }
    if (b < a && b < 0 && !(a < b)) { printf("less "); }
    printf("%d %d %d ", b ?? 1 : 2 : 3, a ?? 1 : 2 : 3, (a - a) ?? 1 : 2 : 3);
    branch (b * a) { neg: printf("neg "); zero: printf("zero "); pos: printf("pos "); }
    branch (0.001) { neg: printf("neg "); zero: printf("zero "); pos: printf("pos "); }
    show(n > 5 ? 1 : a); show(n < 5 ? n : 0.25); show(t ?? n : a : c);
    printf("\n");
    n = a; printf("%d ", n);
    n = b; printf("%d ", n);
    c = (char)300.7; printf("%d ", c);
    c = small(12345.6); printf("%d ", c);
    t = (trit)4.2; printf("%d ", t);
    printf("%d %d %d ", whole(-9.99), (int)99.99, (char)a);
    show(from(12345)); show((float)n); show((float)(int)a); show(half(9)); show(from(193710244));
    printf("\n");
    a += 1; show(a); a -= b; show(a); a *= 2; show(a); a /= 4; show(a); a += n; show(a);
    show(a++); show(a); show(++a); show(a--); show(--a);
    n = 10; n += 2.75; printf("%d ", n); n *= 0.5; printf("%d ", n); n /= 0.25; printf("%d ", n);
    c = 10; c *= 1.5; printf("%d ", c); c -= 0.5; printf("%d ", c);
    printf("%d ", n -= 0.5);
    v += 0.5; v *= v; show(v); show(v++); show(v);
    printf("\n");
    list[1] += list[0]; show(list[1]);
    calls = 0; *spot(&list[2]) += next(); show(list[2]); printf("%d ", calls);
    calls = 0; *place(&n) *= 1.5; printf("%d %d ", n, calls);
    calls = 0; show((*spot(list + 1))++); show(list[1]); printf("%d ", calls);
    calls = 0; list[calls++] += 2; show(list[0]); printf("%d ", calls);
    p.x = 1.5; p.y = p.x = p.x * 2; show(p.x + p.y); p.y -= 0.125; show(p.y);
    float *q = list; *q++ = 4; *q++ += 0.5; show(list[0]); show(list[1]); printf("%d ", q - list);
    printf("\n");
    show(average(table, 7)); show(sum(3, 1.5, 2.5, a)); show(power(1.5, 9)); show(power(-0.5, 3));
    show(next() * next() - next()); show(half(half(3) + half(5)) * half(2));
    show((a = 3, a * 2)); show(a = n); show((n = (int)3.9)); show(sizeof(float) + sizeof(1.5) + sizeof a);
    show((float)__trit(9.0, 14)); show(1e19 * 10 / 1e19); show(1e-19 / 1000);
    int s = 0;
    for (float x = 0; x < 1; x += 0.125) { s++; }
    for (float x = 3; x; x--) { s += 100; }
    while (a > 1) { a /= 3; s += 1000; }
    do { a = a * 3; s += 10000; } while (a < 50);
    printf("%d\n", s);
    return a;
}
