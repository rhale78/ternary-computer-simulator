#include <stdio.h>
typedef int row[3];
typedef struct { row cells; } board;
int (*(*finder(int n))[2])(int);
int twice(int n) { return 2 * n; }
int square(int n) { return n * n; }
int (*pair[2])(int) = { twice, square };
int (*(*finder(int n))[2])(int) { return n ? &pair : NULL; }
char *(*texts)[2];
char *two[2] = { "left", "right" };
int cube[2][3][4];
const char *const fixed = "fixed";
volatile int port;

int count(int (*f)(int), int values[], int n)
{
    int sum = 0;
    for (int i = 0; i < n; i++) sum += f(values[i]);
    return sum;
}

int main(void)
{
    board b = { { 1, 2, 3 } }, *q = &b;
    row r = { 4, 5, 6 };
    int (*rows)[3] = &r;
    int (*planes)[3][4] = cube;
    texts = &two;
    printf("%d %d\n", (*finder(1))[0](21), (**finder(1))(4));
    printf("%s %s %s\n", (*texts)[0], (*texts)[1], fixed);
    printf("%d %d %d\n", (*rows)[2], q->cells[1], (int)sizeof(board));
    planes[1][2][3] = 9;
    printf("%d %d\n", cube[1][2][3], (int)(&cube[1][0][0] - &cube[0][0][0]));
    printf("%d\n", count(square, r, 3) + count(pair[0], q->cells, 3));
    port = 3; port++; port += port;
    printf("%d\n", port);
    return 0;
}
