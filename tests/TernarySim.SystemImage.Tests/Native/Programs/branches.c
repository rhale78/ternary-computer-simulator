#include <stdio.h>
const char *sign(int n)
{
    branch (n) {
        neg:  return "minus";
        zero: return "null";
        pos:  return "plus";
    }
}

int order(int a, int b)
{
    int result = 5;
    branch (a <=> b) {
        neg:
            result = 1;
            result *= 2;
        pos: {
            result = 7;
        }
    }
    return result;
}

int nested(int a, int b)
{
    int n = 0;
    for (int i = 0; i < 5; i++) {
        branch (a - i) {
            neg: branch (b) { neg: n += 1; pos: n += 10; }
            zero: if (b == 2) { break; } n += 100;
            pos: n += 1000;
        }
    }
    return n;
}

int main(void)
{
    printf("%s %s %s\n", sign(-3), sign(0), sign(3));
    printf("%d %d %d\n", order(1, 2), order(2, 2), order(3, 2));
    printf("%d %d %d\n", nested(2, 1), nested(2, -1), nested(2, 2));
    for (int i = -2; i <= 2; i++) {
        int pick = i ?? 10 : 20 : 30;
        printf("%d %d %s\n", pick, (i <=> 1) ?? i : i + 1 : (i * 2), i ? "yes" : "no");
    }
    return 0;
}
