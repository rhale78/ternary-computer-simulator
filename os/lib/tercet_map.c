/* tercet_map.c - maps of Tercet. The entries stand in the order in which they came; an index of hashes finds them. */
#include <tercet.h>
#include <string.h>

#define MAP(p) ((struct t_map *)(p))
#define MOST_ENTRIES 118098                /* two thirds of 3^11 places; the next size is more than T_MOST */

static int hash_of(struct t_map *m, int key)
{
    struct t_text *t;
    int hash;
    if (!m->texts) {
        return key;
    }
    t = (struct t_text *)key;
    hash = t->length;
    for (int i = 0; i < t->length; i++) {
        hash += (hash << 3) + t->at[i];
    }
    return hash;
}

/* Place in the index where the key is, or where it belongs. */
static int *look(struct t_map *m, int key, int hash)
{
    int half = m->mask;
    int i = hash @ half;                   /* -half to half: the lowest trits */
    for (;;) {
        int *place = &m->index[i + half];
        struct t_entry *e = &m->at[*place - 1];
        if (*place == 0 || e->used && e->hash == hash && (e->key == key || m->texts && t_same_text(e->key, key))) {
            return place;
        }
        i = i == half ? -half : i + 1;
    }
}

/* New blocks with three times the room, or as much as is needed; entries that were taken away are left out. */
static void rebuild(struct t_map *m, int count, int line)
{
    struct t_entry *old = m->at;
    struct t_entry *at;
    int *index;
    int used = m->used;
    int half = 4;                          /* 9 places */
    if (count > MOST_ENTRIES) {
        if (m->count >= MOST_ENTRIES) {
            t_failn("a map cannot have more than %d entries", MOST_ENTRIES, 0, line);
        }
        count = MOST_ENTRIES;
    }
    while (count * 3 > (2 * half + 1) * 2) {
        half = 3 * half + 1;
    }
    /* Both blocks before anything changes: there may be no memory, and the program may go on with the map as it was. */
    at = (struct t_entry *)t_new((2 * half + 1) * 2 / 3 * sizeof(struct t_entry), 1, line);
    index = (int *)t_new(2 * (2 * half + 1), 0, line);
    memset(index, 0, 2 * (2 * half + 1));
    m->room = (2 * half + 1) * 2 / 3;
    m->at = at;
    m->index = index;
    m->mask = half;
    m->used = 0;
    for (int i = 0; i < used; i++) {
        if (old[i].used) {
            *look(m, old[i].key, old[i].hash) = m->used + 1;
            m->at[m->used++] = old[i];
        }
    }
}

int t_map_new(int kinds)
{
    struct t_map *m = (struct t_map *)t_new(sizeof(struct t_map), 1, 0);
    memset(m, 0, sizeof(struct t_map));
    m->texts = __trit(kinds, 0);           /* 1 for keys that are texts, and 3 for values that are addresses */
    m->scan = __trit(kinds, 1);
    return (int)m;
}

int t_map_set(int map, int key, int value, int line)
{
    struct t_map *m = MAP(map);
    int hash = hash_of(m, key);
    int *place;
    struct t_entry *e;
    if (m->index) {
        place = look(m, key, hash);
        if (*place) {
            m->at[*place - 1].value = value;
            return 0;
        }
    }
    if (m->used == m->room) {
        rebuild(m, m->count + m->count / 2 + 4, line);
        place = look(m, key, hash);
    }
    e = &m->at[m->used++];
    e->key = key;
    e->value = value;
    e->hash = hash;
    e->used = 1;
    m->count++;
    *place = m->used;
    return 0;
}

static struct t_entry *entry_of(int map, int key)
{
    struct t_map *m = MAP(map);
    int *place;
    if (m->count == 0) {
        return NULL;
    }
    place = look(m, key, hash_of(m, key));
    return *place ? &m->at[*place - 1] : NULL;
}

int t_has(int key, int map)
{
    return entry_of(map, key) != NULL;
}

int t_map_at(int map, int key, int line)
{
    struct t_entry *e = entry_of(map, key);
    if (e == NULL) {
        int mark = t_open(line);
        if (MAP(map)->texts) {
            t_put_quoted(key);
        } else {
            t_put_int(key);
        }
        t_puts(" is not in this map", 19);
        t_kind = T_PLACE;
        t_fail(t_close(mark), line);
    }
    return e->value;
}

/* The value or `nothing`; boxed: the value fills its word, so a T? needs a box. */
int t_map_maybe(int map, int key, int nothing, int boxed)
{
    struct t_entry *e = entry_of(map, key);
    return e == NULL ? nothing : boxed ? t_box(e->value) : e->value;
}

int t_map_remove(int map, int key, int line)
{
    struct t_entry *e = entry_of(map, key);
    if (e) {
        e->used = 0;
        MAP(map)->count--;
        if (MAP(map)->count == 0) {
            t_map_clear(map);
        }
    }
    return 0;
}

int t_map_clear(int map)
{
    struct t_map *m = MAP(map);
    m->count = 0;
    m->used = 0;
    m->room = 0;
    m->at = NULL;
    m->index = NULL;
    return 0;
}

/* Number of the next entry behind i, from 1, or 0. */
int t_map_next(int map, int i)
{
    struct t_map *m = MAP(map);
    while (i < m->used) {
        if (m->at[i++].used) {
            return i;
        }
    }
    return 0;
}

int t_map_key(int map, int i)
{
    return MAP(map)->at[i - 1].key;
}

int t_map_value(int map, int i)
{
    return MAP(map)->at[i - 1].value;
}

/* Keys and values in turn. */
int t_map_words(int kinds, int count, const int *from)
{
    int map = t_map_new(kinds);
    for (int i = 0; i < count; i += 2) {
        t_map_set(map, from[i], from[i + 1], 0);
    }
    return map;
}

int t_map_of(int kinds, int count, ...)
{
    return t_map_words(kinds, count, &count + 1);
}

int t_map_copy(int map)
{
    int copy = t_map_new(MAP(map)->texts + 3 * MAP(map)->scan);
    for (int i = 0; (i = t_map_next(map, i)) != 0;) {
        t_map_set(copy, t_map_key(map, i), t_map_value(map, i), 0);
    }
    return copy;
}

int t_keys(int map)
{
    int list = t_list_new(0, MAP(map)->texts, 0);
    for (int i = 0; (i = t_map_next(map, i)) != 0;) {
        t_add(list, t_map_key(map, i), 0);
    }
    return list;
}

int t_values(int map)
{
    int list = t_list_new(0, MAP(map)->scan, 0);
    for (int i = 0; (i = t_map_next(map, i)) != 0;) {
        t_add(list, t_map_value(map, i), 0);
    }
    return list;
}

int t_show_map(int map, struct t_type *type)
{
    int first = 1;
    t_putc('{');
    for (int i = 0; (i = t_map_next(map, i)) != 0;) {
        if (!first) {
            t_puts(", ", 2);
        }
        first = 0;
        (*type->a->show)(t_map_key(map, i), type->a);
        if (type->b) {                     /* or it is a set */
            t_puts(": ", 2);
            (*type->b->show)(t_map_value(map, i), type->b);
        }
    }
    return t_putc('}');
}

/* 0 when both have the same keys with the same values. Maps have no order, so everything else is 1. */
int t_compare_map(int a, int b, struct t_type *type)
{
    if (a == b) {
        return 0;
    }
    if (MAP(a)->count != MAP(b)->count) {
        return 1;
    }
    for (int i = 0; (i = t_map_next(a, i)) != 0;) {
        struct t_entry *e = entry_of(b, t_map_key(a, i));
        if (e == NULL || type->b && (*type->b->compare)(t_map_value(a, i), e->value, type->b) != 0) {
            return 1;
        }
    }
    return 0;
}
