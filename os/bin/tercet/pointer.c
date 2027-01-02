/* pointer.c - pointer to T, and @x that makes one.

   A pointer is a block of the collector (os/lib/tercet_pointer.c). It holds the thing it shows into and a place in it: a list, or
   the address of a variable, a field or a buffer. So what it shows to stays as long as the pointer, a list may grow, and every
   step out of the thing is noticed.

   A local variable with a pointer to it lives in a block of its own, as one that a function value shares. */
#include "tct.h"

/* All to which a pointer can show, for the watches. */
struct pointed {
    struct pointed *next;
    struct sym *sym;                   /* a variable or a field, or NULL: */
    struct type *list;                 /* the items of all lists of this type */
};
static struct pointed *all_pointed;

static void note_pointed(struct sym *s, struct type *list, int at)
{
    struct pointed *p;
    if (s) {
        s->pointed = at;
    }
    for (p = all_pointed; p; p = p->next) {
        if (s ? p->sym == s : p->list == list) {
            return;
        }
    }
    p = get(sizeof(struct pointed));
    p->sym = s;
    p->list = list;
    p->next = all_pointed;
    all_pointed = p;
}

int can_learn(struct sym *s)
{
    return s->constant || !s->name->pointed;
}

const char *why_nothing(struct node *n)
{
    static char text[160];
    if (n->kind != N_NAME || n->sym == NULL || n->sym->kind != S_VAR || can_learn(n->sym) || n->name->length > 30) {
        return NULL;
    }
    sprintf(text, ": a pointer shows to %s, so it can become nothing at any time; write let y = %s and ask y", n->name->text, n->name->text);
    return text;
}

struct type *check_address(struct node *n)
{
    struct type *t = check(&n->a, NULL);
    struct node *a = n->a;
    struct sym *s = a->sym;
    struct type *of;
    n->effect = 1;
    if (t->kind == T_ERROR) {
        return t;
    }
    if (a->kind == N_NAME && s && s->kind == S_VAR) {
        if (s->constant) {
            struct sym *first = origin(s);
            if (first->tree && first->tree->kind != N_PARAM) {
                error(n->at, "%n was made with 'let' in line %d and does not change; a pointer could change it, so it needs a 'var'", a->name, LINE_OF(first->at));
            } else if (first->tree) {
                error(n->at, "%n is an argument and does not change; make a variable from it: var y = %n", a->name, a->name);
            } else {
                error(n->at, "%n belongs to the function, loop or pattern in line %d and does not change; make a variable from it: var y = %n", a->name, LINE_OF(first->at), a->name);
            }
            return &t_error;
        }
        note_pointed(origin(s), NULL, n->at);
        for (struct sym *x = s; x; x = x->from) {
            x->boxed |= x->fun != NULL;
            x->now = x->type;
        }
        return pointer_to(s->type);
    }
    if (a->kind == N_MEMBER || a->kind == N_INDEX) {
        of = real_type(a->a->type);
        if (of->kind == T_POINTER && (a->kind == N_MEMBER ? strcmp(a->name->text, "value") == 0 : a->b->kind != N_RANGE)) {
            return of;
        }
        if (a->kind == N_MEMBER && of->kind == T_STRUCT && s && !s->constant && can_point_to(s)) {
            note_pointed(s, NULL, n->at);
            return pointer_to(field_type(s));
        }
        if (a->kind == N_MEMBER && of->kind == T_STRUCT) {
            error(n->at, "there is no pointer to %n: a text or pointer in a struct is an address of C, and a part of it is a value of its own", a->name);
            return &t_error;
        }
        if (a->kind == N_MEMBER && of->kind == T_OBJECT && s && s->kind == S_FIELD) {
            if (s->constant) {
                error(n->at, "%n was made with 'let' and gets its value only in 'new'; a pointer could change it, so it needs a 'var'", a->name);
                return &t_error;
            }
            note_pointed(s, NULL, n->at);
            return pointer_to(field_type(s));
        }
        if (a->kind == N_INDEX && of->kind == T_LIST && a->b->kind != N_RANGE) {
            note_pointed(NULL, of, n->at);
            return pointer_to(of->a);
        }
        if (of->kind == T_TEXT) {
            error(n->at, "a text cannot be changed, so no pointer goes into it");
            return &t_error;
        }
        if (of->kind == T_MAP) {
            error(n->at, "a pointer goes to a variable, a field or an item of a list; the values of a map move when it grows");
            return &t_error;
        }
    }
    error(n->at, "a pointer goes to a variable, a field or an item of a list");
    return &t_error;
}

struct type *check_pointer_part(struct node *n, struct type *t)
{
    const char *name = n->name->text;
    if (strcmp(name, "value") == 0) {
        note_risky();
        return real_type(t->a);
    }
    if (strcmp(name, "count") == 0 || strcmp(name, "address") == 0) {
        return &t_int;
    }
    if (real_type(t->a)->kind == T_OBJECT) {
        error(n->at, "%t has no %n; what it shows to is .value: p.value.%n", t, n->name, n->name);
    } else {
        error(n->at, "%t has no %n; there are .value, .count and .address", t, n->name);
    }
    return &t_error;
}

struct type *check_pointer_step(struct node *n, struct type *a, struct type *b)
{
    const char *sign = token_name(n->op);
    if (a->kind == T_POINTER && b->kind == T_POINTER) {
        if (n->op == K_MINUS && same(a, b)) {
            return &t_int;
        }
        error(n->at, n->op == K_MINUS ? "only two pointers to the same type are subtracted" : "a pointer and a pointer are only compared or subtracted");
        return &t_error;
    }
    if (a->kind == T_POINTER && is_whole(b) && (n->op == K_PLUS || n->op == K_MINUS)) {
        return a;
    }
    if (a->kind == T_MAYBE || b->kind == T_MAYBE) {
        error(n->at, "'%s' cannot work with %t: it may be nothing; ask 'is nothing' first, or write ?? and another value", sign, a->kind == T_MAYBE ? a : b);
    } else {
        error(n->at, "'%s' does not work with %t%s", sign, a->kind == T_POINTER ? a : b,
              a->kind == T_POINTER ? "; a pointer has + and - with an int" : " on its right; write the pointer first: p + 1");
    }
    return &t_error;
}

/* --- as C --- */

void put_address(struct node *n)
{
    struct node *a = n->a;
    if (a->kind == N_NAME) {
        out(a->sym->boxed ? "%r(%n, 1, 2)" : "%r((int)&%n, 1, 2)", "t_shows", a->sym);
        return;
    }
    if (real_type(a->a->type)->kind == T_POINTER) {
        if (a->kind == N_MEMBER) {
            put_value(a->a);
        } else {
            struct node *both[2];
            both[0] = a->a;
            both[1] = a->b;
            put_hoisted("t_shows_on", both, 2, n->at);
        }
        return;
    }
    if (a->kind == N_MEMBER && a->a->type->kind == T_STRUCT) {
        put_struct_place(a);
        return;
    }
    if (a->kind == N_MEMBER) {
        want_class(a->a->type->class);
        out("%r(%v, (int)&((struct c_%c *)0)->%c_)", "t_shows_field", a->a, a->a->type->class->name, a->sym->name);
        return;
    }
    {
        struct node *both[2];
        both[0] = a->a;
        both[1] = a->b;
        put_hoisted("t_shows_item", both, 2, n->at);
    }
}

void put_pointer_part(struct node *n)
{
    switch (n->name->text[0]) {
    case 'v': out("%r(%v, 0, %d)", told_by(n->a->type, 0) ? "t_follow_told" : "t_follow", n->a, n->at); return;
    case 'c': out("%r(%v)", "t_shows_count", n->a); return;
    }
    out("%r(%v)", "t_shows_address", n->a);
}

void put_pointer_step(struct node *n)
{
    struct node *both[2];
    both[0] = n->a;
    both[1] = n->b;
    put_hoisted(real_type(n->b->type)->kind == T_POINTER ? "t_shows_between" : n->op == K_PLUS ? "t_shows_on" : "t_shows_back", both, 2, n->at);
}

/* --- for the watches --- */

static struct sites **sites_at(struct pointed *p)
{
    return p->sym ? &p->sym->sites : place_of_sites(p->list);
}

/* Nobody knows here which of the variables, fields and lists a pointer shows to. So all of one type count as one: who watches one
   of them, or something behind a pointer, looks whenever one of them gets a value. */
void join_pointed(void)
{
    struct sites **all;
    for (struct pointed *p = all_pointed; p; p = p->next) {
        all = place_of_sites(pointer_to(p->sym ? p->sym->type : p->list->a));
        *all = with_sites(*all, *sites_at(p));
    }
    for (struct pointed *p = all_pointed; p; p = p->next) {
        all = place_of_sites(pointer_to(p->sym ? p->sym->type : p->list->a));
        *sites_at(p) = with_sites(*sites_at(p), *all);
    }
}

/* --- on read(x), on write(x) and on data when a pointer to x is there: the statement does not know whether it is x. The program
   finds out, with a table of all that it could be. --- */

/* Is p something whose reads or writes this watch wants to know? */
static int asks_for(struct site *s, struct pointed *p, int write)
{
    if (s->dead || s->node->kind != N_ON || p->sym == NULL) {
        return 0;
    }
    if (s->node->op == W_ACCESS) {
        return s->target == p->sym && HAS(s->kinds, write ? KIND_WRITE : KIND_READ);
    }
    if (!is_data(s)) {
        return 0;
    }
    if (p->sym->kind == S_FIELD) {
        return s->type->kind == T_OBJECT && p->sym->class->kind != C_STRUCT && related(p->sym->class, s->type->class)
            && (s->kinds ? HAS(s->kinds, write ? KIND_WRITE : KIND_READ) : write);
    }
    for (struct node *v = s->node->e->next; v && write; v = v->next) {
        if (v->sym && origin(v->sym) == p->sym) {
            return 1;
        }
    }
    return 0;
}

static int same_shown(struct type *a, struct type *b)
{
    a = real_type(a);
    b = real_type(b);
    return a->kind == b->kind && same(a, b);
}

/* pointer: its type, or NULL for any. note: the reactions of the present statement have to look. */
static int asks(struct type *pointer, int write, int note)
{
    int any = 0;
    for (struct site *s = all_sites; s; s = s->next) {
        for (struct pointed *p = all_pointed; p; p = p->next) {
            if (asks_for(s, p, write) && (pointer == NULL || same_shown(p->sym->type, pointer->a))) {
                any = 1;
                if (note) {
                    touch_site(s);
                }
            }
        }
    }
    return any;
}

int tells_places(int write)
{
    return (kinds_used || data_used) && asks(NULL, write, 0);
}

int told_by(struct type *pointer, int write)
{
    return (kinds_used || data_used) && asks(real_type(pointer), write, 1);
}

/* { the watch, what it is, where, name, type, ... }: struct t_told in tercet_told.c */
void put_told_table(void)
{
    struct buffer row = { NULL, 0, 0 };
    struct buffer *kept = to;
    to = &row;
    out("static int t_told_table[] = { ");
    for (struct site *s = all_sites; s; s = s->next) {
        for (struct pointed *p = all_pointed; p; p = p->next) {
            struct sym *x = p->sym;
            int is_watch = s->node->kind == N_ON && s->node->op == W_ACCESS;
            if (!asks_for(s, p, 0) && !asks_for(s, p, 1)) {
                continue;
            }
            out("(int)x%d, ", s->number);
            if (x->kind == S_FIELD) {
                want_class(x->class);
                out("%d, (int)&((struct c_%c *)0)->%c_, ", is_watch ? 3 : 4, x->class->name, x->name);
            } else if (x->fun) {
                out("2, 0, ");
            } else {
                out("%d, (int)&%n, ", is_watch ? 1 : 5, x);
            }
            put_text_value(x->name);
            out(", (int)%t, ", x->type);
            if (x->kind == S_FIELD) {
                out("(int)k_%c, ", x->class->name);
            } else {
                out("0, ");
            }
        }
    }
    out("0 };\n");
    to = kept;
    put_buffer(&row);
    dos_free(row.at);
}
