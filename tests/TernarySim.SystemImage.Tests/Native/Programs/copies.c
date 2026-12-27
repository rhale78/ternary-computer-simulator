#include <stdio.h>
/* Structs of many sizes, inside of others, through pointers, and in loops. */
struct s1 { char a; };
struct s3 { int a; char b; };
struct s12 { int a[6]; };
struct s13 { int a[6]; char z; };
struct s40 { struct s13 in[3]; char end; };
struct s40 big, *at = &big;

struct s13 make[4];

int main(void)
{
    struct s1 a = { 7 }, b;
    struct s3 c = { 100000, 5 }, d, e[2];
    struct s12 f = { { 1, 2, 3, 4, 5, 6 } }, g;
    struct s13 h = { { 9, 8, 7 } }, i;
    struct s40 local;
    b = a; d = c; e[1] = d; e[0] = e[1]; g = f; i = h;
    h.z = 50;
    big.in[2] = h;
    big.end = 77;
    big.in[1] = i;
    at->in[0] = big.in[2];
    local = *at;
    for (int k = 0; k < 4; k++) {
        struct s13 round = { { 0 } };
        round.a[k] = k + 1;
        round.z = k;
        make[k] = round;
    }
    printf("%d %d %d %d %d %d %d\n", b.a, d.a, d.b, e[0].a, e[0].b, g.a[5], i.a[0]);
    printf("%d %d %d %d\n", local.in[0].z, local.in[2].a[1], local.in[1].z, local.end);
    for (int k = 0; k < 4; k++) {
        printf("%d%d%d%d%d ", make[k].a[0], make[k].a[1], make[k].a[2], make[k].a[3], make[k].z);
    }
    puts("");
    *(&make[0] + 1) = make[3];
    printf("%d %d\n", make[1].a[3], (make[2] = make[1]).z);
    return 0;
}
