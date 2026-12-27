#include <stdio.h>
#include <string.h>
struct point { int x; int y; };
struct shape {
    char name[8];
    struct point corners[3];
    union { int all; struct { char low; char high; } half; } u;
    trit side;
    struct shape *next;
};
struct small { char a; };
typedef struct list { struct list *next; int value; } list;

struct shape shapes[] = {
    { "tri", { { 1, 2 }, { 3, 4 }, { 5, 6 } }, { 19684 }, -1, NULL },
    { "line", { 7, 8, 9 }, { 5 }, 1, &shapes[0] },
};

static void print(const struct shape *s)
{
    printf("%s", s->name);
    for (int i = 0; i < 3; i++) {
        printf(" (%d,%d)", s->corners[i].x, s->corners[i].y);
    }
    printf(" %d %d %d %d\n", s->u.half.low, s->u.half.high, s->side, s->next ? (int)(s->next - shapes) : -1);
}

int main(void)
{
    struct shape copy = shapes[0];
    struct shape other;
    struct small s1 = { 4 }, s2;
    struct point p = { 10, 20 }, q, *r = &p;
    list a = { NULL, 1 }, b = { &a, 2 }, c = { &b, 3 };
    int sum = 0;
    print(&shapes[0]);
    print(&shapes[1]);
    copy.corners[1].y = 40;
    strcpy(copy.name, "copy");
    other = copy;
    other.u.half.high = 3;
    print(&other);
    q = *r;
    r->x += q.y;
    (*r).y--;
    printf("%d %d %d %d\n", p.x, p.y, q.x, q.y);
    s2 = s1;
    printf("%d %d %d\n", s2.a, (int)sizeof(struct shape), (int)sizeof s1);
    for (list *l = &c; l; l = l->next) {
        sum = sum * 10 + l->value;
    }
    printf("%d\n", sum);
    q = (sum > 3) ? p : q;
    printf("%d\n", (p = q).x + (q.x > 0 ? p : q).y);
    return 0;
}
