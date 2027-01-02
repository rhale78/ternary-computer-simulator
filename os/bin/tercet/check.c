/* check.c - gives every expression its type, and says what is wrong. */
#include "tct.h"

int is_whole(struct type *t)
{
    return t->kind == T_TRIT || t->kind == T_TRYTE || t->kind == T_INT;
}

int is_number(struct type *t)
{
    return is_whole(t) || t->kind == T_REAL || t->kind == T_DECIMAL || t->kind == T_BIG;
}

/* 1 when values of this type have an order. */
int comparable(struct type *t)
{
    t = real_type(t);
    if (t->kind == T_LIST) {
        return comparable(t->a);
    }
    if (t->kind == T_TUPLE) {
        for (struct types *l = t->list; l; l = l->next) {
            if (!comparable(l->type)) {
                return 0;
            }
        }
        return 1;
    }
    if (t->kind == T_OBJECT) {
        return member(t->class, name_of("<=>")) != NULL;
    }
    if (t->kind == T_POINTER) {
        return 1;
    }
    return t->kind <= T_TEXT && t->kind != T_NONE && t->kind != T_NOTHING;
}

struct type *common(struct type *a, struct type *b)
{
    a = real_type(a);
    b = real_type(b);
    if (fits(b, a)) {
        return a;
    }
    if (fits(a, b)) {
        return b;
    }
    if (a->kind == T_NOTHING) {
        return maybe_of(b);
    }
    if (b->kind == T_NOTHING) {
        return maybe_of(a);
    }
    if (a->kind == T_MAYBE || b->kind == T_MAYBE) {
        struct type *c = common(a->kind == T_MAYBE ? a->a : a, b->kind == T_MAYBE ? b->a : b);
        return c ? maybe_of(c) : NULL;
    }
    if (a->kind == T_OBJECT && b->kind == T_OBJECT) {
        for (struct class *c = a->class->parent; c; c = c->parent) {
            if (is_child(b->class, c)) {
                return object_of(c);
            }
        }
    }
    return NULL;
}

/* --- conversions --- */

static const char *hint(struct node *n, struct type *from, struct type *to)
{
    static char text[120];
    if (from->kind == T_MAYBE && fits(from->a, to)) {
        if (why_nothing(n)) {
            return why_nothing(n);
        }
        return "; it may be nothing: ask 'is nothing' first, or write ?? and another value";
    }
    if (to->kind == T_MAYBE) {
        to = real_type(to->a);
    }
    if (to->kind == T_POINTER && real_type(to->a)->kind == from->kind) {
        return "; write @ in front of a variable for a pointer to it";
    }
    if (to->kind == T_POINTER && from->kind == T_LIST && real_type(to->a)->kind == real_type(from->a)->kind) {
        return "; @list[0] is a pointer to its first item";
    }
    if (to->kind == T_TEXT && (is_number(from) || from->kind == T_TRUTH)) {
        return "; write text(x) or \"{x}\"";
    }
    if (to->kind == T_TRUTH && is_number(from)) {
        return "; compare it with something, as in x <> 0";
    }
    if (from->kind == T_TEXT && is_number(to) || is_number(from) && is_number(to)) {
        type_text(to, text + 60, 40);
        sprintf(text, "; write %s(x)", text + 60);
        return text;
    }
    return "";
}

void convert(struct node **p, struct type *to, const char *what)
{
    struct node *n = *p;
    struct node *c;
    struct type *from = real_type(n->type);
    int how;
    to = real_type(to);
    if (n->kind == N_INT && (to->kind == T_TRYTE || to->kind == T_TRIT)) {
        int most = to->kind == T_TRIT ? 1 : 9841;
        if (n->value > most || n->value < -most) {
            error(n->at, "%d does not fit into a %t, which goes from -%d to %d", n->value, to, most, most);
        }
        n->type = to;
        return;
    }
    how = fits(from, to);
    if (how == 0) {
        if (from->kind == T_NONE) {
            error(n->at, "%s needs %t, but this gives no value", what, to);
        } else {
            error(n->at, "%s needs %t, found %t%s", what, to, from, hint(n, from, to));
        }
        n->type = &t_error;
        return;
    }
    if (how == 1) {
        return;
    }
    if (to->kind == T_MAYBE && from->kind != T_NOTHING && fits(from, to->a) == 2) {
        convert(p, to->a, what);           /* int to real? goes by way of real */
        n = *p;
    }
    c = get(sizeof(struct node));
    c->kind = N_CONVERT;
    c->at = n->at;
    c->a = n;
    c->next = n->next;
    c->type = to;
    c->effect = n->effect;
    *p = c;
}

void check_as(struct node **p, struct type *to, const char *what)
{
    check(p, to);
    convert(p, to, what);
}

static int series_welcome;             /* the value that is checked next stands behind `in` */

struct type *check_source(struct node **p)
{
    series_welcome = 1;
    return check_plain(p);
}

struct type *check_plain(struct node **p)
{
    struct type *t = check(p, NULL);
    if (t->kind == T_NONE) {
        error((*p)->at, "a value is needed here, but this gives none");
        (*p)->type = &t_error;
        return &t_error;
    }
    return t;
}

void check_condition(struct node **p, const char *what)
{
    check(p, &t_truth);
    convert(p, &t_truth, what);
}

/* --- names --- */

static int loose;                      /* what is checked runs later: variables may be declared further down */

static struct type *check_name(struct node **p, struct type *want)
{
    struct node *n = *p;
    struct sym *s = find(n->name);
    if ((s == NULL || s->fun == NULL) && inside && member(inside, n->name)) {
        /* x means self.x */
        struct node *m = get(sizeof(struct node));
        *m = *n;
        m->kind = N_MEMBER;
        m->a = get(sizeof(struct node));
        m->a->kind = N_SELF;
        m->a->at = n->at;
        *p = m;
        return check(p, want);
    }
    if (s == NULL && strcmp(n->name->text, "pi") == 0) {
        float pi = 3.14159265;
        n->kind = N_REAL;
        n->value = *(int *)&pi;
        return &t_real;
    }
    if (s == NULL) {
        struct name *near = near_name(n->name);
        if (in_watch(FN_TEST) && !builtin(n->name)) {
            return no_such_name(n);
        }
        if (builtin(n->name)) {
            error(n->at, "%n is a function: write %n(...)", n->name, n->name);
        } else if (near) {
            error(n->at, "%n is not known here; is %n meant?", n->name, near);
        } else {
            error(n->at, "%n is not known here", n->name);
        }
        return &t_error;
    }
    if (s->kind == S_FOREIGN) {
        return call_foreign(n, s, NULL);
    }
    n->sym = s;
    s->used = 1;
    if (s->kind == S_CLASS && s->class->kind == C_CASE && s->class->tree->a == NULL) {
        /* A case without anything in it needs no brackets. */
        struct node *name = get(sizeof(struct node));
        *name = *n;
        name->next = NULL;
        n->kind = N_CALL;
        n->a = name;
        n->b = NULL;
        return check_call(p, want);
    }
    if (s->kind == S_CLASS) {
        error(n->at, "%n is a class; %n(...) makes an object of it", n->name, n->name);
        return &t_error;
    }
    if (s->kind == S_FUN) {
        struct types *args = NULL;
        struct type *t;
        struct types *w = want && want->kind == T_FN ? want->list : NULL;
        for (struct node *a = s->tree->a; a; a = a->next) {
            if (a->a) {
                args = types_add(args, type_from(a->a));
            } else if (w) {
                args = types_add(args, w->type);
            } else {
                error(n->at, "the argument %n of %n has no type, so %n can be called, but not used as a value here", a->name, n->name,
                      n->name);
                return &t_error;
            }
            w = w ? w->next : NULL;
        }
        n->fun = instance(s, args, n->at);
        t = type_new(T_FN, NULL, n->fun->result ? n->fun->result : &t_none);
        t->list = args;
        return t;
    }
    if (is_live(s) && n->op != K_LIVE) {
        /* What follows other values is worked out when it is read. */
        struct node *name = get(sizeof(struct node));
        *name = *n;
        name->next = NULL;
        name->op = K_LIVE;
        n->kind = N_CALL;
        n->a = name;
        n->b = NULL;
        return check_call(p, want);
    }
    if (s->type == NULL && loose) {
        note_use(s, NULL, n->at, 0);
        n->effect = 1;
        return early_type(s, n->at);
    }
    if (s->type == NULL) {
        if (here->kind == F_FUN && here->called_at) {
            error(here->called_at, "%n is called here and uses %n, which gets its value only in line %d", here->sym->name, n->name,
                  LINE_OF(s->at));
        } else {
            error(n->at, "%n gets its value only in line %d", n->name, LINE_OF(s->at));
        }
        return &t_error;
    }
    if (s->fun == NULL) {
        note_use(s, NULL, n->at, 0);
    }
    n->effect = !s->constant;
    return s->now;
}

static void no_member(struct node *n, struct type *t)
{
    if (t->kind == T_MAYBE && why_nothing(n->a)) {
        error(n->at, "this may be nothing, so .%n has to wait%s", n->name, why_nothing(n->a));
    } else if (t->kind == T_MAYBE) {
        error(n->at, "this may be nothing, so .%n has to wait: ask 'is nothing' first, or write ?? and another value", n->name);
    } else if (t->kind != T_ERROR && n->a->kind == N_NAME && n->a->name->pointed && (strcmp(n->name->text, "value") == 0 || strcmp(n->name->text, "count") == 0)) {
        error(n->at, "%t has no %n; of a pointer to it that is (@%n).%n", t, n->name, n->a->name, n->name);
    } else if (t->kind != T_ERROR) {
        error(n->at, "%t has no %n", t, n->name);
    }
}

struct type *check_member(struct node **p)
{
    struct node *n = *p;
    struct type *t = check_system(n);
    struct sym *s;
    if (t) {
        return t;
    }
    t = check_plain(&n->a);
    n->effect = 1;
    if (t->kind == T_TEXT || t->kind == T_LIST || t->kind == T_MAP) {
        if (strcmp(n->name->text, "length") == 0) {
            n->sym = NULL;
            return &t_int;
        }
        if (builtin(n->name) >= M_LENGTH) {
            error(n->at, "%n is a function of %t: write .%n(...)", n->name, t, n->name);
            return &t_error;
        }
    }
    if (t->kind == T_WATCH && strcmp(n->name->text, "active") == 0) {
        n->sym = NULL;
        return &t_truth;
    }
    if (t->kind == T_EVENT) {
        return check_event_part(n, t);
    }
    if (t->kind == T_POINTER) {
        n->sym = NULL;
        return check_pointer_part(n, t);
    }
    if (t->kind == T_STRUCT && !struct_is_known(t->class, n->at)) {
        return &t_error;
    }
    if (t->kind != T_OBJECT && t->kind != T_PACKED && t->kind != T_STRUCT) {
        no_member(n, t);
        return &t_error;
    }
    s = member(t->class, n->name);
    if (s == NULL) {
        no_member(n, t);
        return &t_error;
    }
    if (s->hidden && !(inside && is_child(inside, s->class))) {
        error(n->at, "%n is hidden inside of %n", n->name, s->class->name);
    }
    n->sym = s;
    if (t->kind == T_STRUCT && s->tree->text) {
        error(n->at, "Tercet has nothing for the field %n of %n", s->name, s->class->name);
        return &t_error;
    }
    switch (s->kind) {
    case S_FIELD:
        if (here && here->kind != F_PROGRAM) {
            note_use(s, NULL, n->at, 0);
        }
        return field_type(s);
    case S_PROP:
        n->effect = 2;
        return prop_type(s, n->at);
    case S_METHOD:
        error(n->at, "%n is a function: write .%n(...), or fn() -> x.%n() for a value", n->name, n->name, n->name);
        return &t_error;
    }
    error(n->at, "%n is an event; it stands behind 'on' or 'emit'", n->name);
    return &t_error;
}

/* --- operators --- */

static const char *op_name(int op)
{
    return op == K_EQ ? "=" : token_name(op);
}

/* a + b where a has a class that says what + means. */
static struct type *check_overloaded(struct node *n, struct type *a)
{
    int op = n->op;
    int turned = op == K_NE;
    int ordered = op >= K_EQ && op <= K_GE;
    struct sym *s = member(a->class, name_of(op_name(turned ? K_EQ : op)));
    if (s == NULL && ordered) {
        s = member(a->class, name_of("<=>"));
    }
    if (s == NULL) {
        return NULL;
    }
    n->fun = method_fun(s, n->at);
    n->sym = s;
    check_as(&n->b, n->fun->args ? n->fun->args->type : &t_error, "the right side");
    n->effect = 2;
    return ordered ? &t_truth : n->fun->result;
}

/* Both sides become the same type. Returns it, or NULL. */
static struct type *level(struct node *n, struct type *a, struct type *b)
{
    struct type *c = common(a, b);
    if (c) {
        convert(&n->a, c, "the left side");
        convert(&n->b, c, "the right side");
    }
    return c;
}

static struct type *wrong_sides(struct node *n, struct type *a, struct type *b, const char *needs)
{
    if (a->kind == T_ERROR || b->kind == T_ERROR) {
        return &t_error;
    }
    if (a->kind == T_MAYBE && why_nothing(n->a) || b->kind == T_MAYBE && why_nothing(n->b)) {
        error(n->at, "'%s' cannot work with %t%s", op_name(n->op), a->kind == T_MAYBE ? a : b, why_nothing(a->kind == T_MAYBE ? n->a : n->b));
    } else if (a->kind == T_MAYBE || b->kind == T_MAYBE) {
        error(n->at, "'%s' cannot work with %t: it may be nothing; ask 'is nothing' first, or write ?? and another value",
              op_name(n->op), a->kind == T_MAYBE ? a : b);
    } else if (n->op == K_PLUS && (a->kind == T_TEXT || b->kind == T_TEXT)) {
        error(n->at, "'+' needs two texts, found %t and %t; values go into a text with \"{x}\"", a, b);
    } else {
        error(n->at, "'%s' needs %s, found %t and %t", op_name(n->op), needs, a, b);
    }
    return &t_error;
}

/* Neither of them can hold all values of the other one. */
static int two_kinds(struct type *a, struct type *b)
{
    return is_number(a) && is_number(b) && !is_whole(a) && !is_whole(b) && a->kind != b->kind;
}

static struct type *check_compare(struct node *n)
{
    struct type *a;
    struct type *b;
    struct type *c;
    if (n->a->kind == N_NOTHING || n->b->kind == N_NOTHING) {
        error(n->at, "comparing with nothing always gives maybe; write x is nothing");
        return &t_error;
    }
    a = check_plain(&n->a);
    if (a->kind == T_OBJECT) {
        c = check_overloaded(n, a);
        if (c) {
            return n->op == K_COMPARE ? &t_trit : c;
        }
        n->sym = NULL;
    }
    b = check(&n->b, a);
    if (a->kind == T_ERROR || b->kind == T_ERROR) {
        return n->op == K_COMPARE ? &t_trit : &t_truth;
    }
    if (two_kinds(a, b)) {
        return wrong_sides(n, a, b, "two values of one kind: real(x) or decimal(x) makes one of the other");
    }
    c = level(n, a, b);
    if (c == NULL || c->kind == T_NONE) {
        return wrong_sides(n, a, b, "two values that can be compared");
    }
    if (n->op != K_EQ && n->op != K_NE && !comparable(c->kind == T_MAYBE ? c->a : c)) {
        return wrong_sides(n, a, b, "values that have an order");
    }
    if (n->op == K_COMPARE && c->kind == T_MAYBE) {
        return wrong_sides(n, a, b, "");
    }
    return n->op == K_COMPARE ? &t_trit : &t_truth;
}

static struct type *check_in(struct node *n)
{
    struct type *a = check_plain(&n->a);
    struct type *b = check_plain(&n->b);
    switch (b->kind) {
    case T_ERROR:
        return &t_truth;
    case T_RANGE:
        convert(&n->a, &t_int, "'in' with a range");
        return &t_truth;
    case T_LIST:
        convert(&n->a, b->a, "'in' with this list");
        return &t_truth;
    case T_MAP:
        convert(&n->a, b->a, is_a_set(b) ? "'in' with this set" : "'in' with this map");
        return &t_truth;
    case T_TEXT:
        convert(&n->a, &t_text, "'in' with a text");
        return &t_truth;
    }
    return wrong_sides(n, a, b, "a list, a map, a range or a text on its right");
}

static struct type *arithmetic(struct node *n, struct type *a, struct type *b)
{
    int op = n->op;
    struct type *c;
    if (op == K_PLUS && a->kind == T_TEXT && b->kind == T_TEXT) {
        return &t_text;
    }
    if (op == K_PLUS && a->kind == T_LIST && b->kind == T_LIST && same(a, b)) {
        return a;
    }
    if (op == K_MINUS && is_a_set(a) && is_a_set(b) && same(a, b)) {
        return a;
    }
    if (!is_number(a) || !is_number(b)) {
        return wrong_sides(n, a, b, op == K_PLUS ? "two numbers, two texts or two lists" : "two numbers");
    }
    if (two_kinds(a, b)) {
        return wrong_sides(n, a, b, "two numbers of one kind: real(x) or decimal(x) makes one of the other");
    }
    if (op == K_POWER) {
        if (is_whole(b)) {
            return is_whole(a) ? &t_int : a;
        }
        if (b->kind == T_DECIMAL || b->kind == T_BIG) {
            return wrong_sides(n, a, b, "a power that is an int or a real");
        }
    }
    c = is_whole(a) && is_whole(b) ? op == K_SLASH ? &t_real : &t_int : is_whole(a) ? b : a;
    if (op == K_SLASH && c->kind == T_BIG) {
        error(n->at, "'/' does not work with %t: write // for a whole number, or real(a) / real(b)", c);
        return &t_error;
    }
    if ((op == K_IDIV || op == K_MOD) && c->kind != T_INT && c->kind != T_BIG) {
        return wrong_sides(n, a, b, "whole numbers");
    }
    if ((op == K_IDIV || op == K_MOD || op == K_SLASH) && n->b->kind == N_INT && n->b->value == 0) {
        error(n->at, "division by zero");
    }
    convert(&n->a, c, "the left side");
    convert(&n->b, c, "the right side");
    return c;
}

static struct type *tritwise(struct node *n, struct type *a, struct type *b)
{
    if (a->kind == T_TRUTH && b->kind == T_TRUTH) {
        return a;
    }
    if ((n->op == K_MIN || n->op == K_MAX) && is_a_set(a) && is_a_set(b) && same(a, b)) {
        return a;
    }
    if (!is_whole(a) || !is_whole(b)) {
        return wrong_sides(n, a, b, "whole numbers, trits, truths or sets");
    }
    if (n->op == K_SHL || n->op == K_SHR || n->op == K_ROL) {
        return &t_int;
    }
    return a->kind == b->kind ? a : a->kind == T_INT || b->kind == T_INT ? &t_int : &t_tryte;
}

struct type *check_binary(struct node **p, struct type *want)
{
    struct node *n = *p;
    int op = n->op;
    struct type *a;
    struct type *b;
    if (op >= K_EQ && op <= K_COMPARE) {
        return check_compare(n);
    }
    if (op == K_IN) {
        return check_in(n);
    }
    if (op == K_ELSEWISE) {
        a = check(&n->a, want);
        if (a->kind == T_TRUTH) {
            check_as(&n->b, a, "the right side of '??'");
            return a;
        }
        if (a->kind != T_MAYBE) {
            if (a->kind != T_ERROR) {
                error(n->at, "'??' stands behind something that may be nothing or maybe, and %t never is", a);
            }
            return &t_error;
        }
        b = check(&n->b, a->a);
        if (b->kind == T_MAYBE || b->kind == T_NOTHING) {
            convert(&n->b, a, "the right side of '??'");
            return a;
        }
        if (fits(b, a->a)) {
            convert(&n->b, a->a, "the right side of '??'");
            return real_type(a->a);
        }
        convert(&n->b, a->a, "the right side of '??'");
        return &t_error;
    }
    a = check_plain(&n->a);
    if (a->kind == T_OBJECT) {
        b = check_overloaded(n, a);
        if (b) {
            return b;
        }
        check_plain(&n->b);
        error(n->at, "%n does not say what '%s' means; it needs fun %s(other: %n)", a->class->name, op_name(op), op_name(op),
              a->class->name);
        return &t_error;
    }
    b = check(&n->b, a);
    if (b->kind == T_NONE) {
        b = check_plain(&n->b);
    }
    if (a->kind == T_ERROR || b->kind == T_ERROR) {
        return &t_error;
    }
    if (a->kind == T_POINTER || b->kind == T_POINTER) {
        return check_pointer_step(n, a, b);
    }
    if (op >= K_MIN && op <= K_ROL) {
        return tritwise(n, a, b);
    }
    return arithmetic(n, a, b);
}

static struct type *check_unary(struct node *n)
{
    struct type *t = check_plain(&n->a);
    if (t->kind == T_OBJECT && n->op == K_MINUS) {
        struct sym *s = member(t->class, name_of("negative"));
        if (s && s->kind == S_METHOD) {
            n->sym = s;
            n->fun = method_fun(s, n->at);
            n->effect = 2;
            return n->fun->result;
        }
        error(n->at, "%n does not say what '-' means; it needs fun negative()", t->class->name);
        return &t_error;
    }
    if (t->kind == T_ERROR || is_number(t) && (n->op == K_MINUS || is_whole(t))) {
        return t;
    }
    if (n->op == K_INVERT && t->kind == T_TRUTH) {
        return t;
    }
    error(n->at, "'%s' needs a number, found %t%s", op_name(n->op), t, t->kind == T_TRUTH ? "; write not" : "");
    return &t_error;
}

/* --- lists, maps, texts --- */

static struct type *check_list(struct node *n, struct type *want)
{
    struct type *item = want && want->kind == T_LIST ? want->a : NULL;
    if (n->a == NULL) {
        return list_of(item ? item : unknown());
    }
    if (n->a->kind == N_RANGE && n->a->next == NULL) {
        check(&n->a, NULL);                /* [1..4] is [1, 2, 3, 4] */
        return list_of(&t_int);
    }
    if (item && is_settled(item)) {
        for (struct node **p = &n->a; *p; p = &(*p)->next) {
            check_as(p, item, "an item of this list");
        }
        return list_of(item);
    }
    item = NULL;
    for (struct node **p = &n->a; *p; p = &(*p)->next) {
        struct type *t = check(p, item);
        struct type *both = item ? common(item, t) : t;
        if (t->kind == T_NONE) {
            both = check_plain(p);
        }
        if (both == NULL) {
            error((*p)->at, "the items of a list have one type: %t and %t do not fit together", item, t);
            return &t_error;
        }
        item = both;
    }
    if (item->kind == T_NOTHING) {
        error(n->at, "the type of this list is not known: only nothing is in it");
        return &t_error;
    }
    for (struct node **p = &n->a; *p; p = &(*p)->next) {
        convert(p, item, "an item of this list");
    }
    return list_of(item);
}

/* {1, 2, 3} */
static struct type *check_set(struct node *n, struct type *want)
{
    struct type *item = want && is_a_set(want) ? real_type(want->a) : check_plain(&n->a);
    item = is_whole(item) ? &t_int : item;
    if (item->kind != T_INT && item->kind != T_TEXT) {
        if (item->kind != T_ERROR) {
            error(n->a->at, "a set has int or text in it, not %t", item);
        }
        return &t_error;
    }
    for (struct node **p = &n->a; *p; p = &(*p)->next) {
        check_as(p, item, "an item of this set");
    }
    return set_of(item);
}

static struct type *check_map(struct node *n, struct type *want)
{
    struct type *key = want && want->kind == T_MAP ? want->a : NULL;
    struct type *value = want && want->kind == T_MAP ? want->b : NULL;
    if (n->a == NULL) {
        return type_new(T_MAP, key ? key : unknown(), value ? value : unknown());
    }
    if (key == NULL) {
        key = check_plain(&n->a);
        key = is_whole(key) ? &t_int : key;
        if (key->kind != T_INT && key->kind != T_TEXT && key->kind != T_ERROR) {
            error(n->a->at, "the keys of a map are int or text, not %t", key);
            return &t_error;
        }
    }
    if (value == NULL || !is_settled(value)) {
        value = NULL;
        for (struct node **p = &n->a; *p; p = &(*p)->next->next) {
            struct type *t = check(&(*p)->next, value);
            struct type *both = value ? common(value, t) : t;
            if (both == NULL) {
                error((*p)->at, "the values of a map have one type: %t and %t do not fit together", value, t);
                return &t_error;
            }
            value = both;
        }
    }
    for (struct node **p = &n->a; *p; p = &(*p)->next->next) {
        check_as(p, key, "a key of this map");
        check_as(&(*p)->next, value, "a value of this map");
    }
    return type_new(T_MAP, key, value);
}

static struct type *check_index(struct node *n)
{
    struct type *t = check_system(n);
    struct type *place;
    if (t) {
        return t;
    }
    t = check_plain(&n->a);
    n->effect = 1;
    if (n->a->kind == N_NAME && n->a->sym == NULL) {
        return &t_error;
    }
    if (t->kind == T_LIST || t->kind == T_MAP || t->kind == T_TEXT || t->kind == T_POINTER) {
        note_risky();
    }
    if (n->b->kind == N_RANGE) {
        check(&n->b, NULL);
        if (n->b->c) {
            error(n->at, "a part has no 'by'");
        }
        if (t->kind == T_TEXT || t->kind == T_LIST) {
            return t;
        }
        if (t->kind == T_POINTER && takes_region()) {
            return real_type(t->a);
        }
        if (t->kind != T_ERROR) {
            error(n->at, "only texts and lists have parts, not %t", t);
        }
        return &t_error;
    }
    if (t->kind == T_OBJECT) {
        struct sym *s = member(t->class, name_of("[]"));
        if (s) {
            n->sym = s;
            n->fun = method_fun(s, n->at);
            check_as(&n->b, n->fun->args ? n->fun->args->type : &t_error, "the place");
            n->effect = 2;
            return n->fun->result;
        }
    }
    n->sym = NULL;
    if (is_a_set(t)) {
        check_plain(&n->b);
        error(n->at, "a set has no places to look into with [ ]; ask with 'in'");
        return &t_error;
    }
    if (t->kind == T_MAP) {
        check_as(&n->b, t->a, "the key");
        return real_type(t->b);
    }
    place = check_plain(&n->b);
    convert(&n->b, &t_int, "the place");
    if (t->kind == T_TEXT) {
        return t;
    }
    if (t->kind == T_LIST || t->kind == T_POINTER) {
        return real_type(t->a);
    }
    if (is_whole(t)) {
        if (n->b->kind == N_INT && (n->b->value < 0 || n->b->value > 17)) {
            error(n->at, "a number has the trits 0 to 17");
        }
        return &t_trit;
    }
    if (t->kind == T_TUPLE) {
        struct types *l = t->list;
        int i = n->b->kind == N_INT ? n->b->value : -1;
        while (l && i > 0) {
            l = l->next;
            i--;
        }
        if (l == NULL || i < 0) {
            error(n->at, "the place in %t has to be a number that is known here, from 0 on", t);
            return &t_error;
        }
        return real_type(l->type);
    }
    if (t->kind != T_ERROR && place->kind != T_ERROR) {
        if (t->kind == T_MAYBE) {
            error(n->at, "this may be nothing, so [ ] has to wait: ask 'is nothing' first, or write ?? and another value");
        } else {
            error(n->at, "%t has no places to look into with [ ]", t);
        }
    }
    return &t_error;
}

static struct type *check_text(struct node *n)
{
    for (struct node *part = n->a; part; part = part->next) {
        part->type = &t_text;
        if (part->kind == N_FORMAT) {
            struct type *t = check_plain(&part->a);
            if (!known(t) && t->kind != T_ERROR) {
                if (t->kind == T_LIST || t->kind == T_MAP) {
                    same(t->kind == T_LIST ? t->a : t->b, &t_int);         /* an empty list: any type will do */
                    same(t->a, &t_int);
                }
            }
            if (t->kind == T_NOTHING) {
                part->a->type = maybe_of(&t_text);
            }
            if (part->high >= 0 && t->kind != T_REAL && t->kind != T_DECIMAL && t->kind != T_ERROR) {
                if (is_whole(t)) {
                    convert(&part->a, &t_real, "");
                } else {
                    error(part->at, "places behind the point are for numbers, not for %t", t);
                }
            }
            part->effect = part->a->effect;
            n->effect = n->effect > part->effect ? n->effect : part->effect;
        }
    }
    n->effect = n->effect ? n->effect : 1;
    return &t_text;
}

/* --- function values --- */

static struct type *check_fn(struct node *n, struct type *want)
{
    struct fun *f = fun_new(F_VALUE, NULL, n);
    struct types *w = want && want->kind == T_FN ? want->list : NULL;
    struct type *t;
    f->outer = here;
    f->class = inside;
    f->called_at = n->at;
    for (struct node *a = n->a; a; a = a->next) {
        if (a->a) {
            f->args = types_add(f->args, type_from(a->a));
        } else if (w && known(w->type)) {
            f->args = types_add(f->args, w->type);
        } else {
            error(a->at, "%n needs a type here: fn(%n: int)", a->name, a->name);
            f->args = types_add(f->args, &t_error);
        }
        if (a->b) {
            error(a->at, "the arguments of fn have no values of their own");
        }
        w = w ? w->next : NULL;
    }
    if (n->c) {
        f->result = type_from(n->c);
    } else if (want && want->kind == T_FN && is_settled(want->b)) {
        f->result = want->b;
    } else {
        f->open = 1;
    }
    loose += n->high != 0;
    check_fun(f);
    loose -= n->high != 0;
    if (here && here->kind != F_PROGRAM) {
        note_use(NULL, f, n->at, 0);
    }
    n->fun = f;
    n->effect = 1;
    t = type_new(T_FN, NULL, f->result);
    t->list = f->args;
    return t;
}

/* What a loop over a value of this type gives. */
struct type *item_type(struct type *t)
{
    switch (t->kind) {
    case T_RANGE: return &t_int;
    case T_LIST: return real_type(t->a);
    case T_MAP: return real_type(t->a);
    case T_SERIES: return real_type(t->a);
    case T_TEXT: return &t_text;
    }
    return NULL;
}

/* [value for x in list where ... sort by ...] becomes a function of its own that is called on the spot. */
struct type *check_each(struct node *n, struct type *want)
{
    struct fun *f = fun_new(F_EACH, NULL, n);
    struct sym *mark;
    struct type *t;
    struct fun *outer = here;
    f->outer = here;
    f->class = inside;
    f->state = 1;
    here = f;                              /* the list or range is worked out in there, too, so its names have to go along */
    t = check_source(&n->b);
    f->tried |= t->kind == T_SERIES;       /* its end is seen to, whatever happens */
    mark = scope_mark();
    declare_loop(n, t);
    if (n->c) {
        check_condition(&n->c, "'where'");
        learn(n->c, 1);
    }
    if (n->d) {
        struct type *key = check_plain(&n->d);
        if (!comparable(key) && key->kind != T_ERROR) {
            error(n->d->at, "'sort by' needs values that have an order, found %t", key);
        }
    }
    if (want && want->kind == T_LIST && is_settled(want->a)) {
        check_as(&n->a, want->a, "an item of this list");
        t = want->a;
    } else {
        t = check_plain(&n->a);
    }
    scope_end(mark);
    here = outer;
    f->state = 2;
    if (here->kind != F_PROGRAM) {
        note_use(NULL, f, n->at, 0);
    }
    n->fun = f;
    n->effect = n->a->effect > 1 || n->c && n->c->effect > 1 || n->b->effect > 1 ? 2 : 1;
    f->result = list_of(t);
    return f->result;
}

/* --- everything --- */

static struct type *check_is(struct node *n)
{
    struct type *t = check_plain(&n->a);
    struct sym *s;
    if (n->name == NULL) {
        if (t->kind != T_MAYBE && t->kind != T_ERROR && !in_watch(FN_TEST)) {
            error(n->at, "%t is never nothing; only a type with ? can be", t);
        }
        return &t_truth;
    }
    s = find(n->name);
    if (s == NULL || s->kind != S_CLASS) {
        error(n->at, "a class is needed behind 'is', and %n is none", n->name);
        return &t_truth;
    }
    if (s->class->kind == C_GENERIC) {
        error(n->at, "'is' cannot ask for %n, which is a class for any type; a child of it with a name of its own can be asked for", n->name);
        return &t_truth;
    }
    n->sym = s;
    if (t->kind == T_MAYBE) {
        t = real_type(t->a);
    }
    if (t->kind != T_OBJECT && t->kind != T_ERROR) {
        error(n->at, "only objects are asked with 'is', found %t", t);
    } else if (t->kind == T_OBJECT && t->class->kind == C_CLASS && s->class->kind == C_CLASS && !is_child(s->class, t->class) && !is_child(t->class, s->class)) {
        error(n->at, "%t can never be %n: %n is no child of it", t, n->name, n->name);
    }
    return &t_truth;
}

/* a?.b.c(): b is worked out on what a is, when it is something. */
static struct type *check_safe(struct node *n)
{
    struct type *t = check_plain(&n->a);
    if (t->kind != T_MAYBE) {
        if (t->kind != T_ERROR) {
            error(n->at, "%t is never nothing: write . instead of ?.", t);
        }
        n->d->type = t;
        check(&n->b, NULL);
        return &t_error;
    }
    n->d->type = real_type(t->a);
    t = check(&n->b, NULL);
    if (t->kind == T_NONE || t->kind == T_ERROR) {
        return t;
    }
    t = maybe_of(t);
    convert(&n->b, t, "");
    return t;
}

/* p with (x: 5): a new one with other values in some fields. */
static struct type *check_with(struct node *n)
{
    struct type *t = check_plain(&n->a);
    struct node **last = &n->d;
    n->d = NULL;
    n->effect = 1;
    if (t->kind != T_OBJECT && t->kind != T_PACKED || t->class->kind == C_ROLE || t->class->kind == C_CHOICE) {
        if (t->kind != T_ERROR) {
            error(n->at, "'with' makes a copy of an object of a class, and this is %t", t);
        }
        return &t_error;
    }
    for (struct node *a = n->b; a; a = a->next) {
        struct sym *s = a->kind == N_NAMED ? member(t->class, a->name) : NULL;
        struct node *one = get(sizeof(struct node));
        if (a->kind != N_NAMED) {
            error(a->at, "'with' needs the names of the fields: p with (x: 5)");
            return &t_error;
        }
        if (s == NULL || s->kind != S_FIELD || s->hidden && !(inside && is_child(inside, s->class))) {
            error(a->at, s && s->kind == S_FIELD ? "%n is hidden inside of %n" : "%n is no field of %n", a->name, t->class->name);
            return &t_error;
        }
        one->kind = N_ARG;
        one->at = a->at;
        one->a = a->a;
        one->sym = s;
        check_as(&one->a, t->kind == T_PACKED ? &t_int : field_type(s), s->name->text);
        *last = one;
        last = &one->next;
    }
    return t;
}

static struct type *check_kind(struct node **p, struct type *want)
{
    struct node *n = *p;
    struct type *t;
    struct type *a;
    struct type *b;
    switch (n->kind) {
    case N_INT:
        return &t_int;
    case N_REAL:
        return &t_real;
    case N_DECIMAL:
        return &t_decimal;
    case N_STRING:
        return &t_text;
    case N_TRUTH:
        return &t_truth;
    case N_NOTHING:
        return want && want->kind == T_MAYBE ? want : &t_nothing;
    case N_TEXT:
        return check_text(n);
    case N_NAME:
        return check_name(p, want);
    case N_SELF:
        n->sym = find(name_of("self"));
        if (n->sym == NULL) {
            error(n->at, "'self' is the object of a class, and there is none here");
            return &t_error;
        }
        return n->sym->type;
    case N_SUPER:
        error(n->at, "'super' stands in front of a call: super.area()");
        return &t_error;
    case N_MEMBER:
        return check_member(p);
    case N_INDEX:
        return check_index(n);
    case N_LIST:
        t = check_list(n, want);
        break;
    case N_MAP:
        t = n->op ? check_set(n, want) : check_map(n, want);
        break;
    case N_TUPLE: {
        struct types *w = want && want->kind == T_TUPLE ? want->list : NULL;
        t = type_new(T_TUPLE, NULL, NULL);
        for (struct node **item = &n->a; *item; item = &(*item)->next) {
            if (w) {
                check_as(item, w->type, "a part of this pair");
                a = w->type;
                w = w->next;
            } else {
                a = check_plain(item);
            }
            t->list = types_add(t->list, a);
        }
        break;
    }
    case N_ROW:
    case N_CALL:
        return check_call(p, want);
    case N_BINARY:
        return check_binary(p, want);
    case N_UNARY:
        return check_unary(n);
    case N_ADDRESS:
        return check_address(n);
    case N_AND:
    case N_OR: {
        struct know *k;
        check_condition(&n->a, n->kind == N_AND ? "'and'" : "'or'");
        k = know_start();
        learn(n->a, n->kind == N_AND);         /* the right side is only looked at in this case ... */
        check_condition(&n->b, n->kind == N_AND ? "'and'" : "'or'");
        know_end(k, 1);
        return &t_truth;
    }
    case N_NOT:
        check_condition(&n->a, "'not'");
        return &t_truth;
    case N_IS:
        return check_is(n);
    case N_RANGE:
        check_as(&n->a, &t_int, "the beginning of a range");
        check_as(&n->b, &t_int, "the end of a range");
        if (n->c) {
            check_as(&n->c, &t_int, "'by'");
            if (n->c->kind == N_INT && n->c->value == 0) {
                error(n->c->at, "'by 0' never comes to an end");
            }
        }
        return &t_range;
    case N_CHOOSE: {
        struct know *k;
        check_condition(&n->a, "'if'");
        k = know_start();
        learn(n->a, 1);
        a = check(&n->b, want);
        know_end(k, 1);
        learn(n->a, 0);
        b = check(&n->c, want ? want : a);
        know_end(k, 1);
        t = common(a, b);
        if (t == NULL || t->kind == T_NONE) {
            error(n->at, "both values of this 'if' need one type, found %t and %t", a, b);
            return &t_error;
        }
        convert(&n->b, t, "this value");
        convert(&n->c, t, "this value");
        return t;
    }
    case N_SYSTEM:
        return check_system(n);
    case N_WAIT:
        n->effect = 2;
        check_wait(n);
        return n->op ? &t_none : &t_truth;
    case N_ASK:
        check_as(&n->a, &t_text, "'ask'");
        n->effect = 2;
        return &t_text;
    case N_SAFE:
        return check_safe(n);
    case N_WITH:
        return check_with(n);
    case N_TEMP:
        return n->type;
    case N_FN:
        return check_fn(n, want);
    case N_EACH:
        return check_each(n, want);
    case N_MATCH:
        return check_match(n, want, 1);
    default:
        error(n->at, "a value is needed here");
        return &t_error;
    }
    /* A list, a map or a pair: a new one each time. */
    n->effect = 1;
    for (struct node *item = n->a; item; item = item->next) {
        if (item->effect == 2) {
            n->effect = 2;
        }
    }
    return t;
}

static int strongest(struct node *a, int effect)
{
    return a && a->effect > effect ? a->effect : effect;
}

struct type *check(struct node **p, struct type *want)
{
    struct node *n;
    struct type *t;
    int welcome = series_welcome;
    series_welcome = 0;
    while ((*p)->kind == N_CONVERT) {
        *p = (*p)->a;                      /* from an earlier check with other types */
    }
    look_at_stack();
    n = *p;
    n->effect = 0;
    n->sym = NULL;
    if (want) {
        want = real_type(want);
        if (want->kind == T_MAYBE && n->kind != N_NOTHING && n->kind != N_CHOOSE && n->kind != N_MATCH) {
            want = real_type(want->a);
        }
    }
    t = real_type(check_kind(p, want));
    n = *p;
    if (t->kind == T_SERIES && !welcome) {
        error(n->at, "a series stands behind 'in': for x in f(...); all its values together are [x for x in f(...)]");
        t = &t_error;
    }
    n->type = t;
    if (n->kind != N_FN && n->kind != N_EACH && n->kind != N_LIST && n->kind != N_MAP && n->kind != N_TUPLE && n->kind != N_TEXT) {
        n->effect = strongest(n->a, strongest(n->b, strongest(n->c, n->effect)));
    }
    return t;
}

/* --- what a condition tells --- */

static void now_is(struct node *n, struct type *t)
{
    if (n->kind == N_CONVERT) {
        n = n->a;
    }
    if (n->kind == N_NAME && n->sym && n->sym->kind == S_VAR && n->sym->type && !n->sym->boxed && !n->sym->from && can_learn(n->sym)) {
        n->sym->now = t;
    }
}

static struct type *declared(struct node *n)
{
    if (n->kind == N_CONVERT) {
        n = n->a;
    }
    return n->kind == N_NAME && n->sym && n->sym->now ? real_type(n->sym->now) : &t_error;
}

void learn(struct node *n, int holds)
{
    switch (n->kind) {
    case N_NOT:
        if (!holds) {
            if (n->a->kind == N_IS) {
                learn(n->a, 1);            /* "is" is never maybe */
            }
        } else {
            learn(n->a, 0);
        }
        return;
    case N_AND:
        if (holds) {
            learn(n->a, 1);
            learn(n->b, 1);
        }
        return;
    case N_OR:
        if (!holds) {
            learn(n->a, 0);
            learn(n->b, 0);
        }
        return;
    case N_IS:
        if (n->name && holds && n->sym) {
            now_is(n->a, object_of(n->sym->class));
        } else if (n->name == NULL && !holds && declared(n->a)->kind == T_MAYBE) {
            now_is(n->a, real_type(declared(n->a)->a));
        }
        return;
    case N_BINARY:
        /* A comparison that is yes: on neither side was nothing. */
        if (holds && n->op >= K_EQ && n->op <= K_GE) {
            if (declared(n->a)->kind == T_MAYBE) {
                now_is(n->a, real_type(declared(n->a)->a));
            }
            if (declared(n->b)->kind == T_MAYBE) {
                now_is(n->b, real_type(declared(n->b)->a));
            }
        }
    }
}
