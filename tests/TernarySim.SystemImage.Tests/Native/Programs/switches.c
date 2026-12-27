#include <stdio.h>
int dense(int n)
{
    switch (n) {
    case 0: return 10;
    case 1: return 11;
    case 2:
    case 3: return 12;
    case 4: n = 40;
    case 5: return n;
    case -1: return -10;
    case 7: break;
    default: return 99;
    }
    return 77;
}

int sparse(int n)
{
    int r = 0;
    switch (n) {
    case -5000: r = 1; break;
    case 1000000: r = 2; break;
    case 17: r = 3; break;
    case 40: r = 4; break;
    case 41: r = 5; break;
    case 9999: r = 6; break;
    case 100: r = 7; break;
    case 200: r = 8;
    case 300: r += 9; break;
    }
    return r;
}

int inside(int n)
{
    int count = 0;
    for (int i = 0; i < n; i++) {
        switch (i % 3) {
        case 0: continue;
        case 1: count += 1; break;
        default: count += 10;
        }
        count += 100;
    }
    return count;
}

int main(void)
{
    static const int values[] = { -5000, 1000000, 17, 40, 41, 9999, 100, 200, 300, 0, -1, 42 };
    for (int i = -3; i < 10; i++) {
        printf("%d ", dense(i));
    }
    puts("");
    for (int i = 0; i < 12; i++) {
        printf("%d ", sparse(values[i]));
    }
    puts("");
    printf("%d\n", inside(10));
    switch ('x') { case 'x': puts("letter"); }
    return 0;
}
