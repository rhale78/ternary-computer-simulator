/* generic.c - class Stack of T. The class with its T is only a pattern: nothing of it is checked or written. For each type
   that it is used with, it is made anew from a copy of its tree in which the type stands at the place of T. */
#include "tct.h"

/* The names behind `of`: one node N_T_NAME for each, in tree->e. */
static int place_among(struct node *names, struct name *name)
{
    int i = 0;
    for (; names; names = names->next, i++) {
        if (names->name == name) {
            return i;
        }
    }
    return -1;
}

static struct type *nth(struct types *list, int i)
{
    while (list && i--) {
        list = list->next;
    }
    return list ? list->type : NULL;
}

/* --- the copy --- */

static struct node *names_now;
static struct types *types_now;
static struct node *temp_from;         /* the last N_TEMP: `a?.b` has it twice, and both have to stay one */
static struct node *temp_to;

static struct node *whole_copy(struct node *n)
{
    struct node *first = NULL;
    struct node **last = &first;
    look_at_stack();
    for (; n; n = n->next) {
        struct node *c;
        int i;
        if (n->kind == N_TEMP && n == temp_from) {
            *last = temp_to;
            return first;
        }
        c = copy_of(n);
        c->next = NULL;
        *last = c;
        last = &c->next;
        if (n->kind == N_TEMP) {
            temp_from = n;
            temp_to = c;
        }
        i = n->kind == N_T_NAME ? place_among(names_now, n->name) : -1;
        if (i >= 0) {
            c->kind = N_T_GIVEN;
            c->type = nth(types_now, i);
        }
        c->d = n->kind == N_SAFE ? NULL : whole_copy(n->d);
        c->a = whole_copy(n->a);
        if (n->kind == N_SAFE) {
            struct node *kept_from = temp_from;
            struct node *kept_to = temp_to;
            c->d = whole_copy(n->d);
            c->b = whole_copy(n->b);
            temp_from = kept_from;
            temp_to = kept_to;
        } else {
            c->b = whole_copy(n->b);
        }
        c->c = whole_copy(n->c);
        c->e = whole_copy(n->e);
    }
    return first;
}

/* The watches of a class have members of their own, named after it; see add_watches(). */
static void rename_member(struct node *n, const char *before, struct name *old, struct name *new)
{
    char name[240];
    sprintf(name, "%s%s", before, old->text);
    if (strcmp(n->name->text, name) == 0) {
        sprintf(name, "%s%s", before, new->text);
        n->name = name_of(name);
    }
}

/* --- a class with its types --- */

struct type *with_types(struct class *pattern, struct types *types, int at)
{
    struct type written;
    struct class *c;
    struct node *tree;
    struct types *t = types;
    char name[200];
    int count = 0;
    for (struct node *n = pattern->tree->e; n; n = n->next, t = t->next) {
        if (t == NULL) {
            break;
        }
        if (real_type(t->type)->kind == T_ERROR) {
            return &t_error;
        }
        if (!known(t->type)) {
            error(at, "it is not known what %n is here; write it: %n of int()", n->name, pattern->name);
            return &t_error;
        }
    }
    for (struct classes *made = pattern->children; made; made = made->next, count++) {
        struct types *a = made->class->of;
        struct types *b = types;
        while (a && b && real_type(a->type)->kind == real_type(b->type)->kind && same(a->type, b->type)) {
            a = a->next;
            b = b->next;
        }
        if (a == NULL && b == NULL) {
            return object_of(made->class);
        }
    }
    if (count == 200) {
        fatal("the class %s is made for more and more types", pattern->name->text);
    }
    memset(&written, 0, sizeof(written));
    written.kind = T_TUPLE;
    written.list = types;
    strcpy(name, pattern->name->text);
    strlcat(name, " of ", sizeof(name));
    type_text(types->next ? &written : types->type, name + strlen(name), sizeof(name) - strlen(name));
    if (strlen(name) == sizeof(name) - 1) {
        fatal("the name of a type is too long: %s", name);
    }
    names_now = pattern->tree->e;
    types_now = types;
    tree = copy_of(pattern->tree);
    tree->a = whole_copy(pattern->tree->a);
    tree->b = whole_copy(pattern->tree->b);
    tree->c = whole_copy(pattern->tree->c);
    tree->e = NULL;
    tree->next = NULL;
    tree->name = name_of(name);
    for (struct node *n = tree->a; n; n = n->next) {
        if (n->name) {
            rename_member(n, "on__", pattern->name, tree->name);
            rename_member(n, "watches__", pattern->name, tree->name);
        }
    }
    c = class_new(C_CLASS, tree->name, tree);
    c->of = types;
    c->pattern = pattern;
    c->made_at = at;
    pattern->children = with_class(pattern->children, c);
    return object_of(c);
}

static int count_names(struct class *pattern)
{
    int count = 0;
    for (struct node *n = pattern->tree->e; n; n = n->next) {
        count++;
    }
    return count;
}

/* n->a: what stands behind `of` */
struct type *type_with_types(struct node *n, struct node *given)
{
    struct sym *s = find(n->name);
    struct types *types = NULL;
    int wanted;
    int count = 0;
    if (s == NULL || s->kind != S_CLASS || s->class->kind != C_GENERIC) {
        error(n->at, s && s->kind == S_CLASS ? "%n has no types behind 'of'" : "there is no class %n", n->name);
        return &t_error;
    }
    wanted = count_names(s->class);
    if (wanted > 1 && given->kind == N_T_TUPLE) {
        given = given->a;
    }
    for (; given; given = given->next) {
        types = types_add(types, type_from(given));
        count++;
        if (wanted == 1) {
            break;
        }
    }
    if (count != wanted) {
        error(n->at, "%n takes %d types, and here %s %d", n->name, wanted, count == 1 ? "is" : "are", count);
        return &t_error;
    }
    return with_types(s->class, types, n->at);
}

/* --- what the arguments of new tell --- */

/* Compares what is written in the class with the type of a value, and puts down what T has to be. */
static void find_out(struct node *names, struct type **found, struct node *written, struct type *t)
{
    int i;
    t = real_type(t);
    if (t->kind == T_ERROR || t->kind == T_NOTHING || t->kind == T_UNKNOWN) {
        return;
    }
    switch (written->kind) {
    case N_T_NAME:
        i = place_among(names, written->name);
        if (i >= 0) {
            struct type *both = found[i] ? common(found[i], t) : t->kind == T_RANGE ? list_of(&t_int) : t;
            found[i] = both ? both : found[i];
        }
        return;
    case N_T_MAYBE:
        find_out(names, found, written->a, t->kind == T_MAYBE ? t->a : t);
        return;
    case N_T_LIST:
        if (t->kind == T_LIST || t->kind == T_RANGE) {
            find_out(names, found, written->a, t->kind == T_RANGE ? &t_int : t->a);
        }
        return;
    case N_T_POINTER:
        if (t->kind == T_POINTER) {
            find_out(names, found, written->a, t->a);
        }
        return;
    case N_T_SET:
    case N_T_MAP:
        if (t->kind == T_MAP) {
            find_out(names, found, written->a, t->a);
            if (written->b) {
                find_out(names, found, written->b, t->b);
            }
        }
        return;
    case N_T_TUPLE:
    case N_T_FN: {
        struct types *l = t->list;
        if (t->kind != (written->kind == N_T_FN ? T_FN : T_TUPLE)) {
            return;
        }
        for (struct node *a = written->a; a && l; a = a->next, l = l->next) {
            find_out(names, found, a, l->type);
        }
        if (written->kind == N_T_FN && written->b) {
            find_out(names, found, written->b, t->b);
        }
        return;
    }
    case N_T_OF:
        if (t->kind == T_OBJECT && t->class->pattern && t->class->pattern->name == written->name) {
            struct types *l = t->class->of;
            for (struct node *a = l->next ? written->a->a : written->a; a && l; a = a->next, l = l->next) {
                find_out(names, found, a, l->type);
            }
        }
    }
}

static struct node *written_type(struct class *pattern, struct node *param)
{
    if (param->a) {
        return param->a;
    }
    for (struct node *m = pattern->tree->a; m; m = m->next) {
        if (m->kind == N_FIELD && m->name == param->name) {
            return m->b;
        }
    }
    return NULL;
}

/* fn(x) -> x: only its place can say what x is */
static int needs_types(struct node *n)
{
    if (n->kind == N_FN) {
        for (struct node *a = n->a; a; a = a->next) {
            if (a->a == NULL) {
                return 1;
            }
        }
    }
    return 0;
}

/* Which class does Stack(...) mean? n: the call. NULL after a mistake. */
struct class *class_of_call(struct node *n, struct class *pattern, struct type *want)
{
    struct type *found[27];
    struct types *types = NULL;
    struct node *maker = pattern->tree->a;
    struct type *t;
    int i = 0;
    if (n->a->b) {
        t = type_with_types(n->a, n->a->b);
        return t->kind == T_ERROR ? NULL : t->class;
    }
    if (want && want->kind == T_OBJECT && want->class->pattern == pattern) {
        return want->class;
    }
    memset(found, 0, sizeof(found));
    while (maker && maker->kind != N_NEW) {
        maker = maker->next;
    }
    for (struct node *p = maker ? maker->a : NULL; p; p = p->next, i++) {
        struct node **value = &n->b;
        struct node *written = written_type(pattern, p);
        int k = 0;
        while (*value && ((*value)->kind == N_NAMED ? (*value)->name != p->name : k != i)) {
            value = &(*value)->next;
            k++;
        }
        if (*value && written && !needs_types((*value)->kind == N_NAMED ? (*value)->a : *value)) {
            find_out(pattern->tree->e, found, written, check_plain((*value)->kind == N_NAMED ? &(*value)->a : value));
        }
    }
    i = 0;
    for (struct node *name = pattern->tree->e; name; name = name->next, i++) {
        if (found[i] == NULL) {
            error(n->at, "nothing says what %n is here; write %n of int(), or whatever it is", name->name, pattern->name);
            return NULL;
        }
        types = types_add(types, found[i]);
    }
    t = with_types(pattern, types, n->at);
    return t->kind == T_ERROR ? NULL : t->class;
}
