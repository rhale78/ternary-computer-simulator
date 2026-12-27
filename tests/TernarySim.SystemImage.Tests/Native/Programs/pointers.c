#include <stdio.h>
#include <stdlib.h>
int grid[3][4];
char *names[] = { "zero", "one", "two" };

void swap(int *a, int *b)
{
    int t = *a;
    *a = *b;
    *b = t;
}

int sum(int (*rows)[4], int count)
{
    int total = 0;
    for (int r = 0; r < count; r++) {
        for (int c = 0; c < 4; c++) {
            total += rows[r][c];
        }
    }
    return total;
}

int length(char *s)
{
    char *start = s;
    while (*s++) { }
    return s - start - 1;
}

int main(void)
{
    int x = 3, y = 4;
    int *p = &grid[0][0];
    int **pp = &p;
    char **n = names;
    void *v = names;
    swap(&x, &y);
    printf("%d %d\n", x, y);
    for (int i = 0; i < 12; i++) {
        p[i] = i;
    }
    grid[1][2] = 60;
    printf("%d %d %d\n", sum(grid, 3), *(*(grid + 1) + 2), 1[grid[2]]);
    **pp = 7;
    (*pp)++;
    printf("%d %d\n", grid[0][0], (int)(p - grid[0]));
    while (n < names + 3) {
        printf("%s:%d ", *n, length(*n));
        n++;
    }
    puts("");
    printf("%s %c %d\n", ((char **)v)[2], names[1][2], names[0][4]);
    p = malloc(5 * sizeof(int));
    for (int *q = p; q != p + 5; ++q) {
        *q = q - p;
    }
    printf("%d %d %d\n", p[4], &p[4] - &p[1], p + 1 < p + 2);
    free(p);
    printf("%d %d %d\n", (int)sizeof grid, (int)sizeof grid[0], (int)(sizeof names / sizeof *names));
    return p == NULL;
}
