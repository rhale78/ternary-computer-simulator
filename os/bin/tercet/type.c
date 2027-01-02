/* type.c - types. Two types with the same parts are the same, wherever they stand in memory. */
#include "tct.h"

struct type t_error = { T_ERROR };
struct type t_none = { T_NONE };
struct type t_nothing = { T_NOTHING };
struct type t_trit = { T_TRIT };
struct type t_truth = { T_TRUTH };
struct type t_tryte = { T_TRYTE };
struct type t_int = { T_INT };
struct type t_real = { T_REAL };
struct type t_decimal = { T_DECIMAL };
struct type t_big = { T_BIG };
struct type t_text = { T_TEXT };
struct type t_range = { T_RANGE };
struct type t_watch = { T_WATCH };

struct type *type_new(int kind, struct type *a, struct type *b)
{
    struct type *t = get(sizeof(struct type));
    t->kind = kind;
    t->a = a;
    t->b = b;
    return t;
}

struct type *list_of(struct type *item)
{
    return type_new(T_LIST, item, NULL);
}

struct type *set_of(struct type *item)
{
    return type_new(T_MAP, item, &t_nothing);
}

struct type *pointer_to(struct type *shown)
{
    return type_new(T_POINTER, shown, NULL);
}

int is_a_set(struct type *t)
{
    return t->kind == T_MAP && t->b == &t_nothing;
}

struct type *maybe_of(struct type *a)
{
    a = real_type(a);
    return a->kind == T_MAYBE || a->kind == T_ERROR ? a : type_new(T_MAYBE, a, NULL);
}

struct type *object_of(struct class *class)
{
    if (class->type == NULL) {
        class->type = type_new(class->kind == C_PACKED ? T_PACKED : class->kind == C_STRUCT ? T_STRUCT : T_OBJECT, NULL, NULL);
        class->type->class = class;
    }
    return class->type;
}

/* The items of [] - the first use tells what they are. */
struct type *unknown(void)
{
    return type_new(T_UNKNOWN, NULL, NULL);
}

struct types *types_add(struct types *list, struct type *type)
{
    struct types *one = get(sizeof(struct types));
    struct types *last = list;
    one->type = type;
    if (list == NULL) {
        return one;
    }
    while (last->next) {
        last = last->next;
    }
    last->next = one;
    return list;
}

struct type *real_type(struct type *t)
{
    while (t && t->kind == T_UNKNOWN && t->a) {
        t = t->a;
    }
    return t;
}

int is_settled(struct type *t)
{
    return real_type(t)->kind != T_UNKNOWN;
}

int known(struct type *t)
{
    t = real_type(t);
    if (t->kind == T_UNKNOWN) {
        return 0;
    }
    for (struct types *l = t->list; l; l = l->next) {
        if (!known(l->type)) {
            return 0;
        }
    }
    return (t->a == NULL || known(t->a)) && (t->b == NULL || known(t->b));
}

int same(struct type *a, struct type *b)
{
    struct types *x;
    struct types *y;
    a = real_type(a);
    b = real_type(b);
    if (a == b || a->kind == T_ERROR || b->kind == T_ERROR) {
        return 1;
    }
    if (a->kind == T_UNKNOWN || b->kind == T_UNKNOWN) {
        if (a->kind == T_UNKNOWN) {
            struct type *c = a;
            a = b;
            b = c;
        }
        if (a->kind == T_NOTHING || a->kind == T_NONE) {
            return 0;
        }
        b->a = a;
        return 1;
    }
    if (a->kind != b->kind || a->class != b->class || a->event != b->event) {
        return 0;
    }
    if (a->a && !same(a->a, b->a)) {
        return 0;
    }
    if ((a->b == NULL) != (b->b == NULL) || a->b && !same(a->b, b->b)) {
        return 0;
    }
    for (x = a->list, y = b->list; x && y; x = x->next, y = y->next) {
        if (!same(x->type, y->type)) {
            return 0;
        }
    }
    return x == y;
}

int fits(struct type *from, struct type *to)
{
    int how;
    from = real_type(from);
    to = real_type(to);
    if (from->kind == T_UNKNOWN || to->kind == T_UNKNOWN) {
        return same(from, to);
    }
    if (from == to || from->kind == T_ERROR || to->kind == T_ERROR) {
        return 1;
    }
    switch (to->kind) {
    case T_TRYTE:
        return from->kind == T_TRIT || from->kind == T_TRYTE;
    case T_INT:
        return from->kind == T_TRIT || from->kind == T_TRYTE || from->kind == T_INT;
    case T_REAL:
    case T_DECIMAL:
    case T_BIG:
        return from->kind == to->kind ? 1 : is_whole(from) ? 2 : 0;
    case T_MAYBE:
        if (from->kind == T_NOTHING) {
            return 2;
        }
        if (from->kind == T_MAYBE) {
            how = fits(from->a, to->a);
            return how == 1 && (is_address(from->a) || real_type(from->a)->kind == real_type(to->a)->kind);
        }
        return fits(from, to->a) ? 2 : 0;
    case T_OBJECT:
        return from->kind == T_OBJECT && is_child(from->class, to->class);
    case T_LIST:
        if (from->kind == T_RANGE) {
            return same(&t_int, to->a) ? 2 : 0;
        }
    }
    return same(from, to);
}

int is_address(struct type *t)
{
    t = real_type(t);
    switch (t->kind) {
    case T_TEXT: case T_DECIMAL: case T_BIG: case T_LIST: case T_MAP: case T_TUPLE: case T_FN: case T_OBJECT: case T_WATCH: case T_EVENT:
    case T_SERIES: case T_POINTER: case T_STRUCT:
        return 1;
    case T_MAYBE:
        return is_boxed(t) || is_address(t->a);
    }
    return 0;
}

static char *add_text(char *to, char *end, const char *text)
{
    strlcpy(to, text, end - to);
    return to + strlen(to);
}

static char *add_type(char *to, char *end, struct type *t)
{
    if (to < end - 1) {
        type_text(t, to, end - to);
    }
    return to + strlen(to);
}

static char *add_types(char *to, char *end, struct types *list)
{
    to = add_text(to, end, "(");
    for (; list; list = list->next) {
        to = add_type(to, end, list->type);
        if (list->next) {
            to = add_text(to, end, ", ");
        }
    }
    return add_text(to, end, ")");
}

void type_text(struct type *t, char *to, int size)
{
    static const char *const simple[] = {
        "?", "no value", "nothing", "trit", "truth", "tryte", "int", "real", "decimal", "big", "text"
    };
    char *end = to + size;
    t = real_type(t);
    if (t->kind <= T_TEXT) {
        strlcpy(to, simple[t->kind], size);
        return;
    }
    switch (t->kind) {
    case T_LIST:
        if (!is_settled(t->a)) {
            strlcpy(to, "list", size);
            return;
        }
        to = add_text(to, end, "list of ");
        add_type(to, end, t->a);
        return;
    case T_MAP:
        if (!is_settled(t->a)) {
            strlcpy(to, is_a_set(t) ? "set" : "map", size);
            return;
        }
        if (is_a_set(t)) {
            to = add_text(to, end, "set of ");
            add_type(to, end, t->a);
            return;
        }
        to = add_text(to, end, "map of ");
        to = add_type(to, end, t->a);
        to = add_text(to, end, " to ");
        add_type(to, end, t->b);
        return;
    case T_TUPLE:
        add_types(to, end, t->list);
        return;
    case T_FN:
        to = add_text(to, end, "fn");
        to = add_types(to, end, t->list);
        if (t->b->kind != T_NONE) {
            to = add_text(to, end, " -> ");
            add_type(to, end, t->b);
        }
        return;
    case T_POINTER:
        to = add_text(to, end, "pointer to ");
        add_type(to, end, t->a);
        return;
    case T_MAYBE: {
        int brackets = real_type(t->a)->kind == T_POINTER || real_type(t->a)->kind == T_FN;
        to = add_text(to, end, brackets ? "(" : "");
        to = add_type(to, end, t->a);
        add_text(to, end, brackets ? ")?" : "?");
        return;
    }
    case T_OBJECT:
    case T_PACKED:
    case T_STRUCT:
        strlcpy(to, t->class->name->text, size);
        return;
    case T_WATCH:
        strlcpy(to, "watch", size);
        return;
    case T_EVENT:
        strlcpy(to, "event", size);
        return;
    case T_SERIES:
        to = add_text(to, end, "series of ");
        add_type(to, end, t->a);
        return;
    case T_RANGE:
        strlcpy(to, "range", size);
        return;
    }
    strlcpy(to, "unknown", size);
}

static struct type *simple_type(struct name *name)
{
    static const struct { const char *name; struct type *type; } simple[] = {
        { "int", &t_int }, { "text", &t_text }, { "truth", &t_truth }, { "real", &t_real }, { "trit", &t_trit },
        { "tryte", &t_tryte }, { "decimal", &t_decimal }, { "watch", &t_watch }, { "big", &t_big }
    };
    for (int i = 0; i < sizeof(simple) / sizeof(simple[0]); i++) {
        if (strcmp(simple[i].name, name->text) == 0) {
            return simple[i].type;
        }
    }
    return NULL;
}

struct type *series_of(struct type *item)
{
    return type_new(T_SERIES, item, NULL);
}

struct type *type_from(struct node *n)
{
    struct type *t;
    struct sym *s;
    switch (n->kind) {
    case N_T_NAME:
        t = simple_type(n->name);
        if (t) {
            return t;
        }
        s = find(n->name);
        s = s ? s : foreign_class(n->name);
        if (s && s->kind == S_CLASS && s->class->kind == C_GENERIC) {
            error(n->at, "%n needs its types: %n of int", n->name, n->name);
            return &t_error;
        }
        if (s && s->kind == S_CLASS) {
            return object_of(s->class);
        }
        if (strcmp(n->name->text, "string") == 0 || strcmp(n->name->text, "bool") == 0 || strcmp(n->name->text, "float") == 0) {
            error(n->at, "there is no type %n; here it is called %s", n->name,
                  n->name->text[0] == 's' ? "text" : n->name->text[0] == 'b' ? "truth" : "real");
        } else {
            error(n->at, "there is no type %n", n->name);
        }
        return &t_error;
    case N_T_GIVEN:
        return real_type(n->type);
    case N_T_OF:
        return type_with_types(n, n->a);
    case N_T_LIST:
        return list_of(type_from(n->a));
    case N_T_MAP:
        t = type_from(n->a);
        if (t->kind != T_ERROR && t->kind != T_INT && t->kind != T_TEXT) {
            error(n->at, "the keys of a map are int or text, not %t", t);
        }
        return type_new(T_MAP, t, type_from(n->b));
    case N_T_SET:
        t = type_from(n->a);
        if (t->kind != T_ERROR && t->kind != T_INT && t->kind != T_TEXT) {
            error(n->at, "a set has int or text in it, not %t", t);
        }
        return set_of(t);
    case N_T_POINTER:
        return pointer_to(type_from(n->a));
    case N_T_MAYBE:
        return maybe_of(type_from(n->a));
    case N_T_SERIES:
        error(n->at, "'series of' stands only behind the '->' of a function with 'yield'");
        return &t_error;
    case N_T_TUPLE:
    case N_T_FN:
        t = type_new(n->kind == N_T_FN ? T_FN : T_TUPLE, NULL, NULL);
        for (struct node *a = n->a; a; a = a->next) {
            t->list = types_add(t->list, type_from(a));
        }
        if (n->kind == N_T_FN) {
            t->b = n->b ? type_from(n->b) : &t_none;
        }
        return t;
    }
    return &t_error;
}
