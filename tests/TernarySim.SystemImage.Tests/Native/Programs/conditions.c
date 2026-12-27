#include <stdio.h>
int count;
int yes(int n) { count += n; return 1; }
int no(int n) { count += n * 1000; return 0; }

int main(void)
{
    int a = 5, b = -5, *p = NULL;
    char c = 0;
    if (yes(1) && no(1) && yes(2)) puts("?");
    if (no(2) || yes(3) || yes(4)) printf("%d\n", count);
    if (!(yes(1) && !no(1))) puts("?"); else printf("%d\n", count);
    if (p == NULL || *p == 0) puts("null");
    if (!p && !c && a) puts("not");
    printf("%d%d%d%d%d%d\n", a > b, a < b, a >= 5, a <= 4, a == 5, a != 5);
    printf("%d%d%d%d\n", !a, !c, !!a, !(a > b));
    printf("%d %d\n", (a > 0) + (b > 0) * 2 + (c == 0) * 4, (a > 3 && b < 3) + (a > 30 || c));
    for (int i = -2; i < 3; i++) {
        printf("%d ", i < 0 ? -1 : i > 0 ? 1 : 0);
    }
    while (a-- && b++) { count++; }
    printf("\n%d %d %d\n", a, b, count);
    if (a, b) puts("comma");
    if ((c = a + 1) == 0) puts("assigned");
    printf("%d\n", 3 < a);
    return 1 < 2 && 2 < 3 ? 4 : 5;
}
