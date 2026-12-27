#include <stdio.h>
#include <stdarg.h>
int add(int a, int b) { return a + b; }
int sub(int a, int b) { return a - b; }
int mul(int a, int b) { return a * b; }
int (*table[])(int, int) = { add, sub, &mul };
typedef int (*operation)(int, int);

int apply(operation f, int a, int b)
{
    return f(a, b);
}

operation choose(int n)
{
    return n < 0 ? sub : n == 0 ? add : mul;
}

int total(int count, ...)
{
    va_list args;
    int sum = 0;
    va_start(args, count);
    while (count-- > 0) {
        sum += va_arg(args, int);
    }
    va_end(args);
    return sum;
}

void say(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vprintf(format, args);
    va_end(args);
}

int ackermann(int m, int n)
{
    return m == 0 ? n + 1 : n == 0 ? ackermann(m - 1, 1) : ackermann(m - 1, ackermann(m, n - 1));
}

int is_odd(int n);
int is_even(int n) { return n == 0 ? 1 : is_odd(n - 1); }
int is_odd(int n) { return n == 0 ? 0 : is_even(n - 1); }

char cut(int n) { return n; }
trit last(int n) { return n; }

int main(void)
{
    for (int i = 0; i < 3; i++) {
        printf("%d %d %d\n", table[i](12, 5), (*table[i])(3, 4), apply(choose(i - 1), 9, 2));
    }
    printf("%d %d\n", total(0), total(5, 1, 2, 3, 4, 5));
    say("%s %d %c\n", "text", -5, 'x');
    printf("%d %d %d\n", ackermann(2, 3), is_even(10), is_odd(10));
    printf("%d %d\n", cut(9842), last(5));
    printf("%d\n", add(add(1, 2), add(mul(3, 4), sub(5, 6))));
    return total(3, 10, 20, 12);
}
