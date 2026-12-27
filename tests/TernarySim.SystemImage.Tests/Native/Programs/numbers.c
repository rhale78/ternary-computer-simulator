#include <stdio.h>
#include <limits.h>
/* Literals and constant expressions of every kind. */
enum big { SMALL = -9841, LARGE = 9841 * 2, SHIFTED = 1 << 10, MASKED = 0t111 @ 5, ORDER = 3 <=> 4 };
int table[SHIFTED / 1000 + 1];
int values[] = { 0, 010, 0x1f, 0XFF, 'a', '\n', '\'', '\0', '\\', '\e', 0t1T1T, 0z1, -0x10, 1 ? 2 : 3, !5, ~7,
    5 > 3, 7 & 5, 7 | 5, 7 ^ 5, 100 / 7, -100 / 7, -100 % 7, 1 && 0, 1 || 0, (char)20000, (trit)5, -1 ?? 7 : 8 : 9,
    sizeof(table), sizeof(char[7]), 193710244 };

int main(void)
{
    for (int i = 0; i < (int)(sizeof values / sizeof values[0]); i++) {
        printf("%d ", values[i]);
    }
    printf("\n%d %d %d %d %d %d\n", SMALL, LARGE, SHIFTED, MASKED, ORDER, (int)sizeof table);
    printf("%d %d %d\n", INT_MAX, CHAR_MAX, INT_MAX + 1 < 0);
    printf("%d\n", 2 + 3 * 4 - 6 / 2 % 4 << 1);
    return 0;
}
