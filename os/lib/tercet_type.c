/* tercet_type.c - printing and comparing pairs, objects, packed records and values that may be nothing. */
#include <tercet.h>
#include <string.h>

int t_show(int value, struct t_type *type)
{
    return (*type->show)(value, type);
}

int t_compare(int a, int b, struct t_type *type)
{
    return (*type->compare)(a, b, type);
}

/* The smaller or larger (sign 1) of two. */
int t_least(int a, int b, struct t_type *type, int sign)
{
    return (*type->compare)(b, a, type) == sign ? b : a;
}

/* a op b where one may be nothing. op counts = <> < <= > >= from 0. The answer is a truth. */
int t_order(int a, int b, struct t_type *type, int op)
{
    int nothing = type->compare == t_compare_maybe_word ? T_NOTHING_WORD : 0;
    int c;
    int yes;
    if (a == nothing || b == nothing) {
        return 0;
    }
    c = (*type->compare)(a, b, type);
    switch (op) {
    case 0: yes = c == 0; break;
    case 1: yes = c != 0; break;
    case 2: yes = c < 0; break;
    case 3: yes = c <= 0; break;
    case 4: yes = c > 0; break;
    default: yes = c >= 0;
    }
    return yes ? 1 : -1;
}

/* --- pairs --- */

int t_tuple(int scan, int count, ...)
{
    int *p = (int *)t_new(t_words(count, 0), scan, 0);
    memcpy(p, &count + 1, 2 * count);
    return (int)p;
}

int t_tuple_words(int scan, int count, const int *from)
{
    int *p = (int *)t_new(t_words(count, 0), scan, 0);
    memcpy(p, from, 2 * count);
    return (int)p;
}

int t_show_tuple(int tuple, struct t_type *type)
{
    int *p = (int *)tuple;
    struct t_type **parts = (struct t_type **)type->a;
    t_putc('(');
    for (int i = 0; parts[i]; i++) {
        if (i) {
            t_puts(", ", 2);
        }
        (*parts[i]->show)(p[i], parts[i]);
    }
    return t_putc(')');
}

int t_compare_tuple(int a, int b, struct t_type *type)
{
    struct t_type **parts = (struct t_type **)type->a;
    for (int i = 0; parts[i]; i++) {
        int c = (*parts[i]->compare)(((int *)a)[i], ((int *)b)[i], parts[i]);
        if (c) {
            return c;
        }
    }
    return 0;
}

/* --- T? --- */

int t_show_nothing(void)
{
    return t_puts("nothing", 7);
}

int t_show_maybe(int value, struct t_type *type)
{
    return value ? (*type->a->show)(value, type->a) : t_show_nothing();
}

int t_show_maybe_word(int value, struct t_type *type)
{
    return value != T_NOTHING_WORD ? (*type->a->show)(value, type->a) : t_show_nothing();
}

int t_show_maybe_box(int value, struct t_type *type)
{
    return value ? (*type->a->show)(*(int *)value, type->a) : t_show_nothing();
}

int t_put_maybe_text(int text)
{
    return text ? t_put(text) : t_show_nothing();
}

/* In a list that is sorted, nothing comes first. */
int t_compare_maybe(int a, int b, struct t_type *type)
{
    return a && b ? (*type->a->compare)(a, b, type->a) : (a != 0) <=> (b != 0);
}

int t_compare_maybe_word(int a, int b, struct t_type *type)
{
    int x = a != T_NOTHING_WORD;
    int y = b != T_NOTHING_WORD;
    return x && y ? (*type->a->compare)(a, b, type->a) : x <=> y;
}

int t_compare_maybe_box(int a, int b, struct t_type *type)
{
    return a && b ? (*type->a->compare)(*(int *)a, *(int *)b, type->a) : (a != 0) <=> (b != 0);
}

/* --- objects and functions --- */

int t_show_object(int object, struct t_type *type)
{
    struct t_class *c;
    if (object == 0) {
        return t_show_nothing();           /* a field that `new` has not set yet */
    }
    c = *(struct t_class **)object;
    if (c->show) {
        return t_put((*c->show)(object));
    }
    t_puts(c->name, strlen(c->name));
    if (c->fields && *c->fields) {
        for (int i = 0; c->fields[i]; i++) {
            t_puts(i ? ", " : "(", i ? 2 : 1);
            (*c->fields[i]->show)(((int *)object)[i + 1], c->fields[i]);
        }
        t_putc(')');
    }
    return 0;
}

int t_clone(int object, int line)
{
    int size = (*(struct t_class **)object)->size;
    int copy = t_new(size, 1, line);
    memcpy((void *)copy, (void *)object, size);
    return copy;
}

/* Without fun <=> two objects are only equal when they are the same one. */
int t_compare_object(int a, int b, struct t_type *type)
{
    struct t_class *c = a ? *(struct t_class **)a : NULL;
    if (a == b || !a || !b) {
        return a <=> b;
    }
    if (c->compare) {
        return (*c->compare)(a, b);
    }
    if (c->fields && *(struct t_class **)b == c) {
        for (int i = 0; c->fields[i]; i++) {
            int order = (*c->fields[i]->compare)(((int *)a)[i + 1], ((int *)b)[i + 1], c->fields[i]);
            if (order) {
                return order;
            }
        }
        return 0;
    }
    return a <=> b;
}

int t_show_fn(int value, struct t_type *type)
{
    return t_puts("fn", 2);
}

/* a: the name, b: how far from the right end and which trits, for every field. */
int t_show_packed(int value, struct t_type *type)
{
    char *name = (char *)type->a;
    int *part = (int *)type->b;
    t_puts(name, strlen(name));
    t_putc('(');
    for (int i = 0; part[i + 1]; i += 2) {
        if (i) {
            t_puts(", ", 2);
        }
        t_put_int((value >> part[i]) @ part[i + 1]);
    }
    return t_putc(')');
}
