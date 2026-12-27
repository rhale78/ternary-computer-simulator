#include <stdio.h>
int numbers[5] = { 1, 2 };
int guessed[] = { 9, 8, 7, };
char word[] = "hello";
char padded[8] = "ab";
char list[] = { 'x', 'y', 0 };
int matrix[2][3] = { { 1, 2, 3 }, { 4 } };
int flat[2][3] = { 1, 2, 3, 4 };
char *texts[3] = { "a", "b" };
int *into = &numbers[1];
char *middle = word + 2;
int computed = 3 * 4 + (1 << 3) - sizeof(int);
struct { char c; int n; char *s; } mixed[] = { { 1, 2, "three" }, { 4 }, 5, 6, "seven" };

int main(void)
{
    int local[7] = { 5, 6, 7 };
    int many[12] = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
    char text[] = "local text";
    char tiny[3] = "x";
    int fromcall[2] = { printf("") + 3, local[2] };
    static int kept = 5;
    static char *where = word + 1;
    for (int i = 0; i < 5; i++) { printf("%d ", numbers[i]); }
    for (int i = 0; i < 3; i++) { printf("%d ", guessed[i]); }
    printf("%s %s %d %s\n", word, padded, padded[7], list);
    for (int i = 0; i < 6; i++) { printf("%d %d ", matrix[i / 3][i % 3], flat[i / 3][i % 3]); }
    printf("%s%s%d %d %s %d\n", texts[0], texts[1], texts[2] == NULL, *into, middle, computed);
    for (int i = 0; i < 3; i++) { printf("%d %d %s\n", mixed[i].c, mixed[i].n, mixed[i].s ? mixed[i].s : "-"); }
    for (int i = 0; i < 7; i++) { printf("%d ", local[i]); }
    for (int i = 0; i < 12; i++) { printf("%d ", many[i]); }
    printf("%s %s %d %d %d %d %s\n", text, tiny, tiny[2], fromcall[0], fromcall[1], kept++, where);
    return (int)(sizeof word + sizeof guessed);
}
