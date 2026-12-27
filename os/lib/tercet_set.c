/* tercet_set.c - sets of Tercet. A set is a map whose keys are their own values, so most of the work is done there. The
   description of its type has no `b`, which tells t_show_map and t_compare_map that it is one. */
#include <tercet.h>

int t_map_new(int kinds);
int t_map_set(int map, int key, int value, int line);

int t_set_add(int set, int value, int line)
{
    return t_map_set(set, value, value, line);
}

int t_set_words(int texts, int count, const int *from)
{
    int set = t_map_new(4 * texts);
    for (int i = 0; i < count; i++) {
        t_map_set(set, from[i], from[i], 0);
    }
    return set;
}

int t_set_of(int texts, int count, ...)
{
    return t_set_words(texts, count, &count + 1);
}

int t_set_from(int list, int texts, int line)
{
    struct t_list *l = (struct t_list *)list;
    int set = t_map_new(4 * texts);
    for (int i = 0; i < l->count; i++) {
        t_map_set(set, l->at[i], l->at[i], line);
    }
    return set;
}

/* those: 1 all of b come in, too; 0 only those of a that b has; -1 only those that it has not */
int t_set_with(int a, int b, int those, int line)
{
    int set = those > 0 ? t_map_copy(a) : t_map_new(4 * ((struct t_map *)a)->texts);
    int from = those > 0 ? b : a;
    for (int i = 0; (i = t_map_next(from, i)) != 0;) {
        int key = t_map_key(from, i);
        if (those > 0 || t_has(key, b) == (those == 0)) {
            t_map_set(set, key, key, line);
        }
    }
    return set;
}

int t_set_and(int a, int b, int line)   { return t_set_with(a, b, 0, line); }
int t_set_or(int a, int b, int line)    { return t_set_with(a, b, 1, line); }
int t_set_minus(int a, int b, int line) { return t_set_with(a, b, -1, line); }
