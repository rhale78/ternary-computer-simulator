/* flow.c - checks statements, functions and the program as a whole. */
#include "tct.h"

static int at_top;                     /* outside of all blocks: variables belong to the program */

/* --- what a block does at its end --- */

static int has_break(struct node *s)
{
    for (; s; s = s->next) {
        switch (s->kind) {
        case N_BREAK:
            return 1;
        case N_IF:
            for (struct node *arm = s->a; arm; arm = arm->next) {
                if (has_break(arm->b)) {
                    return 1;
                }
            }
            if (has_break(s->c) || has_break(s->d)) {
                return 1;
            }
            break;
        case N_MATCH:
            for (struct node *arm = s->b; arm; arm = arm->next) {
                if (has_break(arm->b)) {
                    return 1;
                }
            }
            break;
        case N_TRY:
            if (s->op == 2) {
                for (struct node *arm = s->b; arm; arm = arm->next) {
                    if (has_break(arm->b)) {
                        return 1;
                    }
                }
            }
            if (has_break(s->a) || s->op < 2 && has_break(s->b) || has_break(s->c)) {
                return 1;
            }
        }
    }
    return 0;
}

/* 1 when nothing goes on behind these statements: return, fail, stop, break or continue on every way. */
int always_leaves(struct node *s)
{
    if (s == NULL) {
        return 0;
    }
    while (s->next) {
        s = s->next;
    }
    switch (s->kind) {
    case N_RETURN: case N_FAIL: case N_BREAK: case N_CONTINUE: case N_STOP: case N_RETRY:
        return 1;
    case N_IF:
        for (struct node *arm = s->a; arm; arm = arm->next) {
            if (!always_leaves(arm->b)) {
                return 0;
            }
        }
        return always_leaves(s->d) && (s->c == NULL || always_leaves(s->c));
    case N_MATCH:
        for (struct node *arm = s->b; arm; arm = arm->next) {
            if (!always_leaves(arm->b)) {
                return 0;
            }
        }
        return s->value;
    case N_TRY:
        if (s->op == 2) {                  /* one of the reactions may end, and then it goes on behind the block */
            for (struct node *arm = s->b; arm; arm = arm->next) {
                if (!s->value && !always_leaves(arm->b)) {
                    return 0;
                }
            }
            return always_leaves(s->a);
        }
        return always_leaves(s->c) || always_leaves(s->a) && (s->b == NULL || always_leaves(s->b));
    case N_WHILE:
        return s->a->kind == N_TRUTH && s->a->value == 1 && !has_break(s->b);
    }
    return 0;
}

/* --- variables --- */

/* What is known of a variable that has just got a value of this type. */
static void now_has(struct sym *s, struct type *value)
{
    s->now = s->type;
    if (!s->boxed && can_learn(s) && s->type->kind == T_MAYBE && value->kind != T_MAYBE && value->kind != T_NOTHING
        && value->kind != T_ERROR) {
        s->now = real_type(s->type->a);
    }
}

/* The type of a new variable from its value. */
struct type *variable_type(struct node **p, struct name *name)
{
    struct type *t = check_plain(p);
    if (t->kind == T_NOTHING) {
        error((*p)->at, "nothing does not say what else %n can be; write its type: %n: text? = nothing", name, name);
        return &t_error;
    }
    if (t->kind == T_RANGE) {
        t = list_of(&t_int);
        convert(p, t, "a variable");
    }
    return t;
}

int block_depth;

int at_program_level(void)
{
    return at_top;
}

struct sym *new_variable(struct node *n, struct name *name, struct type *t, int constant)
{
    struct sym *s;
    if (at_top) {
        s = name->sym;                 /* declared before anything was checked, see check_program */
        s->type = t;
        s->now = t;
        s->time = ++clock_now;
        return s;
    }
    s = declare_variable(name, t, constant, n->at);
    s->depth = block_depth;
    s->tree = n;
    return s;
}

static void check_var(struct node *n)
{
    struct type *t;
    char what[90];
    if (n->b) {
        t = type_from(n->b);
        sprintf(what, "%s", n->name->text);
        check_as(&n->a, t, what);
    } else {
        t = variable_type(&n->a, n->name);
    }
    n->type = t;
    n->sym = new_variable(n, n->name, t, n->op != K_VAR);
    now_has(n->sym, n->a->kind == N_CONVERT ? real_type(n->a->a->type) : real_type(n->a->type));
}

static void check_unpack(struct node *n)
{
    struct type *t = check_plain(&n->a);
    struct types *l = t->list;
    if (t->kind != T_TUPLE && t->kind != T_ERROR) {
        error(n->at, "several names need several values: (1, 2), found %t", t);
    }
    for (struct node *name = n->e; name; name = name->next) {
        if (t->kind == T_TUPLE && l == NULL) {
            error(n->at, "there are more names than values in %t", t);
        }
        name->type = l ? real_type(l->type) : &t_error;
        name->sym = new_variable(name, name->name, name->type, n->op != K_VAR);
        l = l ? l->next : NULL;
    }
    if (l) {
        error(n->at, "there are fewer names than values in %t", t);
    }
}

void declare_loop(struct node *n, struct type *t)
{
    struct type *item = item_type(t);
    struct node *name = n->e;
    if (item == NULL) {
        if (t->kind != T_ERROR) {
            error(n->b->at, t->kind == T_MAYBE ? "this may be nothing; ask 'is nothing' first"
                  : is_whole(t) ? "a loop goes over a range, a list, a map or a text, not over %t; write 1..n" :
                  "a loop goes over a range, a list, a map or a text, not over %t", t);
        }
        item = &t_error;
    }
    if (name->next == NULL) {
        name->type = item;
        name->sym = declare_variable(name->name, item, 1, name->at);
        return;
    }
    if (is_a_set(t)) {
        error(name->at, "a set gives one value each time, not several: %t", item);
    } else if (t->kind == T_MAP) {
        name->type = item;
        name->next->type = real_type(t->b);
        if (name->next->next) {
            error(name->at, "a map gives two values: for (key, value) in map");
        }
    } else {
        struct types *l = item->kind == T_TUPLE ? item->list : NULL;
        if (l == NULL && item->kind != T_ERROR) {
            error(name->at, "there is one value each time, not several: %t", item);
        }
        for (struct node *x = name; x; x = x->next) {
            x->type = l ? real_type(l->type) : &t_error;
            if (l) {
                l = l->next;
                if (l == NULL && x->next || l && x->next == NULL) {
                    error(name->at, "the number of names does not fit to %t", item);
                }
            }
        }
    }
    for (struct node *x = name; x; x = x->next) {
        x->sym = declare_variable(x->name, x->type ? x->type : &t_error, 1, x->at);
    }
}

/* --- assignments --- */

/* Can this get a new value? Says why not. */
static void check_target(struct node *n)
{
    struct sym *s = n->sym;
    switch (n->kind) {
    case N_CALL:
        if (n->a && n->a->kind == N_NAME && n->a->op == K_LIVE) {
            error(n->at, "%n is live: it follows other values, and nobody else can change it", n->a->name);
            return;
        }
        break;
    case N_NAME:
        if (s && s->kind == S_VAR && s->constant) {
            struct sym *first = s;
            while (first->from) {
                first = first->from;
            }
            if (first->tree && first->tree->kind == N_PARAM) {
                error(n->at, "%n is an argument and does not change; make a variable from it: var y = %n", n->name, n->name);
            } else if (first->tree) {
                error(n->at, "%n was made with 'let' in line %d and does not change; 'var' makes one that does", n->name,
                      LINE_OF(first->at));
            } else {
                error(n->at, "%n belongs to the loop or pattern in line %d and does not change", n->name, LINE_OF(first->at));
            }
        }
        if (s && s->from && here->kind == F_EACH) {
            error(n->at, "%n cannot change here", n->name);
        }
        return;
    case N_MEMBER:
        if (n->a->type->kind == T_PACKED) {
            check_target(n->a);
            return;
        }
        if (n->a->type->kind == T_POINTER) {
            if (strcmp(n->name->text, "value") != 0) {
                error(n->at, "%n is only read; p += 1 lets the pointer show to the next place", n->name);
            }
            return;
        }
        if (s && s->constant && n->a->type->kind == T_STRUCT) {
            error(n->at, "%n is a part of the struct and gets no other value as a whole; set what is in it", n->name);
        } else if (s && s->kind == S_PROP) {
            error(n->at, "%n is a property and is only read", n->name);
        } else if (s && s->constant && !(here->kind == F_NEW && here->class == s->class && n->a->kind == N_SELF)) {
            error(n->at, "%n was made with 'let' and gets its value only in 'new'", n->name);
        } else if (s == NULL && n->type->kind != T_ERROR) {
            error(n->at, "the length does not change this way; use add, remove or clear");
        }
        return;
    case N_INDEX:
        if (n->b->kind == N_RANGE) {
            error(n->at, "a part cannot get a new value; set the places one by one");
        } else if (n->a->type->kind == T_TEXT) {
            error(n->at, "a text cannot be changed; make a new one");
        } else if (n->a->type->kind == T_TUPLE) {
            error(n->at, "the parts of a pair cannot be changed; make a new one");
        } else if (n->fun) {
            error(n->at, "%t says what [ ] reads, but not what it writes", n->a->type);
        } else if (is_whole(n->a->type)) {
            check_target(n->a);
        }
        return;
    case N_SYSTEM:
        if (!system_target(n)) {
            error(n->at, "this belongs to the system and is only read");
        }
        return;
    case N_TUPLE:
        for (struct node *part = n->a; part; part = part->next) {
            check_target(part);
        }
        return;
    }
    if (n->type->kind != T_ERROR) {
        error(n->at, "only a variable, a field or a place in a list or map gets a new value");
    }
}

static const char *target_name(struct node *n)
{
    static char text[90];
    if (n->kind == N_NAME || n->kind == N_MEMBER) {
        return n->name->text;
    }
    if (n->kind == N_INDEX) {
        strcpy(text, "this place");
        return text;
    }
    return "the left side";
}

static void check_assign(struct node *n)
{
    struct type *t;
    struct type *value;
    struct sym *s = n->a->kind == N_NAME ? find(n->a->name) : NULL;
    struct type *known_now = NULL;
    if (s && s->kind == S_VAR && s->type) {
        /* What is known of the variable does not limit what it gets, but it holds for the value: at = at.next */
        known_now = s->now;
        s->now = s->type;
    }
    t = check(&n->a, NULL);
    check_target(n->a);
    if (known_now && n->op == 0) {
        s->now = known_now;
    }
    if (t->kind == T_ERROR) {
        check(&n->b, NULL);
        return;
    }
    if (n->op) {
        if (n->c == NULL) {
            n->c = get(sizeof(struct node));
            n->c->kind = N_BINARY;
            n->c->at = n->at;
        }
        n->c->op = n->op;
        n->c->a = n->a;
        n->c->b = n->b;
        value = check(&n->c, t);
        n->b = n->c->b;
        if (value->kind == T_INT && (t->kind == T_TRYTE || t->kind == T_TRIT)) {
            struct node *c = get(sizeof(struct node));     /* it has to fit; the program looks */
            c->kind = N_CONVERT;
            c->at = n->at;
            c->a = n->c;
            c->type = t;
            n->d = c;
            return;
        }
        convert(&n->c, t, target_name(n->a));
        n->d = n->c;
        while (n->c->kind == N_CONVERT) {
            n->c = n->c->a;
        }
        return;
    }
    n->d = NULL;
    check_as(&n->b, t, target_name(n->a));
    if (n->a->kind == N_NAME && n->a->sym && n->a->sym->type) {
        now_has(n->a->sym, n->b->kind == N_CONVERT ? real_type(n->b->a->type) : real_type(n->b->type));
    }
}

/* --- match --- */

static int same_value(struct node *a, struct node *b)
{
    if (a->kind != b->kind) {
        return 0;
    }
    switch (a->kind) {
    case N_INT: case N_SIGN: case N_TRUTH: case N_REAL:
        return a->value == b->value;
    case N_DECIMAL:
        return a->value == b->value && a->high == b->high;
    case N_STRING:
        return a->value == b->value && memcmp(a->text, b->text, a->value) == 0;
    case N_NOTHING:
        return 1;
    case N_IS:
        return a->name == b->name;
    }
    return 0;
}

static void check_pattern(struct node **p, struct type *t, struct node *arm)
{
    struct node *n = *p;
    struct type *plain = t->kind == T_MAYBE ? real_type(t->a) : t;
    if (t->kind == T_ERROR && n->kind != N_IS && n->kind != N_TRITS) {
        return;
    }
    switch (n->kind) {
    case N_ELSE:
        return;
    case N_SIGN:
        if (!is_number(plain) && plain->kind != T_ERROR) {
            error(n->at, "%s is an arm for numbers and trits, found %t", n->value > 0 ? "+" : "-", t);
        }
        return;
    case N_NOTHING:
        if (t->kind != T_MAYBE) {
            error(n->at, "%t is never nothing", t);
        }
        n->type = &t_nothing;
        return;
    case N_TRITS:
        if (!is_whole(plain) && plain->kind != T_ERROR) {
            error(n->at, "a pattern of trits needs a whole number, found %t", t);
        }
        for (struct node *b = n->a; b; b = b->next) {
            b->type = &t_int;
            b->sym = declare_variable(b->name, &t_int, 1, b->at);
        }
        if (n->a && (n->next || n != arm->a)) {
            error(n->at, "a pattern with names stands alone in its arm");
        }
        return;
    case N_IS: {
        struct sym *s = find(n->name);
        if (s == NULL || s->kind != S_CLASS) {
            error(n->at, "a class is needed behind 'is', and %n is none", n->name);
        } else if (plain->kind != T_OBJECT) {
            if (plain->kind != T_ERROR) {
                error(n->at, "only objects are asked with 'is', found %t", t);
            }
        } else if (plain->class->kind == C_CLASS && s->class->kind == C_CLASS && !is_child(s->class, plain->class) && !is_child(plain->class, s->class)) {
            error(n->at, "%t can never be %n: %n is no child of it", plain, n->name, n->name);
        }
        n->sym = s;
        if (n->a) {
            struct sym *field = s && s->kind == S_CLASS && s->class->kind == C_CASE ? s->class->members : NULL;
            if (n->next || n != arm->a) {
                error(n->at, "an arm that gives names stands alone");
            }
            if (s && s->kind == S_CLASS && s->class->kind != C_CASE) {
                error(n->at, "only the cases of a choice are taken apart; write is %n x, and then x.name", n->name);
            }
            for (struct node *x = n->a; x; x = x->next) {
                x->sym = NULL;
                if (strcmp(x->name->text, "_") != 0) {
                    x->sym = declare_variable(x->name, field ? field_type(field) : &t_error, 1, x->at);
                }
                if (field == NULL && s && s->kind == S_CLASS && s->class->kind == C_CASE) {
                    error(n->at, "%n has fewer fields than there are names", n->name);
                    break;
                }
                field = field ? field->below : NULL;
            }
            if (field) {
                error(n->at, "%n has more fields than there are names; _ stands for one that is not needed", n->name);
            }
        }
        if (n->b) {
            struct type *object = s && s->kind == S_CLASS ? object_of(s->class) : &t_error;
            if (n->next || n != arm->a) {
                error(n->at, "an arm that gives a name stands alone");
            }
            n->b->type = object;
            n->b->sym = declare_variable(n->b->name, object, 1, n->b->at);
        }
        return;
    }
    case N_RANGE:
        if (!is_number(plain)) {
            error(n->at, "a range is an arm for numbers, found %t", t);
            return;
        }
        check_as(&n->a, plain, "the beginning of the range");
        check_as(&n->b, plain, "the end of the range");
        return;
    }
    check_as(p, plain, "this arm");
}

/* Is there an arm for every case of the choice? Says which one is missing. */
static int covers_choice(struct node *n, struct type *t)
{
    struct type *plain = t->kind == T_MAYBE ? real_type(t->a) : t;
    char missing[120];
    int count = 0;
    int nothing = t->kind != T_MAYBE;
    if (plain->kind != T_OBJECT || plain->class->kind != C_CHOICE) {
        return 0;
    }
    for (struct node *arm = n->b; arm; arm = arm->next) {
        if (arm->c == NULL && arm->a && arm->a->kind == N_ELSE) {
            return 1;
        }
        nothing |= arm->a && arm->a->kind == N_NOTHING;
    }
    missing[0] = 0;
    for (struct classes *one = plain->class->children; one; one = one->next) {
        int there = 0;
        for (struct node *arm = n->b; arm; arm = arm->next) {
            for (struct node *p = arm->a; p && arm->c == NULL; p = p->next) {
                there |= p->kind == N_IS && p->sym && p->sym->kind == S_CLASS
                    && (p->sym->class == one->class || p->sym->class == plain->class);
            }
        }
        if (!there) {
            strlcat(missing, count++ ? ", " : "", sizeof(missing));
            strlcat(missing, one->class->name->text, sizeof(missing));
        }
    }
    if (!nothing) {
        strlcat(missing, count++ ? ", nothing" : "nothing", sizeof(missing));
    }
    if (count) {
        error(n->at, "this match has no arm for %s; add one, or 'else'", missing);
    }
    return 1;
}

struct type *check_match(struct node *n, struct type *want, int as_value)
{
    struct type *t = check_plain(&n->a);
    struct type *result = NULL;
    struct sym *subject = n->a->kind == N_NAME && n->a->sym && n->a->sym->kind == S_VAR && !n->a->sym->boxed && !n->a->sym->from
        ? n->a->sym : NULL;
    struct know *k = know_start();
    int seen = 0;                          /* 1 -, 3 0, 9 + */
    int full = 0;
    if (n->a->kind == N_INT) {
        error(n->a->at, "a number is always the same; match needs something that can differ");
    }
    for (struct node *arm = n->b; arm; arm = arm->next) {
        struct sym *mark = scope_mark();
        if (full) {
            error(arm->at, "no value comes to this arm: the arms above take all of them");
            full = 0;
        }
        for (struct node **p = &arm->a; *p; p = &(*p)->next) {
            struct node *one;
            check_pattern(p, t, arm);
            one = (*p)->kind == N_CONVERT ? (*p)->a : *p;
            for (struct node *before = n->b; before != arm->next; before = before->next) {
                if (before->c) {
                    continue;
                }
                for (struct node *q = before->a; q && q != *p; q = q->next) {
                    if (same_value(q->kind == N_CONVERT ? q->a : q, one)) {
                        error(one->at, "this arm is there already, in line %d", LINE_OF(q->at));
                    }
                }
                if (before == arm) {
                    break;
                }
            }
            if (arm->c == NULL) {
                int value = one->kind == N_SIGN || one->kind == N_TRUTH || one->kind == N_INT ? one->value : 5;
                full |= one->kind == N_ELSE;
                if (value >= -1 && value <= 1 && (one->kind != N_INT || value == 0 || t->kind == T_TRIT)) {
                    seen |= value < 0 ? 0t1 : value > 0 ? 0t100 : 0t10;
                }
            }
        }
        if (seen == 0t111) {
            full = 1;
        }
        if (arm->c) {
            check_condition(&arm->c, "'where'");
            learn(arm->c, 1);
        }
        if (as_value) {
            struct type *v = check(&arm->b, want ? want : result);
            struct type *both = result ? common(result, v) : v;
            if (v->kind == T_NONE) {
                both = check_plain(&arm->b);
            }
            if (both == NULL) {
                error(arm->b->at, "the arms of a match with a value need one type: %t and %t do not fit together", result, v);
                both = &t_error;
            }
            result = both;
            know_end(k, 1);
        } else {
            check_block(arm->b);
            know_end(k, always_leaves(arm->b));
        }
        scope_end(mark);
        if (subject && arm->a && arm->a->kind == N_NOTHING && arm->a->next == NULL && arm->c == NULL && subject->now->kind == T_MAYBE
            && can_learn(subject)) {
            subject->now = real_type(subject->now->a);     /* in all other arms it is something */
            know_set(k, subject);
        }
    }
    full |= covers_choice(n, t);
    if (!full && t->kind != T_ERROR) {
        know_end(k, 0);                    /* none of the arms */
    }
    know_join(k);
    n->value = full;
    if (as_value) {
        if (!full && t->kind != T_ERROR) {
            error(n->at, "this match does not give a value in every case; add an arm 'else'");
        }
        if (result == NULL) {
            error(n->at, "this match has no arms");
            return &t_error;
        }
        for (struct node *arm = n->b; arm; arm = arm->next) {
            convert(&arm->b, result, "this arm");
        }
        return result;
    }
    return &t_none;
}

/* --- statements --- */

static void check_if(struct node *n)
{
    struct know *k = know_start();
    int k_leaves = 0;
    for (struct node *arm = n->a; arm; arm = arm->next) {
        check_condition(&arm->a, "'if'");
        learn(arm->a, 1);
        check_block(arm->b);
        k_leaves = always_leaves(arm->b);
        know_end(k, k_leaves);
        learn(arm->a, 0);
        know_begin(k);                     /* the next ways begin with what this condition has told */
    }
    if (n->c) {
        check_block(n->c);
        know_end(k, always_leaves(n->c));
    }
    if (n->d) {
        check_block(n->d);
        know_end(k, always_leaves(n->d));
    } else {
        know_end(k, 0);
    }
    know_join(k);
}

static void check_loop(struct node *n)
{
    struct know *k;
    struct sym *mark = scope_mark();
    if (n->kind == N_FOR) {
        struct type *t = check_source(&n->b);
        here->tried |= t->kind == T_SERIES;                /* its end is seen to, whatever happens */
        forget_now();
        k = know_start();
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
    } else {
        forget_now();                     /* what the end of the loop does with a variable is not known yet */
        k = know_start();
        check_condition(&n->a, "'while'");
        learn(n->a, 1);
    }
    here->loops++;
    check_block(n->kind == N_FOR ? n->a : n->b);
    here->loops--;
    know_end(k, 1);
    know_join(k);
    scope_end(mark);
    forget_now();
}

static const char *no_yield;           /* where it stands, when no yield can stand there */

static void check_yield(struct node *n)
{
    struct type *t;
    struct type *before = here->result;
    if (!here->series) {
        check(&n->a, NULL);
        if (here->kind == F_PROGRAM) {
            error(n->at, "'yield' stands in a function, which gives a series then");
        } else {
            error(n->at, "'yield' belongs into a 'fun'; %s gives no series", here->kind == F_NEW ? "'new'" : here->kind == F_PROP ? "a property"
                  : here->tree->high == FN_REACTION ? "a reaction" : "a function value");
        }
        return;
    }
    if (no_yield) {
        error(n->at, "'yield' cannot stand in %s", no_yield);
    }
    if (before && before->kind == T_ERROR) {
        check(&n->a, NULL);
    } else if (before && !here->open) {
        check_as(&n->a, before->a, "'yield'");
    } else {
        t = check_plain(&n->a);
        if (t->kind == T_RANGE) {
            t = list_of(&t_int);
            convert(&n->a, t, "'yield'");
        }
        if (before) {
            struct type *both = common(before->a, t);
            if (both == NULL) {
                error(n->at, "this function has given %t before, and now it gives %t", before->a, t);
                here->result = &t_error;
                return;
            }
            t = both;
        }
        here->result = series_of(t);
    }
    forget_globals();                      /* whoever uses the series does something else before it goes on */
}

static void check_return(struct node *n)
{
    struct type *t;
    if (n->text) {
        check_condition(&n->a, n->text);
        here->result = &t_truth;
        return;
    }
    if (n->a && here->tree && here->tree->kind == N_FN && here->tree->high == FN_REACTION) {
        check(&n->a, NULL);
        error(n->at, "a reaction gives no value to anybody; 'return' alone ends it");
        return;
    }
    if (here->kind == F_PROGRAM) {
        error(n->at, "'return' stands in a function; 'stop' ends the program");
        return;
    }
    if (here->series) {
        if (n->a) {
            check(&n->a, NULL);
            error(n->at, "this function gives a series: 'yield' gives a value, and 'return' alone ends it");
        }
        return;
    }
    if (n->a == NULL) {
        if (here->result && here->result->kind != T_NONE && here->result->kind != T_ERROR) {
            error(n->at, "'return' needs a value of type %t here", here->result);
        }
        here->result = here->result ? here->result : &t_none;
        return;
    }
    if (n->op && (here->result == NULL || here->result->kind == T_NONE)) {
        t = check(&n->a, NULL);            /* fun f() = say_it(): a call without a value will do */
        if (here->result == NULL || t->kind != T_NONE) {
            here->result = here->result && t->kind != T_NONE && here->kind == F_VALUE ? here->result : t;
        }
        return;
    }
    if (here->result && here->result->kind == T_NONE) {
        check(&n->a, NULL);
        error(n->at, "this function gives no value; write its type: -> %t", n->a->type);
        return;
    }
    if (here->result && !here->open) {
        check_as(&n->a, here->result, "'return'");
        return;
    }
    t = check_plain(&n->a);
    if (here->result) {
        struct type *both = common(here->result, t);
        if (both == NULL) {
            error(n->at, "this function has given %t before, and now it gives %t", here->result, t);
            return;
        }
        here->result = both;
        return;
    }
    here->result = t;
}

static void check_statement(struct node *n);

/* Statements in which the function cannot rest between two values. */
static void check_restless(struct node *n, const char *where)
{
    const char *kept = no_yield;
    no_yield = where;
    check_block(n);
    no_yield = kept;
}

static const char at_the_end[] = "'defer' or 'always': they also run when nobody wants another value";

/* on error(e): the statements behind it stand in the same block as before. */
static void check_handlers(struct node *n)
{
    struct sym *mark;
    struct know *k;
    int top = at_top;
    here->tried = 1;
    forget_now();
    for (struct node *arm = n->b; arm; arm = arm->next) {
        mark = scope_mark();
        at_top = 0;
        if (arm->e) {
            arm->e->type = event_of(E_ERROR, NULL);
            arm->e->sym = declare_variable(arm->e->name, arm->e->type, 1, arm->e->at);
        }
        if (arm->a) {
            check_condition(&arm->a, "'where'");
        }
        check_block(arm->b);
        scope_end(mark);
        forget_now();
    }
    at_top = top;
    mark = scope_mark();
    k = know_start();
    for (struct node *s = n->a; s; s = s->next) {
        check_statement(s);
    }
    if (!at_top) {
        scope_end(mark);
    }
    know_end(k, 1);
    forget_now();
}

static void check_try(struct node *n)
{
    struct know *k;
    if (n->op == 2) {
        check_handlers(n);
        return;
    }
    if (n->op) {
        /* defer: what follows it stands in the same block as before */
        struct sym *mark = scope_mark();
        here->tried = 1;
        forget_now();
        if (n->c->kind == N_RETURN || n->c->kind == N_BREAK || n->c->kind == N_CONTINUE) {
            error(n->at, "'defer' does something at the end of the block; it cannot leave it");
        }
        for (struct node *s = n->a; s; s = s->next) {
            check_statement(s);
        }
        if (!at_top) {
            scope_end(mark);
        }
        forget_now();
        {
            int top = at_top;
            check_restless(n->c, at_the_end);
            at_top = top;
        }
        return;
    }
    here->tried = 1;
    forget_now();
    k = know_start();
    if (n->c && n->c->kind == N_APART) {
        check_restless(n->a, "'together': the reactions would wait for whoever uses the series");
    } else {
        check_block(n->a);
    }
    know_end(k, 1);
    if (n->b) {
        struct sym *mark = scope_mark();
        if (n->e->name) {
            n->e->type = &t_text;
            n->e->sym = declare_variable(n->e->name, &t_text, 1, n->e->at);
        }
        check_block(n->b);
        scope_end(mark);
        know_end(k, 1);
    }
    if (n->c) {
        check_restless(n->c, at_the_end);
        know_end(k, 1);
    }
    know_join(k);
    forget_now();
}

static void check_statement(struct node *n)
{
    struct type *t;
    int top = at_top;
    if (n->kind != N_VAR && n->kind != N_UNPACK && n->kind != N_BLOCK && n->kind != N_ON && !(n->kind == N_TRY && n->op)) {
        at_top = 0;
    }
    switch (n->kind) {
    case N_VAR:
        check_var(n);
        break;
    case N_UNPACK:
        check_unpack(n);
        break;
    case N_ASSIGN:
        check_assign(n);
        break;
    case N_SAY:
        for (struct node **p = &n->a; *p; p = &(*p)->next) {
            check_plain(p);
        }
        break;
    case N_IF:
        check_if(n);
        break;
    case N_MATCH:
        check_match(n, NULL, 0);
        break;
    case N_WHILE:
    case N_FOR:
        check_loop(n);
        break;
    case N_BREAK:
    case N_CONTINUE:
        if (here->loops == 0) {
            error(n->at, "'%s' stands in a loop, and there is none around it", n->kind == N_BREAK ? "break" : "continue");
        }
        break;
    case N_RETURN:
        check_return(n);
        break;
    case N_YIELD:
        check_yield(n);
        break;
    case N_TRY:
        check_try(n);
        break;
    case N_TEST:
        if (n->a) {
            check_as(&n->a, &t_text, "'test'");
        }
        break;
    case N_FAIL:
        check_as(&n->a, &t_text, "'fail'");
        break;
    case N_ASSERT:
        check_condition(&n->a, "'assert'");
        learn(n->a, 1);
        break;
    case N_DO:
        t = check(&n->a, NULL);
        if (n->a->kind != N_CALL && n->a->kind != N_ASK && n->a->kind != N_WAIT && n->a->kind != N_SAFE && t->kind != T_ERROR) {
            if (n->a->kind == N_BINARY && n->a->op == K_EQ) {
                error(n->at, "this compares and does nothing with the answer");
            } else {
                error(n->at, "nothing happens with this value; write say in front of it, or give it to a variable");
            }
        }
        break;
    case N_BLOCK:
        for (struct node *s = n->a; s; s = s->next) {
            check_statement(s);
        }
        break;
    case N_ON:
        check_watch(n);
        break;
    case N_ERASE:
        check_erase(n);
        break;
    case N_STOP: case N_RETRY: case N_NONE: case N_LEAVE: case N_TOGETHER: case N_APART: case N_GRAPHICS:
        break;
    default:
        error(n->at, "this has no meaning here");
    }
    if (n->kind == N_ASSIGN || n->kind == N_DO) {
        forget_changed();
    }
    at_top = top;
}

void check_block(struct node *n)
{
    struct sym *mark = scope_mark();
    int top = at_top;
    at_top = 0;
    block_depth++;
    for (; n; n = n->next) {
        check_statement(n);
        if (n->next && n->next->kind != N_NONE
            && (n->kind == N_RETURN || n->kind == N_FAIL || n->kind == N_BREAK || n->kind == N_CONTINUE || n->kind == N_STOP || n->kind == N_RETRY)) {
            error(n->next->at, "nothing comes here: the line above leaves the block");
        }
    }
    block_depth--;
    scope_end(mark);
    at_top = top;
}

/* --- functions --- */

/* Without a return that has a value, a function has no result and may call itself without saying so. With a yield it gives a series. */
int contains(struct node *s, int kind)
{
    for (; s; s = s->next) {
        switch (s->kind) {
        case N_RETURN:
        case N_YIELD:
            if (s->kind == kind && s->a) {
                return 1;
            }
            break;
        case N_IF:
        case N_MATCH:
            for (struct node *arm = s->kind == N_IF ? s->a : s->b; arm; arm = arm->next) {
                if (contains(arm->b, kind)) {
                    return 1;
                }
            }
            if (s->kind == N_IF && (contains(s->c, kind) || contains(s->d, kind))) {
                return 1;
            }
            break;
        case N_WHILE:
            if (contains(s->b, kind)) {
                return 1;
            }
            break;
        case N_FOR: case N_BLOCK:
            if (contains(s->a, kind)) {
                return 1;
            }
            break;
        case N_TRY:
            for (struct node *arm = s->op == 2 ? s->b : NULL; arm; arm = arm->next) {
                if (contains(arm->b, kind)) {
                    return 1;
                }
            }
            if (contains(s->a, kind) || s->op < 2 && contains(s->b, kind) || contains(s->c, kind)) {
                return 1;
            }
        }
    }
    return 0;
}

/* The first return may have given an int, and a later one a real. Now that all are known, they give the same. */
static void returns_as(struct node *s, struct type *t)
{
    for (; s; s = s->next) {
        switch (s->kind) {
        case N_RETURN:
        case N_YIELD:
            if (s->a) {
                convert(&s->a, t, s->kind == N_YIELD ? "'yield'" : "'return'");
            }
            break;
        case N_IF:
        case N_MATCH:
            for (struct node *arm = s->kind == N_IF ? s->a : s->b; arm; arm = arm->next) {
                returns_as(arm->b, t);
            }
            if (s->kind == N_IF) {
                returns_as(s->c, t);
                returns_as(s->d, t);
            }
            break;
        case N_WHILE:
            returns_as(s->b, t);
            break;
        case N_FOR:
            returns_as(s->a, t);
            break;
        case N_TRY:
            returns_as(s->a, t);
            for (struct node *arm = s->op == 2 ? s->b : NULL; arm; arm = arm->next) {
                returns_as(arm->b, t);
            }
            if (s->op < 2) {
                returns_as(s->b, t);
            }
            returns_as(s->c, t);
            break;
        }
    }
}

void check_fun(struct fun *f)
{
    struct fun *outer = here;
    struct class *outer_class = inside;
    struct sym *mark;
    struct types *args = f->args;
    struct node *body = f->tree->b;
    int top = at_top;
    struct know *k = know_start();
    const char *around = no_yield;
    no_yield = NULL;
    at_top = 0;
    if (f->kind == F_VALUE) {
        forget_now();                      /* it runs later: who knows what has changed until then */
    }
    f->state = 1;
    f->loops = 0;
    f->temps = 0;
    f->uses = NULL;
    f->captures = NULL;
    here = f;
    inside = f->class;
    mark = scope_mark();
    if (f->class && f->kind != F_VALUE && f->kind != F_ON) {
        f->self = declare_variable(name_of("self"), object_of(f->class), 1, f->tree->at);
        f->self->tree = f->tree;
    }
    for (struct node *p = f->tree->a; p && args; p = p->next) {
        if (p->kind == N_PARAM) {
            p->sym = declare_variable(p->name, args->type, 1, p->at);
            p->sym->tree = p;
            p->type = args->type;
            args = args->next;
        }
    }
    if (body) {
        check_block(body);
        if (f->result == NULL) {
            f->result = &t_none;
        } else if (f->result->kind != T_NONE && f->result->kind != T_ERROR && !f->series && !always_leaves(body)) {
            if (f->sym) {
                error(f->tree->at, "%n has to give %t, but it can come to its end without 'return'", f->sym->name, f->result);
            } else {
                error(f->tree->at, "this function has to give %t, but it can come to its end without 'return'", f->result);
            }
        }
    }
    scope_end(mark);
    here = outer;
    inside = outer_class;
    at_top = top;
    no_yield = around;
    know_end(k, 1);
    f->state = 2;
    if (f->open && body && f->result->kind != T_NONE) {
        returns_as(body, f->series && f->result->kind == T_SERIES ? f->result->a : f->result);
    }
}

static int same_types(struct types *a, struct types *b)
{
    while (a && b) {
        if (!is_settled(a->type) || !is_settled(b->type) || !same(a->type, b->type)) {
            return 0;
        }
        a = a->next;
        b = b->next;
    }
    return a == b;
}

struct fun *instance(struct sym *s, struct types *args, int at)
{
    static int count;
    struct fun *f;
    struct node *tree = s->tree;
    int kind = s->kind == S_PROP ? F_PROP : tree->kind == N_NEW ? F_NEW : s->kind == S_METHOD ? F_METHOD : F_FUN;
    for (f = s->instances; f; f = f->same) {
        if (same_types(f->args, args)) {
            break;
        }
    }
    if (f == NULL) {
        f = fun_new(kind, s, tree);
        f->args = args;
        f->class = s->class;
        f->called_at = at;
        f->number = s->instances ? s->instances->number + 1 : 0;
        f->same = s->instances;
        s->instances = f;
        for (struct node *p = tree->a; p; p = p->next) {
            f->open |= p->a == NULL && s->kind == S_FUN;
        }
        f->series = tree->kind == N_FUN && contains(tree->b, N_YIELD);
        if (tree->c && tree->c->kind == N_T_SERIES) {
            f->result = series_of(type_from(tree->c->a));
            if (!f->series && tree->b) {
                error(tree->at, "%n has to give a %t, and there is no 'yield' in it", s->name, f->result);
                f->result = &t_error;
            }
        } else if (tree->c) {
            f->result = type_from(tree->c);
            if (f->series) {
                if (f->result->kind != T_ERROR) {
                    error(tree->c->at, "a function with 'yield' gives a series; write its type: -> series of %t", f->result);
                }
                f->result = &t_error;
            }
        } else if (f->series) {
            f->open = 1;
        } else if (kind == F_NEW || tree->value && tree->kind == N_FUN || !contains(tree->b, N_RETURN)) {
            f->result = &t_none;
        } else {
            f->open = 1;
        }
        if (++count > 2000) {
            fatal("one function is made for more and more types");
        }
    }
    if (here) {
        note_use(NULL, f, at, 0);
    }
    if (f->result == NULL && f->state == 1) {
        error(at, "the result of %n is not known yet when it calls itself; write its type: fun %n(...) -> %s", s->name, s->name,
              f->series ? "series of int" : "int");
        f->result = &t_error;
    }
    if (f->state == 0 && f->result == NULL) {
        check_alone(f);
    }
    return f;
}

/* Checks a function while another one is being checked: its variables are not to be seen. */
void check_alone(struct fun *f)
{
    struct left *kept = scope_leave();
    char note[300];
    struct name *name = f->sym ? f->sym->name : NULL;
    int generic = 0;
    for (struct node *p = f->tree->a; p; p = p->next) {
        generic |= p->a == NULL;
    }
    if (generic && f->kind == F_FUN) {
        struct type t;
        char types[200];
        t.kind = T_TUPLE;
        t.list = f->args;
        t.a = NULL;
        t.b = NULL;
        type_text(&t, types, sizeof(types));
        sprintf(note, " (in %s%s, as line %d calls it)", name->text, types, LINE_OF(f->called_at));
        note_call(note);
    } else {
        note_class(f->class);
    }
    check_fun(f);
    note_call(NULL);
    scope_return(kept);
}

/* --- the program --- */

static void declare_globals(struct node *n)
{
    for (; n; n = n->next) {
        if ((n->kind == N_BLOCK || n->kind == N_TRY) && n->op) {
            declare_globals(n->a);
        } else if (n->kind == N_ON) {
            if (n->name) {
                struct sym *s = declare(S_VAR, n->name, n->at);
                s->tree = n;
            }
        } else if (n->kind == N_VAR) {
            if (n->sym) {
                /* A table: its name is a class, too. The list gets the name, and types find the class behind it. */
                struct sym *class = n->sym;
                struct sym *s = get(sizeof(struct sym));
                *s = *class;
                s->kind = S_VAR;
                s->class = class->class;
                s->type = NULL;
                s->tree = n;
                s->constant = 1;
                s->outer = NULL;
                s->below = globals;
                globals = s;
                n->name->sym = s;
            } else {
                struct sym *s = declare(S_VAR, n->name, n->at);
                s->constant = n->op != K_VAR;
                s->tree = n;
            }
        } else if (n->kind == N_UNPACK) {
            for (struct node *x = n->e; x; x = x->next) {
                struct sym *s = declare(S_VAR, x->name, x->at);
                s->constant = n->op != K_VAR;
                s->tree = n;
            }
        }
    }
}

/* Does the function read this variable, itself or through others that it calls? */
static struct sym *too_early(struct fun *f, int at)
{
    if (f->loops == -1) {
        return NULL;                       /* looked at already */
    }
    f->loops = -1;
    for (struct use *u = f->uses; u; u = u->next) {
        struct sym *s = u->sym;
        if (s && s->kind == S_VAR && is_live(s) && s->tree->a->fun) {
            struct sym *early = too_early(s->tree->a->fun, at);
            if (early) {
                return early;
            }
        }
        if (s && s->kind == S_VAR && s->type && FILE_OF(s->at) == FILE_OF(at) && LINE_OF(s->at) > LINE_OF(at)) {
            return s;
        }
        if (u->fun && (s = too_early(u->fun, at)) != NULL) {
            return s;
        }
    }
    return NULL;
}

static void check_order(struct fun *program)
{
    for (struct use *u = program->uses; u; u = u->next) {
        struct fun *used = u->fun ? u->fun : u->sym && u->sym->kind == S_VAR && is_live(u->sym) ? u->sym->tree->a->fun : NULL;
        if (used) {
            struct sym *s;
            for (struct fun *f = funs; f; f = f->next) {
                f->loops = 0;
            }
            s = too_early(used, u->at);
            if (s) {
                error(u->at, "%n is called here and uses %n, which gets its value only in line %d",
                      u->sym ? u->sym->name : used->sym ? used->sym->name : name_of("fn"), s->name, LINE_OF(s->at));
            }
        }
    }
}

void check_program(struct node *statements)
{
    struct fun *program = fun_new(F_PROGRAM, NULL, statements);
    for (struct class *c = classes; c; c = c->next) {
        prepare_class(c);
    }
    declare_globals(statements);
    here = program;
    at_top = 1;
    for (struct node *n = statements; n; n = n->next) {
        check_statement(n);
    }
    at_top = 0;
    program->state = 2;
    here = NULL;
    for (struct sym *s = globals; s; s = s->below) {
        if (s->kind == S_FUN) {
            struct types *args = NULL;
            struct node *p = s->tree->a;
            while (p && p->a) {
                args = types_add(args, type_from(p->a));
                p = p->next;
            }
            if (p == NULL) {
                instance(s, args, s->at);
            }
        }
        if (s->kind == S_VAR && s->type && !known(s->type) && s->type->kind != T_ERROR) {
            error(s->at, "the type of %n is not known: nothing says what is in it; write %n: list of int, or whatever it is", s->name,
                  s->name);
        }
    }
    check_classes();
    check_announced();
    for (struct fun *f = funs; f; f = f->next) {
        if (f->state == 0) {
            check_alone(f);
        }
    }
    if (errors == 0) {
        check_order(program);
        plan_watches();
    }
}
