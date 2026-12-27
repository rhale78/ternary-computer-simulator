/* The exchange in one instruction, with every kind of address. */
#include <stdio.h>

int shared = 7;
int row[5] = { 1, 2, 3, 4, 5 };
struct lock { int count; int word; } lock;
char *name = "old";

int take(int *word)
{
    return __swap(word, 1);
}

int next(int n)
{
    return n * 2 + 1;
}

int main(void)
{
    int own = 3;
    int i = 2;
    int *p = row;
    char *last;
    printf("%d %d\n", __swap(&shared, 5), shared);
    printf("%d %d\n", __swap(&own, own + 10), own);
    printf("%d %d\n", __swap(&row[i], next(i)), row[2]);
    printf("%d %d\n", __swap(p + i + 1, __swap(p, -8)), row[3]);
    printf("%d %d %d\n", row[0], row[1], row[4]);
    printf("%d %d %d\n", take(&lock.word), take(&lock.word), lock.word);
    __swap(&lock.word, 0);
    printf("%d %d\n", lock.word, lock.count);
    i = __swap(&own, i) + __swap(&own, 100 * i);
    printf("%d %d\n", i, own);
    p = &own;
    *p = __swap(p, 1) + *p;
    printf("%d\n", own);
    last = __swap(&name, "new");
    printf("%s %s\n", last, name);
    return __swap(&own, 9) - own;
}
