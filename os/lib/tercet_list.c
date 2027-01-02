/* tercet_list.c - lists of Tercet. */
#include <tercet.h>
#include <string.h>

int t_last(int end, int by);
int __t_ends(int *from, int *to, int length, int line);

#define LIST(p) ((struct t_list *)(p))

int t_list_new(int count, int scan, int line)
{
    int size = t_words(count, line);
    struct t_list *l = (struct t_list *)t_new(sizeof(struct t_list), 1, line);
    l->count = 0;
    l->room = 0;
    l->at = NULL;
    l->scan = scan;
    if (count) {
        l->at = (int *)t_new(size, scan, line);
        l->room = count;
        l->count = count;
        memset(l->at, 0, size);
    }
    return (int)l;
}

/* With these items, which come as further arguments. */
int t_list_of(int scan, int count, ...)
{
    int list = t_list_new(count, scan, 0);
    memcpy(LIST(list)->at, &count + 1, 2 * count);
    return list;
}

int t_list_words(int scan, int count, const int *from)
{
    int list = t_list_new(count, scan, 0);
    memcpy(LIST(list)->at, from, 2 * count);
    return list;
}

int (*__t_moved)(void);

static void more_room(struct t_list *l, int line)
{
    int room = l->room < 4 ? 4 : 2 * l->room;          /* room is T_MOST_ITEMS at most, so twice of it is a number */
    int *larger;
    if (room > T_MOST_ITEMS && l->room < T_MOST_ITEMS) {
        room = T_MOST_ITEMS;
    }
    larger = (int *)t_new(t_words(room, line), l->scan, line);
    memcpy(larger, l->at, 2 * l->count);
    l->at = larger;
    l->room = room;
    if (__t_moved) {
        (*__t_moved)();
    }
}

int t_add(int list, int value, int line)
{
    struct t_list *l = LIST(list);
    if (l->count == l->room) {
        more_room(l, line);
    }
    l->at[l->count++] = value;
    return 0;
}

int __t_outside(int list, int place, int line)
{
    t_kind = T_PLACE;
    if (LIST(list)->count == 0) {
        t_failn("place %d is outside: the list is empty", place, 0, line);
    }
    return t_failn("place %d is outside of 0..%d", place, LIST(list)->count - 1, line);
}

/* Address of an item. */
int t_place(int list, int place, int line)
{
    struct t_list *l = LIST(list);
    int i = place < 0 ? place + l->count : place;
    if (i < 0 || i >= l->count) {
        __t_outside(list, place, line);
    }
    return (int)&l->at[i];
}

int t_insert(int list, int place, int value, int line)
{
    struct t_list *l = LIST(list);
    int i = place < 0 ? place + l->count : place;
    if (i < 0 || i > l->count) {
        __t_outside(list, place, line);
    }
    if (l->count == l->room) {
        more_room(l, line);
    }
    memmove(&l->at[i + 1], &l->at[i], 2 * (l->count - i));
    l->at[i] = value;
    l->count++;
    return 0;
}

int t_remove(int list, int place, int line)
{
    int *p = (int *)t_place(list, place, line);
    int value = *p;
    LIST(list)->count--;
    memmove(p, p + 1, 2 * (&LIST(list)->at[LIST(list)->count] - p));
    LIST(list)->at[LIST(list)->count] = 0;             /* or the collector would keep what was there */
    return value;
}

int t_clear(int list)
{
    LIST(list)->count = 0;
    LIST(list)->room = 0;
    LIST(list)->at = NULL;                 /* the collector would keep all that was in it */
    if (__t_moved) {
        (*__t_moved)();
    }
    return 0;
}

int t_copy(int list)
{
    return t_list_words(LIST(list)->scan, LIST(list)->count, LIST(list)->at);
}

int t_list_part(int list, int from, int to, int line)
{
    __t_ends(&from, &to, LIST(list)->count, line);
    return t_list_words(LIST(list)->scan, to - from + 1, LIST(list)->at + from);
}

int t_joined_lists(int a, int b, int line)
{
    int list = t_list_new(LIST(a)->count + LIST(b)->count, LIST(a)->scan, line);
    memcpy(LIST(list)->at, LIST(a)->at, 2 * LIST(a)->count);
    memcpy(LIST(list)->at + LIST(a)->count, LIST(b)->at, 2 * LIST(b)->count);
    return list;
}

/* A long list doubles what is there already, so the block mover does most of the work. */
int t_fill(int list, int value)
{
    struct t_list *l = LIST(list);
    int done = 1;
    if (l->count) {
        l->at[0] = value;
        while (done < l->count) {
            int part = done < l->count - done ? done : l->count - done;
            memcpy(l->at + done, l->at, 2 * part);
            done += part;
        }
    }
    return 0;
}

int t_filled(int count, int value, int scan, int line)
{
    int list = t_list_new(count, scan, line);
    t_fill(list, value);
    return list;
}

int t_reverse(int list)
{
    int *a = LIST(list)->at;
    int *b = a + LIST(list)->count - 1;
    while (a < b) {
        int x = *a;
        *a++ = *b;
        *b-- = x;
    }
    return 0;
}

/* from..to has more numbers than a list can hold. to - from can be too large for a word, so it is not worked out before. */
static void not_too_many(int from, int to, int line)
{
    if (from < 0 ? to > from + (T_MOST_ITEMS - 1) : to - (T_MOST_ITEMS - 1) > from) {
        t_failc("a list cannot have so many items", line);
    }
}

int t_range(int from, int to, int line)
{
    int list;
    int count = 0;
    int *p;
    if (from <= to) {
        not_too_many(from, to, line);
        count = to - from + 1;
    }
    list = t_list_new(count, 0, line);
    p = LIST(list)->at;
    while (count--) {
        *p++ = from++;
    }
    return list;
}

/* Place of a value, or -1. */
int t_search(int list, int value, struct t_type *type)
{
    struct t_list *l = LIST(list);
    for (int i = 0; i < l->count; i++) {
        if (l->at[i] == value || (*type->compare)(l->at[i], value, type) == 0) {
            return i;
        }
    }
    return -1;
}

int t_compare_list(int a, int b, struct t_type *type)
{
    int i = 0;
    if (a == b) {
        return 0;
    }
    while (i < LIST(a)->count && i < LIST(b)->count) {
        int c = (*type->a->compare)(LIST(a)->at[i], LIST(b)->at[i], type->a);
        if (c) {
            return c;
        }
        i++;
    }
    return LIST(a)->count <=> LIST(b)->count;
}

int t_show_list(int list, struct t_type *type)
{
    t_putc('[');
    for (int i = 0; i < LIST(list)->count; i++) {
        if (i) {
            t_puts(", ", 2);
        }
        (*type->a->show)(LIST(list)->at[i], type->a);
    }
    return t_putc(']');
}

/* Merges, so that equal keys stay in their order. Sorts places: at[] and keys[] move together. */
static void merge(int *at, int *keys, int *at2, int *keys2, int count, struct t_type *type, int sign)
{
    int half = count / 2;
    int i = 0;
    int j = half;
    int k = 0;
    if (count < 2) {
        return;
    }
    merge(at, keys, at2, keys2, half, type, sign);
    merge(at + half, keys + half, at2, keys2, count - half, type, sign);
    while (i < half || j < count) {
        if (j == count || i < half && (*type->compare)(keys[i], keys[j], type) != sign) {
            at2[k] = at[i];
            keys2[k++] = keys[i++];
        } else {
            at2[k] = at[j];
            keys2[k++] = keys[j++];
        }
    }
    memcpy(at, at2, 2 * count);
    memcpy(keys, keys2, 2 * count);
}

/* Sorts a list by the values in another one. sign 1: the smallest first. */
int t_sort_by(int list, int keys, struct t_type *type, int sign)
{
    int count = LIST(list)->count;
    int room = t_list_new(count, 1, 0);
    int key_room = t_list_new(count, 1, 0);
    merge(LIST(list)->at, LIST(keys)->at, LIST(room)->at, LIST(key_room)->at, count, type, sign);
    return list;
}

int t_sort(int list, struct t_type *type)
{
    return t_sort_by(list, t_copy(list), type, 1);
}

/* The smallest or largest (sign 1). */
int t_most(int list, struct t_type *type, int sign, int line)
{
    struct t_list *l = LIST(list);
    int best;
    if (l->count == 0) {
        t_failc(sign > 0 ? "the list is empty, so it has no largest value" : "the list is empty, so it has no smallest value", line);
    }
    best = l->at[0];
    for (int i = 1; i < l->count; i++) {
        if ((*type->compare)(l->at[i], best, type) == sign) {
            best = l->at[i];
        }
    }
    return best;
}

int t_sum(int list)
{
    int sum = 0;
    int *p = LIST(list)->at;
    for (int left = LIST(list)->count; left > 0; left--) {
        sum += *p++;
    }
    return sum;
}

/* any() is the maximum of truths, all() the minimum. An empty list has no yes, and nothing against all(). */
int t_any(int list)
{
    int result = -1;
    for (int i = 0; i < LIST(list)->count; i++) {
        result |= LIST(list)->at[i];
    }
    return result;
}

int t_all(int list)
{
    int result = 1;
    for (int i = 0; i < LIST(list)->count; i++) {
        result &= LIST(list)->at[i];
    }
    return result;
}

int t_among(int value, int list, struct t_type *type)
{
    return t_search(list, value, type) >= 0;
}

int t_maybe_search(int list, int value, struct t_type *type)
{
    int place = t_search(list, value, type);
    return place < 0 ? 0 : t_box(place);
}

int t_set(int list, int place, int value, int line)
{
    *(int *)t_place(list, place, line) = value;
    return 0;
}

int t_range_by(int from, int to, int by, int line)
{
    int list;
    t_step(by, line);
    if (by > 0 ? from > to : from < to) {
        return t_list_new(0, 0, line);
    }
    if (by == 1) {
        not_too_many(from, to, line);
    } else if (by == -1) {
        not_too_many(to, from, line);
    } else if (to / by - from / by > T_MOST_ITEMS) {   /* each of them is half of a word at most */
        t_failc("a list cannot have so many items", line);
    }
    list = t_list_new(0, 0, line);
    to = t_last(to, by);
    t_add(list, from, line);
    while (by > 0 ? from < to : from > to) {
        from += by;
        t_add(list, from, line);
    }
    return list;
}
