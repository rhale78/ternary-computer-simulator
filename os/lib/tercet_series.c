/* tercet_series.c - what functions with yield need, see struct way in os/bin/tercet/work.c. */
#include <tercet.h>
#include <string.h>

/* How the struct begins that holds the variables of such a function. */
struct t_series {
    int (*run)(struct t_series *s);        /* up to the next value: 1, or 0 when there is none any more */
    int value;
    int state;                             /* 0 before the start, -1 while it runs and at the end, else where it rests */
    int over;                              /* it shall leave its blocks and end */
};

int t_series(int size, int (*run)(struct t_series *s), int line)
{
    struct t_series *s = (struct t_series *)t_new(size, 1, line);
    memset(s, 0, size);
    s->run = run;
    return (int)s;
}

/* The loop is left. When the series rests at a yield, its blocks come to their end now. */
int t_over(int series)
{
    struct t_series *s = (struct t_series *)series;
    if (s->state > 0) {
        s->over = 1;
        (*s->run)(s);
    }
    return 0;
}

/* Like t_try(), for a `try` that was left with a yield and is entered again: the watches in it know it by its serial. */
int t_try_back(int block)
{
    struct t_try *t = (struct t_try *)block;
    int kind = t->kind;
    int serial = t->serial;
    t_try(block);
    t->kind = kind;
    t->serial = serial;
    return (int)t->back;
}
