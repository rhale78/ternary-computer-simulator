/* tercet_told.c - on read(x), on write(x) and on data, when a pointer shows to x.

   An assignment to x is seen by the compiler. One through a pointer is not: only the program knows where the pointer shows to.
   So the compiler writes a table of all variables and fields that are watched and that have a pointer to them, and such an
   assignment looks there for its address. What a function in C does is found by comparing them before and behind the call. */
#include <tercet.h>
#include <stddef.h>

enum { TOLD_END, TOLD_VARIABLE, TOLD_BOX, TOLD_FIELD, TOLD_IN_OBJECT, TOLD_NAMED };

struct t_told {
    struct t_site *site;
    int what;
    int where;                         /* the address of a variable of the program, or the place of the field in its object */
    int name;
    struct t_type *type;
    int *class;                        /* that has the field: another one can have something else at this place */
};
static struct t_told *table;

int t_ready(int count);
int t_read(int site, int line, int value, int object);
int t_wrote(int site, int line, int value, int object, int known, int old);
int t_data(int site, int line, int value, int what, int name, int member, int old, int new, int type);
int t_read_field(int site, int line, int object, int member, int value, int type);

/* The variable or object that a watch of read or write means: what its function gives. 0: it is not there yet. */
static int meant(struct t_told *t, struct t_watch *w)
{
    return t->what == TOLD_VARIABLE ? 0 : __t_look(w->test, 0);
}

static int address_of(struct t_told *t, int meant)
{
    return t->what == TOLD_VARIABLE ? t->where : meant ? meant + (t->what == TOLD_FIELD ? t->where : 0) : 0;
}

/* object and offset: when the pointer shows to a field */
static void tell(int address, int object, int offset, int old, int new, int line, int write)
{
    for (struct t_told *t = table; t->site; t++) {
        struct t_site *s = t->site;
        if (s->first == 0) {
            continue;
        }
        if (t->what == TOLD_IN_OBJECT) {
            if (object == 0 || offset != t->where || t_is(object, t->class) <= 0) {
                continue;
            }
            if (write && (s->kinds == 0 || T_HAS(s, T_WRITE))) {
                t_data((int)s, line, object, 1, 0, t->name, old, new, (int)t->type);
            } else if (!write && T_HAS(s, T_READ)) {
                t_read_field((int)s, line, object, t->name, new, (int)t->type);
            }
            continue;
        }
        if (t->what == TOLD_NAMED) {
            if (write && address == t->where) {
                t_data((int)s, line, new, 0, t->name, 0, old, new, (int)t->type);
            }
            continue;
        }
        if (!(write ? T_HAS(s, T_WRITE) : T_HAS(s, T_READ))) {
            continue;
        }
        for (int w = -s->first; w; w = -((struct t_watch *)w)->next) {
            struct t_watch *watch = (struct t_watch *)w;
            int of = watch->alive && !watch->paused ? meant(t, watch) : 0;
            if (watch->alive && !watch->paused && address_of(t, of) == address) {
                if (write) {
                    t_wrote((int)s, line, new, of, 1, old);
                } else {
                    t_read((int)s, line, new, of);
                }
                break;                     /* the others that mean the same get this event, too */
            }
        }
    }
}

int t_follow_told(int p, int i, int line)
{
    int offset;
    int value = t_follow(p, i, line);
    int object = __t_shows_object(p, &offset);
    tell(__t_shown(p, i, line), object, offset, 0, value, line, 0);
    return value;
}

int t_put_at_told(int p, int i, int value, int line)
{
    int offset;
    int old = t_follow(p, i, line);
    int object = __t_shows_object(p, &offset);
    t_ready(4);                            /* first: there may be no memory */
    t_put_at(p, i, value, line);
    tell(__t_shown(p, i, line), object, offset, old, value, line, 1);
    return value;
}

int t_put_value_told(int p, int value, int line)
{
    return t_put_at_told(p, 0, value, line);
}

/* --- functions in C --- */

/* A pointer that C has got: what it shows to can be the field of an object that `on data` watches. */
struct t_given {
    struct t_given *next;
    int pointer;
    int value;
};

/* What the watched places hold: pairs of address and value. */
struct t_seen {
    struct t_seen *before;                 /* of the call around this one */
    int line;
    int count;
    int *at;
    struct t_given *given;
};
static struct t_seen *seen;

/* Goes through all watched places. to: writes them there. from: what is another one than there is told. -> how many */
static int places(int *to, struct t_seen *from, int line)
{
    int count = 0;
    for (struct t_told *t = table; t->site; t++) {
        struct t_site *s = t->site;
        if (t->what == TOLD_IN_OBJECT || t->what != TOLD_NAMED && !T_HAS(s, T_WRITE)) {
            continue;
        }
        for (int w = -s->first; w; w = t->what == TOLD_BOX || t->what == TOLD_FIELD ? -((struct t_watch *)w)->next : 0) {
            struct t_watch *watch = (struct t_watch *)w;
            int of = t->what == TOLD_NAMED ? 0 : watch->alive ? meant(t, watch) : 0;
            int address = t->what == TOLD_NAMED ? t->where : address_of(t, of);
            if (address == 0) {
                continue;
            }
            if (from) {
                int i = 0;
                int value = *(int *)address;
                while (i < from->count && from->at[2 * i] != address) {
                    i++;
                }
                if (i < from->count && from->at[2 * i + 1] != value) {
                    if (t->what == TOLD_NAMED) {
                        t_data((int)s, line, value, 0, t->name, 0, from->at[2 * i + 1], value, (int)t->type);
                    } else {
                        t_wrote((int)s, line, value, of, 1, from->at[2 * i + 1]);
                    }
                }
            }
            if (to) {
                to[2 * count] = address;
                to[2 * count + 1] = *(int *)address;
            }
            count++;
        }
    }
    return count;
}

static void remember(struct t_seen *s)
{
    int count = places(NULL, NULL, 0);
    if (count != s->count || s->at == NULL) {
        s->count = 0;
        s->at = (int *)t_new(4 * count + 2, 1, s->line);
        s->count = count;
    }
    places(s->at, NULL, 0);
    for (struct t_given *g = s->given; g; g = g->next) {
        g->value = t_follow(g->pointer, 0, 0);
    }
}

/* C has the word up to now, or (tells 0) gets it back from a function that it has called. */
static int did(int tells)
{
    if (seen) {
        if (tells) {
            places(NULL, seen, seen->line);
            for (struct t_given *g = seen->given; g; g = g->next) {
                int value = t_follow(g->pointer, 0, 0);
                if (value != g->value) {
                    int offset;
                    int object = __t_shows_object(g->pointer, &offset);
                    tell(0, object, offset, g->value, value, seen->line, 1);
                }
            }
        }
        remember(seen);
    }
    return (int)seen;
}

static int gives(int pointer)
{
    int offset;
    if (seen && __t_shows_object(pointer, &offset)) {
        struct t_given *g = (struct t_given *)t_new(sizeof(struct t_given), 1, 0);
        g->next = seen->given;
        g->pointer = pointer;
        g->value = t_follow(pointer, 0, 0);
        seen->given = g;
    }
    return 0;
}

int t_c_begins(int line)
{
    struct t_seen *s = (struct t_seen *)t_new(sizeof(struct t_seen), 1, line);
    s->before = seen;
    s->line = line;
    s->count = 0;
    s->at = NULL;
    s->given = NULL;
    seen = s;
    remember(s);
    return (int)s;
}

int t_c_ends(int s)
{
    seen = (struct t_seen *)s;             /* a failure may have left some behind */
    did(1);
    seen = seen->before;
    return 0;
}

/* The function that C has called is over. */
static int back(int s)
{
    seen = (struct t_seen *)s;
    return did(0);
}

int t_places(int all)
{
    table = (struct t_told *)all;
    t_root((int *)&seen);
    __t_c_did = did;
    __t_c_back = back;
    __t_c_gives = gives;
    return 0;
}
