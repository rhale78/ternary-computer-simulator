/* value.c - expressions as C. Every value is one int; see os/lib/tercet.h for what it means for each type.

   The C compiler works out the arguments of a call from right to left, and Tercet promises left to right. So when one of
   them changes something and another one could notice, they go through variables t1, t2 ... first: see hoist(). */
#include "tct.h"

static struct type *real_kind(struct type *t)
{
    t = real_type(t);
    return t->kind == T_MAYBE ? real_type(t->a) : t;
}

int is_boxed(struct type *t)
{
    t = real_kind(t);
    return t->kind == T_INT || t->kind == T_PACKED && t->class->trits > 14;
}

int nothing_of(struct type *t)
{
    t = real_kind(t);
    return t->kind == T_TRIT || t->kind == T_TRUTH || t->kind == T_TRYTE || t->kind == T_REAL || t->kind == T_PACKED && !is_boxed(t)
        ? 4782969 : 0;
}

int scans(struct type *t)
{
    return is_address(t);
}

int mask_of(int trits)
{
    int mask = 0;
    while (trits-- > 0) {
        mask = 3 * mask + 1;
    }
    return mask;
}

static struct node *bare(struct node *n)
{
    return n->kind == N_CONVERT && n->a->type->kind == n->type->kind ? bare(n->a) : n;
}

int is_static(struct node *n)
{
    switch (n->kind) {
    case N_INT: case N_REAL: case N_TRUTH: case N_DECIMAL: case N_STRING: case N_NOTHING:
        return 1;
    case N_CONVERT:
        if (n->a->kind == N_NOTHING) {
            return 1;
        }
        if (!is_static(n->a) || n->type->kind == T_LIST) {
            return 0;
        }
        return n->type->kind != T_DECIMAL && n->type->kind != T_BIG && !(n->type->kind == T_MAYBE && is_boxed(n->type));
    }
    return 0;
}

/* --- the order of arguments --- */

#define MOST_ARGS 81

/* Writes "t1 = a, t2 = b, " for those that have to be worked out first; temps[] tells later which ones that were. */
static void hoist(struct node **values, int count, int *temps)
{
    int last = -1;
    int others = 0;
    int behind = 0;
    for (int i = 0; i < count; i++) {
        temps[i] = 0;
        if (values[i]->effect == 2) {
            last = i;
        }
    }
    for (int i = 0; i < count; i++) {
        others |= i != last && values[i]->effect;
        behind |= i > last && values[i]->effect;
    }
    if (last < 0 || !others) {
        return;
    }
    for (int i = 0; i <= last; i++) {
        if (values[i]->effect && (i < last || behind)) {
            int t = temporary();
            out("t%d = %v, ", t, values[i]);
            temps[i] = t;
        }
    }
}

void put_arg(struct node *n, int temp)
{
    if (temp) {
        out("t%d", temp);
    } else {
        put_value(n);
    }
}

/* The arguments of n->d, with hoisting: opens a bracket that the caller closes. */
static int args_of(struct node *n, struct node **values)
{
    int count = 0;
    for (struct node *a = n->d; a; a = a->next) {
        if (count == MOST_ARGS) {
            error(n->at, "more than %d arguments", MOST_ARGS);
            break;
        }
        values[count++] = a->a;
    }
    return count;
}

static void put_args(struct node **values, int *temps, int from, int count, const char *before)
{
    for (int i = from; i < count; i++) {
        out("%s", before);
        put_arg(values[i], temps[i]);
        before = ", ";
    }
}

/* name(values, at) */
void put_hoisted(const char *name, struct node **values, int count, int at)
{
    int temps[MOST_ARGS];
    out("(");
    hoist(values, count, temps);
    out("%r(", name);
    put_args(values, temps, 0, count, "");
    out(", %d))", at);
}

/* name(a, b, at) with up to two values. */
static void put_two(const char *name, struct node *a, struct node *b, int at)
{
    struct node *values[2];
    int temps[2];
    values[0] = a;
    values[1] = b;
    out("(");
    hoist(values, 2, temps);
    out("%r(", name);
    put_args(values, temps, 0, 2, "");
    if (at) {
        out(", %d", at);
    }
    out("))");
}

/* (a op b) */
static void put_operator(struct node *a, const char *op, struct node *b)
{
    struct node *values[2];
    int temps[2];
    values[0] = a;
    values[1] = b;
    out("(");
    hoist(values, 2, temps);
    put_arg(a, temps[0]);
    out(" %s ", op);
    put_arg(b, temps[1]);
    out(")");
}

/* --- comparing --- */

/* These give 1 or 0 in C, and need a word more to become a truth. */
static int is_test(struct node *n)
{
    if (n->kind == N_IS) {
        return 1;
    }
    if (n->kind != N_BINARY) {
        return 0;
    }
    if (n->op == K_IN) {
        return 1;
    }
    return n->op >= K_EQ && n->op <= K_GE && n->a->type->kind != T_MAYBE && (n->sym == NULL || n->sym->name->text[0] == '<');
}

static int other_way(int op)
{
    switch (op) {
    case K_EQ: return K_NE;
    case K_NE: return K_EQ;
    case K_LT: return K_GE;
    case K_LE: return K_GT;
    case K_GT: return K_LE;
    }
    return K_LT;
}

static const char *c_name(int op)
{
    static const char *const names[] = { "==", "!=", "<", "<=", ">", ">=" };
    return names[op - K_EQ];
}

static int is_word(struct type *t)
{
    return is_whole(t) || t->kind == T_TRUTH || t->kind == T_PACKED || t->kind == T_FN || t->kind == T_OBJECT && !is_plain(t->class)
        || t->kind == T_ERROR;
}

/* -1, 0 or 1 */
static void put_order(struct node *a, struct node *b)
{
    struct type *t = real_type(a->type);
    if (is_word(t)) {
        put_operator(a, "<=>", b);
    } else if (t->kind == T_TEXT) {
        put_two("t_compare_text", a, b, 0);
    } else if (t->kind == T_REAL) {
        put_two("__fcmp", a, b, 0);
    } else {
        struct node *values[2];
        int temps[2];
        values[0] = a;
        values[1] = b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", "t_compare");
        put_args(values, temps, 0, 2, "");
        out(", %t))", t);
    }
}

/* A condition for C, turned round when it shall hold for no. */
static void put_test_of(struct node *n, int turned)
{
    struct type *t = real_type(n->a->type);
    int op;
    if (n->kind == N_IS) {
        if (n->name == NULL && t->kind != T_MAYBE) {
            out("(%v, %d)", n->a, turned);     /* once set(x): it is there as soon as it can be worked out */
        } else if (n->name == NULL) {
            out("(%v %s %d)", n->a, turned ? "!=" : "==", nothing_of(t));
        } else if (n->sym->class->kind == C_ROLE) {
            out("%s%r(%v, %d)", turned ? "!" : "", "t_has_role", n->a, n->sym->class->number);
        } else {
            want_class(n->sym->class);
            out("%s%r(%v, k_%c)", turned ? "!" : "", "t_is", n->a, n->sym->class->name);
        }
        return;
    }
    op = n->op;
    if (op == K_IN) {
        t = real_type(n->b->type);
        out(turned ? "!" : "");
        if (t->kind == T_RANGE) {
            struct node *r = n->b;
            out("%r(%v, %v, %v)", "t_within", n->a, r->a, r->b);
        } else if (t->kind == T_MAP) {
            put_two("t_has", n->a, n->b, 0);
        } else if (t->kind == T_TEXT) {
            put_two("t_inside", n->a, n->b, 0);
        } else {
            struct node *values[2];
            int temps[2];
            values[0] = n->a;
            values[1] = n->b;
            out("(");
            hoist(values, 2, temps);
            out("%r(", "t_among");
            put_args(values, temps, 0, 2, "");
            out(", %t))", t->a);
        }
        return;
    }
    if (turned) {
        op = other_way(op);
    }
    if (n->sym) {
        /* <=> of a class */
        out("(");
        put_binary(n);
        out(" %s 0)", c_name(op));
        return;
    }
    if (is_word(t)) {
        put_operator(n->a, c_name(op), n->b);
    } else if (t->kind == T_TEXT && op <= K_NE) {
        out(op == K_NE ? "!" : "");
        put_two("t_same_text", n->a, n->b, 0);
    } else {
        out("(");
        put_order(n->a, n->b);
        out(" %s 0)", c_name(op));
    }
}

/* Can this be worked out without need, because nothing can go wrong and it is short? */
static int harmless(struct node *n)
{
    switch (n->kind) {
    case N_INT: case N_TRUTH: case N_SELF:
        return 1;
    case N_NAME:
        return n->sym && n->sym->kind == S_VAR && !origin(n->sym)->reads;
    case N_NOT:
        return harmless(n->a);
    case N_AND: case N_OR:
        return harmless(n->a) && harmless(n->b);
    }
    return 0;
}

void put_yes(struct node *n)
{
    n = bare(n);
    if (is_test(n)) {
        put_test_of(n, 0);
        return;
    }
    switch (n->kind) {
    case N_TRUTH:
        out("%d", n->value > 0);
        return;
    case N_NOT:
        put_no(n->a);
        return;
    case N_AND:
        out("(%y && %y)", n->a, n->b);
        return;
    case N_OR:
        out("(%y || %y)", n->a, n->b);
        return;
    }
    out("(%v > 0)", n);
}

void put_no(struct node *n)
{
    n = bare(n);
    if (is_test(n)) {
        put_test_of(n, 1);
        return;
    }
    switch (n->kind) {
    case N_TRUTH:
        out("%d", n->value < 0);
        return;
    case N_NOT:
        put_yes(n->a);
        return;
    case N_AND:
        out("(%x || %x)", n->a, n->b);
        return;
    case N_OR:
        out("(%x && %x)", n->a, n->b);
        return;
    }
    out("(%v < 0)", n);
}

/* --- operators --- */

static void put_method(struct node *n, struct sym *s, struct fun *f, struct node *object, struct node *first, int direct);

void put_binary(struct node *n)
{
    static const char *const plain[] = { "&", "|", "^", "@", "<<", ">>", "<<<", "+", "-", "*", "/", "/", "%" };
    struct type *t = real_type(n->type);
    int op = n->op;
    if (n->sym) {
        put_method(n, n->sym, n->fun, n->a, n->b, 0);
        return;
    }
    if ((op == K_PLUS || op == K_MINUS) && real_type(n->a->type)->kind == T_POINTER) {
        put_pointer_step(n);
        return;
    }
    if (op == K_COMPARE) {
        put_order(n->a, n->b);
        return;
    }
    if (op == K_ELSEWISE) {
        struct type *left = real_type(n->a->type);
        int x = temporary();
        if (left->kind == T_TRUTH) {
            out("((t%d = %v) ? t%d : %v)", x, n->a, x, n->b);
        } else if (t->kind != T_MAYBE && is_boxed(left)) {
            out("((t%d = %v) ? *(int *)t%d : %v)", x, n->a, x, n->b);
        } else {
            out("((t%d = %v) != %d ? t%d : %v)", x, n->a, nothing_of(left), x, n->b);
        }
        return;
    }
    if (op >= K_EQ && op <= K_GE) {
        /* One side may be nothing: the answer has three values. */
        struct node *values[2];
        int temps[2];
        values[0] = n->a;
        values[1] = n->b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", "t_order");
        put_args(values, temps, 0, 2, "");
        out(", %t, %d))", real_type(n->a->type), op - K_EQ);
        return;
    }
    if (t->kind == T_TEXT) {
        put_two("t_join", n->a, n->b, n->at);
        return;
    }
    if (t->kind == T_LIST) {
        put_two("t_joined_lists", n->a, n->b, n->at);
        return;
    }
    if (t->kind == T_MAP) {
        put_two(op == K_MIN ? "t_set_and" : op == K_MAX ? "t_set_or" : "t_set_minus", n->a, n->b, n->at);
        return;
    }
    if (op == K_POWER) {
        put_two(t->kind == T_INT ? "t_power" : t->kind == T_BIG ? "t_big_power" : t->kind == T_DECIMAL ? "t_dec_power" : is_whole(n->b->type) ? "t_real_power" : "t_real_pow",
                n->a, n->b, n->at);
        return;
    }
    if (t->kind == T_REAL) {
        switch (op) {
        case K_PLUS: put_two("__fadd", n->a, n->b, 0); return;
        case K_MINUS: put_two("__fsub", n->a, n->b, 0); return;
        case K_STAR: put_two("__fmul", n->a, n->b, 0); return;
        }
        put_two("t_real_div", n->a, n->b, n->at);
        return;
    }
    if (t->kind == T_DECIMAL) {
        switch (op) {
        case K_PLUS: put_two("t_dec_add", n->a, n->b, n->at); return;
        case K_MINUS: put_two("t_dec_sub", n->a, n->b, n->at); return;
        case K_STAR: put_two("t_dec_mul", n->a, n->b, n->at); return;
        }
        put_two("t_dec_div", n->a, n->b, n->at);
        return;
    }
    if (t->kind == T_BIG) {
        put_two(op == K_PLUS ? "t_big_add" : op == K_MINUS ? "t_big_sub" : op == K_STAR ? "t_big_mul" : op == K_IDIV ? "t_big_div" : "t_big_mod",
                n->a, n->b, n->at);
        return;
    }
    if (op == K_ROL) {
        put_two("t_turn", n->a, n->b, 0);
        return;
    }
    if ((op == K_IDIV || op == K_MOD) && bare(n->b)->kind != N_INT) {
        put_two(op == K_IDIV ? "t_div" : "t_mod", n->a, n->b, n->at);
        return;
    }
    put_operator(n->a, plain[op - K_MIN], n->b);
}

/* --- objects --- */

/* A method, called through the table of the class where a child can have its own. */
static void put_method(struct node *n, struct sym *s, struct fun *f, struct node *object, struct node *first, int direct)
{
    struct node *values[MOST_ARGS];
    int temps[MOST_ARGS];
    int count = 1;
    int place = direct ? 0 : in_table(s);
    int role = !direct && s->class->kind == C_ROLE;
    values[0] = object;
    if (first) {
        values[count++] = first;
    } else if (n->kind == N_CALL) {
        for (struct node *a = n->d; a && count < MOST_ARGS; a = a->next) {
            values[count++] = a->a;
        }
    }
    out("(");
    hoist(values, count, temps);
    if (place || role) {
        if (temps[0] == 0 && object->kind != N_SELF) {
            temps[0] = temporary();
            out("t%d = %v, ", temps[0], object);
        }
        if (role) {
            out("((int (*)())((int *)%r(", "t_role");
            put_arg(object, temps[0]);
            out(", %d))[%d])", s->class->number, place_in_role(s));
        } else {
            out("((int (*)())(*(int **)");
            put_arg(object, temps[0]);
            out(")[%d])", 6 + place);
        }
    } else {
        out("%f", f);
    }
    put_args(values, temps, 0, count, "(");
    out("))");
}

static void put_field(struct node *n)
{
    struct sym *s = n->sym;
    out("((struct c_%c *)%v)->%c_", n->a->type->class->name, n->a, s->name);
}

static void put_member(struct node *n)
{
    struct sym *s = n->sym;
    if (s == NULL) {
        if (n->a->type->kind == T_EVENT) {
            put_event_part(n);
            return;
        }
        if (n->a->type->kind == T_WATCH) {
            out("%r(%v)", "t_watch_active", n->a);
            return;
        }
        if (n->a->type->kind == T_POINTER) {
            put_pointer_part(n);
            return;
        }
        out("*(int *)%v", n->a);           /* the length is the first word of all of them */
        return;
    }
    if (s->kind == S_PROP) {
        put_method(n, s, method_fun(s, n->at), n->a, NULL, 0);
        return;
    }
    if (n->a->type->kind == T_PACKED) {
        if (s->number) {
            out("((%v >> %d) @ %d)", n->a, s->number, mask_of(s->tree->value));
        } else {
            out("(%v @ %d)", n->a, mask_of(s->tree->value));
        }
        return;
    }
    if (n->a->type->kind == T_STRUCT) {
        put_struct_field(n);
        return;
    }
    want_class(n->a->type->class);
    {
        int holder = put_reads(n);
        if (holder) {
            out("((struct c_%c *)t%d)->%c_)", n->a->type->class->name, holder, s->name);
            return;
        }
    }
    put_field(n);
}

/* --- calls --- */

static void put_conversion(struct node *n, const char *name, struct node *a)
{
    out("%r(%v, %d)", name, a, n->at);
}

static const char *of_kind(int kind, const char *whole, const char *real, const char *decimal, const char *big)
{
    return kind == T_REAL ? real : kind == T_DECIMAL ? decimal : kind == T_BIG ? big : whole;
}

/* min and max of numbers, trits and truths: the processor does it for trits. */
static void put_least(struct node *n, struct node *a, struct node *b, int most)
{
    int kind = real_type(n->type)->kind;
    if (kind == T_TRIT || kind == T_TRUTH) {
        put_operator(a, most ? "|" : "&", b);
    } else if (is_whole(n->type)) {
        put_two(most ? "t_max" : "t_min", a, b, 0);
    } else {
        struct node *values[2];
        int temps[2];
        values[0] = a;
        values[1] = b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", "t_least");
        put_args(values, temps, 0, 2, "");
        out(", %t, %d))", n->type, most ? 1 : -1);
    }
}

static void put_builtin(struct node *n)
{
    struct node *a = n->d ? n->d->a : NULL;
    struct node *b = a && n->d->next ? n->d->next->a : NULL;
    struct node *c = b && n->d->next->next ? n->d->next->next->a : NULL;
    struct type *t = a ? real_type(a->type) : NULL;
    int kind = t ? t->kind : 0;
    switch (n->value) {
    case B_MIN: put_least(n, a, b, 0); return;
    case B_MAX: put_least(n, a, b, 1); return;
    case B_AGREE:
        if (a->effect == 2 || b->effect == 2) {
            int x = temporary();
            int y = temporary();
            out("(t%d = %v, t%d = %v, __cons(t%d, t%d))", x, a, y, b, x, y);
        } else {
            out("__cons(%v, %v)", a, b);
        }
        return;
    case B_ABS: out("%r(%v)", of_kind(kind, "t_abs", "t_real_abs", "t_dec_abs", "t_big_abs"), a); return;
    case B_SIGN:
        if (is_whole(t)) {
            out("(%v <=> 0)", a);
        } else {
            out("%r(%v)", of_kind(kind, "", "t_real_sign", "t_dec_sign", "t_big_sign"), a);
        }
        return;
    case B_INT:
        switch (kind) {
        case T_REAL: put_conversion(n, "t_int_of_real", a); return;
        case T_DECIMAL: put_conversion(n, "t_int_of_dec", a); return;
        case T_TEXT: put_conversion(n, "t_int_of", a); return;
        case T_BIG: put_conversion(n, "t_int_of_big", a); return;
        }
        put_value(a);
        return;
    case B_REAL:
        switch (kind) {
        case T_REAL: put_value(a); return;
        case T_DECIMAL: out("%r(%v)", "t_real_of_dec", a); return;
        case T_TEXT: put_conversion(n, "t_real_of", a); return;
        case T_BIG: out("%r(%v)", "t_real_of_big", a); return;
        }
        out("%r(%v)", "__ffrom", a);
        return;
    case B_DECIMAL:
        switch (kind) {
        case T_REAL: put_conversion(n, "t_dec_of_real", a); return;
        case T_DECIMAL: put_value(a); return;
        case T_TEXT: put_conversion(n, "t_dec_of", a); return;
        }
        out("%r(%v)", "t_dec_from", a);
        return;
    case B_BIG:
        switch (kind) {
        case T_REAL: put_conversion(n, "t_big_of_real", a); return;
        case T_DECIMAL: put_conversion(n, "t_big_of_dec", a); return;
        case T_TEXT: put_conversion(n, "t_big_of", a); return;
        case T_BIG: put_value(a); return;
        }
        out("%r(%v)", "t_big_from", a);
        return;
    case B_RUN:
        if (b) {
            put_two("t_run", a, b, n->at);
        } else {
            out("%r(%v, 0, %d)", "t_run", a, n->at);
        }
        return;
    case B_TEXT:
        if (kind == T_TEXT) {
            put_value(a);
        } else {
            int x = temporary();
            out("(t%d = %r(%d), ", x, "t_open", n->at);
            put_show(a);
            out(", %r(t%d))", "t_close", x);
        }
        return;
    case B_TRYTE: out("%r(%v, 9841, %d)", "t_fit", a, n->at); return;
    case B_TRIT:
    case B_TRUTH:
        if (kind == T_TRUTH || kind == T_TRIT) {
            put_value(a);
        } else {
            out("%r(%v, 1, %d)", "t_fit", a, n->at);
        }
        return;
    case B_SUM: kind = real_type(t->a)->kind; out("%r(%v, %d)", of_kind(kind, "t_sum", "t_real_sum", "t_dec_sum", "t_big_sum"), a, n->at); return;
    case B_COUNT: out("*(int *)%v", a); return;
    case B_LEAST: out("%r(%v, %t, -1, %d)", "t_most", a, t->a, n->at); return;
    case B_MOST: out("%r(%v, %t, 1, %d)", "t_most", a, t->a, n->at); return;
    case B_FIRST: out("%r(%v, 0, %d)", "t_at", a, n->at); return;
    case M_LAST: out("%r(%v, -1, %d)", "t_at", a, n->at); return;
    case B_ANY: out("%r(%v)", "t_any", a); return;
    case B_ALL: out("%r(%v)", "t_all", a); return;
    case B_TRITS: out("%r(%v)", "t_trits", a); return;
    case B_CYCLES: out("%r()", "t_cycles"); return;
    case B_TIME: out("%r()", "t_time"); return;
    case B_COLLECT: out("%r()", "t_collect"); return;
    case B_RANDOM: put_two("t_random", a, b, n->at); return;
    case B_CHAR: put_conversion(n, "t_char", a); return;
    case B_LIST: {
        struct node *values[2];
        int temps[2];
        values[0] = a;
        values[1] = b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", "t_filled");
        put_args(values, temps, 0, 2, "");
        out(", %d, %d))", scans(b->type), n->at);
        return;
    }
    case B_ARGS: out("%r()", "t_args"); return;
    case B_SLEEP: out("%r(%v)", "t_sleep", a); return;
    case B_SAVE: put_two(b->type->kind == T_LIST ? "t_save_bytes" : "t_save", a, b, n->at); return;
    case B_APPEND: put_two(b->type->kind == T_LIST ? "t_append_bytes" : "t_append", a, b, n->at); return;
    case B_BYTES: put_two(kind == T_REAL ? "t_real_bytes" : kind == T_BIG ? "t_big_bytes" : "t_int_bytes", a, b, n->at); return;
    case B_DELETE: out("%r(%v, %d)", "t_delete", a, n->at); return;
    case B_SEND_SERIAL: out("%r(%v, %d)", "t_send_serial", a, n->at); return;
    case B_PULSES: put_two("t_count_pulses", a, b, n->at); return;
    case B_HALT: out("%r(%v, %d)", "t_stop_counter", a, n->at); return;
    case B_SEND:
    case B_COUNTER:
    case B_GUI:
    case B_GUI_ADD:
    case B_GUI_ASK: {
        struct node *values[10];
        int temps[10];
        int count = 0;
        for (struct node *x = n->d; x; x = x->next) {
            values[count++] = x->a;
        }
        out("(");
        hoist(values, count, temps);
        out("%r(", n->value == B_SEND ? "t_send" : n->value == B_COUNTER ? "t_start_counter" : n->value == B_GUI ? "t_gui" : n->value == B_GUI_ADD ? "t_gui_add" : "t_gui_ask");
        put_args(values, temps, 0, count, "");
        out(", %d))", n->at);
        return;
    }
    case B_PICTURE:
    case B_PICTURE_ASK: {
        struct node *values[6];
        int temps[6];
        int count = 0;
        int all = strcmp(n->a->name->text, "clear") == 0 ? 1 : strcmp(n->a->name->text, "art") == 0 ? 6 : 0;
        char function[40];
        for (struct node *x = n->d; x; x = x->next) {
            values[count++] = x->a;
        }
        strcpy(function, "t_picture_");
        strcat(function, n->a->name->text);
        out("(");
        hoist(values, count, temps);
        out("%r(", function);
        put_args(values, temps, 0, count, "");
        for (; count < all; count++) {
            out(count ? ", 4782969" : "4782969");      /* T_NOTHING_WORD: black, or what is there stays */
        }
        out(count ? ", %d))" : "%d))", n->at);
        return;
    }
    case B_BEEP: {
        struct node *values[4];
        int temps[4];
        int count = 0;
        if (n->d->next->next == NULL) {
            put_two("dos_beep", a, b, 0);
            return;
        }
        for (struct node *x = n->d; x; x = x->next) {
            values[count++] = x->a;
        }
        out("(");
        hoist(values, count, temps);
        out("%r(", "t_beep");
        put_args(values, temps, 0, count, "");
        out(count == 3 ? ", 0, %d))" : ", %d))", n->at);
        return;
    }
    case B_CLEAR: out("%r()", "dos_clear"); return;
    case B_CURSOR: put_two("dos_gotoxy", a, b, 0); return;
    case B_COLOUR: put_two("t_colour", a, b, 0); return;
    case B_SQRT: out("%r(%v)", "sqrt", a); return;
    case B_SIN: out("%r(%v)", "sin", a); return;
    case B_COS: out("%r(%v)", "cos", a); return;
    case B_TAN: out("%r(%v)", "tan", a); return;
    case B_ATAN: out("%r(%v)", "atan", a); return;
    case B_ATAN2: put_two("atan2", a, b, 0); return;
    case B_EXP: out("%r(%v)", "exp", a); return;
    case B_LOG: out("%r(%v)", "log", a); return;
    case B_CBRT: out("%r(%v)", "cbrt", a); return;
    case B_LOG2: out("%r(%v)", "log2", a); return;
    case B_LOG3: out("%r(%v)", "log3", a); return;
    case B_FLOOR: out("%r(%r(%v), %d)", "t_int_of_real", "floor", a, n->at); return;
    case B_CEIL: out("%r(%r(%v), %d)", "t_int_of_real", "ceil", a, n->at); return;
    case B_ROUND: out("%r(%r(%v), %d)", "t_int_of_real", "round", a, n->at); return;
    case M_UPPER: out("%r(%v)", "t_upper", a); return;
    case M_LOWER: out("%r(%v)", "t_lower", a); return;
    case M_TRIM: out("%r(%v)", "t_trim", a); return;
    case M_SPLIT: put_two("t_split", a, b, n->at); return;
    case M_REPEAT: put_two("t_repeat", a, b, n->at); return;
    case M_STARTS: put_two("t_starts", a, b, 0); return;
    case M_ENDS: put_two("t_ends", a, b, 0); return;
    case B_HELD: out("%r(%v, %d)", "t_held", a, n->at); return;
    case M_LIKE: put_two("t_like", a, b, 0); return;
    case M_REPLACE:
    case M_INT_AT:
    case M_REAL_AT:
    case M_BIG_AT:
    case M_INSERT: {
        struct node *values[3];
        int temps[3];
        values[0] = a;
        values[1] = b;
        values[2] = c;
        out("(");
        hoist(values, 3, temps);
        out("%r(", n->value == M_INSERT ? "t_insert" : n->value == M_INT_AT ? "t_int_at" : n->value == M_REAL_AT ? "t_real_at" : n->value == M_BIG_AT ? "t_big_at" : "t_replace");
        put_args(values, temps, 0, 3, "");
        out(", %d))", n->at);
        return;
    }
    case M_PAD:
    case M_PAD_LEFT: {
        struct node *values[3];
        int temps[3];
        const char *name = n->value == M_PAD ? "t_padded" : "t_padded_left";
        values[0] = a;
        values[1] = b;
        values[2] = c;
        out("(");
        hoist(values, c ? 3 : 2, temps);
        out("%r(", name);
        put_args(values, temps, 0, c ? 3 : 2, "");
        out(c ? ", %d))" : ", 0, %d))", n->at);
        return;
    }
    case M_FROM_CSV:
    case M_TO_CSV: {
        const char *name = n->value == M_TO_CSV ? "t_to_csv" : "t_from_csv";
        if (b) {
            put_two(name, a, b, n->at);
        } else {
            out("%r(%v, 0, %d)", name, a, n->at);
        }
        return;
    }
    case M_CHECK: put_two("t_check", a, b, n->at); return;
    case M_SHUFFLE: out("%r(%v)", "t_shuffle", a); return;
    case M_NUMBERED: put_conversion(n, "t_numbered", a); return;
    case M_ITEMS: put_conversion(n, "t_items", a); return;
    case M_TO_SET: out("%r(%v, %d, %d)", "t_set_from", a, real_type(t->a)->kind == T_TEXT, n->at); return;
    case M_TO_LIST: out("%r(%v)", "t_keys", a); return;
    case M_INDEX:
        if (kind == T_TEXT) {
            put_two("t_text_index", a, b, n->at);
            return;
        }
    case M_SORT_BY: {
        struct node *values[2];
        int temps[2];
        values[0] = a;
        values[1] = b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", n->value == M_INDEX ? "t_index" : "t_sort_keys");
        put_args(values, temps, 0, 2, "");
        out(", %t, %d))", n->value == M_INDEX ? t->a : real_type(b->type)->b, n->at);
        return;
    }
    case M_FIND:
        if (kind == T_TEXT) {
            put_two("t_maybe_find", a, b, 0);
        } else {
            struct node *values[2];
            int temps[2];
            values[0] = a;
            values[1] = b;
            out("(");
            hoist(values, 2, temps);
            out("%r(", "t_maybe_search");
            put_args(values, temps, 0, 2, "");
            out(", %t))", t->a);
        }
        return;
    case M_CODE: put_conversion(n, "t_code", a); return;
    case M_TO_INT: out("%r(%v)", "t_maybe_int", a); return;
    case M_TO_REAL: out("%r(%v)", "t_maybe_real", a); return;
    case M_ADD: put_two(kind == T_MAP ? "t_set_add" : "t_add", a, b, n->at); return;
    case M_REMOVE: put_two(kind == T_MAP ? "t_map_remove" : "t_remove", a, b, n->at); return;
    case M_POP: out("%r(%v, -1, %d)", "t_remove", a, n->at); return;
    case M_CLEAR: out("%r(%v)", kind == T_MAP ? "t_map_clear" : "t_clear", a); return;
    case M_COPY: out("%r(%v)", kind == T_MAP ? "t_map_copy" : "t_copy", a); return;
    case M_FILL: put_two("t_fill", a, b, 0); return;
    case M_SORT: out("%r(%v, %t)", "t_sort", a, t->a); return;
    case M_REVERSE: out("%r(%v)", "t_reverse", a); return;
    case M_JOIN:
        if (b) {
            put_two("t_joined", a, b, n->at);
        } else {
            out("%r(%v, 0, %d)", "t_joined", a, n->at);
        }
        return;
    case B_BUFFER: out("%r(%v, %d)", kind == T_TEXT ? "t_buffer_text" : "t_buffer", a, n->at); return;
    case B_POINTER: put_two("t_pointer", a, b, n->at); return;
    case M_SPAN: put_two("t_span", a, b, n->at); return;
    case M_SET_TEXT: put_two("t_set_letters", a, b, n->at); return;
    case M_TO_TEXT:
        if (b) {
            put_two("t_letters", a, b, n->at);
        } else {
            out("%r(%v, %d, %d)", "t_letters", a, 1000000, n->at);
        }
        return;
    case M_PAUSE: out("%r(%v)", "t_watch_pause", a); return;
    case M_RESUME: out("%r(%v)", "t_watch_resume", a); return;
    case M_KEYS: out("%r(%v)", "t_keys", a); return;
    case M_VALUES: out("%r(%v)", "t_values", a); return;
    case M_GET: {
        struct node *values[2];
        int temps[2];
        values[0] = a;
        values[1] = b;
        out("(");
        hoist(values, 2, temps);
        out("%r(", "t_map_maybe");
        put_args(values, temps, 0, 2, "");
        out(", %d, %d))", nothing_of(t->b), real_type(t->b)->kind != T_MAYBE && is_boxed(t->b));
        return;
    }
    }
    error(n->at, "this function is not there yet");
}

/* A method that changes a list or map in the middle of an expression: the watches are told on the spot. In a statement of
   its own the statement does it, see work.c. */
struct node *quiet_call;

int changes_list(struct node *n)
{
    if (n->kind != N_CALL || n->op != CALL_BUILTIN) {
        return 0;
    }
    switch (n->value) {
    case M_ADD: case M_INSERT: case M_REMOVE: case M_POP: case M_CLEAR: case M_FILL: case M_SORT: case M_REVERSE:
    case M_SHUFFLE: case M_SORT_BY:
        return 1;
    }
    return 0;
}

struct node *last_argument(struct node *n)
{
    n = n->d;
    while (n->next) {
        n = n->next;
    }
    return n->a;
}

struct sites *sites_of_call(struct node *n)
{
    if (n->kind == N_CALL && n->op == CALL_FOREIGN) {
        return sites_of_foreign(n);
    }
    return changes_list(n) ? sites_of_type(n->d->a->type) : NULL;
}

static void put_call(struct node *n)
{
    struct node *values[MOST_ARGS];
    int temps[MOST_ARGS];
    int count;
    if (n->kind == N_ROW) {
        n->op = CALL_NEW;
    }
    if (n->op == CALL_NEW && n->sym->class->kind == C_STRUCT) {
        put_new_struct(n);
        return;
    }
    switch (n->op) {
    case CALL_BUILTIN: {
        struct sites *l = n == quiet_call ? NULL : sites_of_call(n);
        if (n != quiet_call && changes_list(n)) {
            struct node list = *n->d->a;
            struct node *last = last_argument(n);
            struct node item = *last;
            int told;
            out("(");
            told = data_call_before(n, ", ");
            if (l || told) {
                int x = temporary();
                out("t%d = ", x);
                put_builtin(n);
                out(", ");
                if (l) {
                    put_touches(l);
                    out(", ");
                }
                if (told) {
                    data_after();
                }
                out("%r(), t%d)", "t_react", x);
            } else {
                put_builtin(n);
                out(")");
            }
            *last = item;
            *n->d->a = list;
            return;
        }
        if (n->value == M_SET_TEXT && sites_of_type(n->d->a->type)) {
            out("(");
            put_builtin(n);
            out(", ");
            put_touches(sites_of_type(n->d->a->type));
            out(", %r())", "t_react");
            return;
        }
        put_builtin(n);
        return;
    }
    case CALL_METHOD:
    case CALL_DIRECT:
        put_method(n, n->sym, n->fun, n->c, NULL, n->op == CALL_DIRECT);
        return;
    }
    count = args_of(n, values);
    if (n->op == CALL_FOREIGN) {
        struct sites *l = sites_of_call(n);
        int told = tells_places(1);
        int x = l || told ? temporary() : 0;
        int y = told ? temporary() : 0;
        out("(");
        hoist(values, count, temps);
        if (told) {
            for (int i = 0; i < count; i++) {          /* what they change is not the work of C */
                if (temps[i] == 0) {
                    temps[i] = temporary();
                    out("t%d = %v, ", temps[i], values[i]);
                }
            }
            out("t%d = %r(%d), ", y, "t_c_begins", n->at);
        }
        if (x) {
            out("t%d = ", x);
        }
        put_foreign(n, values, temps, count);
        if (told) {
            out(", %r(t%d)", "t_c_ends", y);
        }
        if (l) {
            out(", ");
            put_touches(l);
        }
        if (x) {
            out(", %r(), t%d", "t_react", x);
        }
        out(")");
        return;
    }
    out("(");
    hoist(values, count, temps);
    if (n->op == CALL_FUN) {
        out("%f(", n->fun);
    } else if (n->op == CALL_NEW) {
        struct class *c = n->sym->class;
        if (c->kind == C_PACKED) {
            struct sym *s = c->members;
            for (int i = 0; i < count; i++, s = s->below) {
                out(i ? " + (" : "(");
                if (bare(values[i])->kind == N_INT) {
                    int value = bare(values[i])->value;
                    int most = mask_of(s->tree->value);
                    if (value > most || value < -most) {
                        error(values[i]->at, "%d does not fit into %n, which goes from -%d to %d", value, s->name, most, most);
                    }
                    put_arg(values[i], temps[i]);
                } else {
                    out("%r(", "t_fit");
                    put_arg(values[i], temps[i]);
                    out(", %d, %d)", mask_of(s->tree->value), n->at);
                }
                out(s->number ? " << %d)" : ")", s->number);
            }
            out(")");
            return;
        }
        want_class(c);
        if (tells_new(c)) {
            touch();
        }
        out("n_%c(", c->name);
    } else {
        /* A function value: the address of its code stands at the beginning, and the code gets the whole block. */
        int x = temporary();
        out("t%d = %v, (*(int (**)())t%d)(t%d", x, n->a, x, x);
        put_args(values, temps, 0, count, ", ");
        out("))");
        return;
    }
    put_args(values, temps, 0, count, "");
    if (n->op == CALL_NEW) {
        out(count ? ", %d" : "%d", n->at);
    }
    out("))");
}

/* --- texts --- */

char *hex(int n)
{
    static char digits[12];
    itoa(n, digits, 16);
    return digits;
}

static void put_string(struct node *n)
{
    static struct node *seen[27];
    struct buffer *kept = to;
    int number = 0;
    for (int i = 0; i < 27; i++) {
        if (seen[i] && seen[i]->value == n->value && memcmp(seen[i]->text, n->text, n->value) == 0) {
            number = seen[i]->high;
        }
    }
    if (number == 0) {
        static int place;
        number = data_number();
        n->high = number;
        seen[place] = n;
        place = (place + 1) % 27;
        to = &data;
        /* The length is a word: two trytes, the lower one first. It has a text of its own, so no digit runs into the \0. */
        out(n->value ? "static char s%d[] = \"\\u{%s}\\0\" " : "static char s%d[] = \"\\0\\0\";\n", number, hex(n->value));
        if (n->value) {
            put_quoted(n->text, n->value);
            out(";\n");
        }
        to = kept;
    }
    out("(int)s%d", number);
}

/* Adds a value to the text that is being made; a part of an expression with commas. */
void put_show(struct node *n)
{
    struct type *t = real_type(n->type);
    if (n->kind == N_TEXT) {
        const char *before = "";
        for (struct node *part = n->a; part; part = part->next) {
            out("%s", before);
            before = ", ";
            if (part->kind != N_FORMAT) {
                put_show(part);
                continue;
            }
            t = real_type(part->a->type);
            if (part->op == 0) {
                put_show(part->a);
                continue;
            }
            if (part->value) {
                int x = temporary();
                out("t%d = %r(%d), ", x, "t_open", part->at);
                if (part->high >= 0) {
                    out("%r(%v, %d), ", t->kind == T_DECIMAL ? "t_put_dec_places" : "t_put_places", part->a, part->high);
                } else {
                    put_show(part->a);
                    out(", ");
                }
                out("%r(t%d, %d, %d)", "t_pad", x, part->value, is_number(t) ? part->op : 0);
            } else if (part->high < 0) {
                put_show(part->a);
            } else {
                out("%r(%v, %d)", t->kind == T_DECIMAL ? "t_put_dec_places" : "t_put_places", part->a, part->high);
            }
        }
        return;
    }
    switch (t->kind) {
    case T_TEXT: out("%r(%v)", "t_put", n); return;
    case T_TRIT: case T_TRYTE: case T_INT: out("%r(%v)", "t_put_int", n); return;
    case T_TRUTH: out("%r(%v)", "t_put_truth", n); return;
    case T_REAL: out("%r(%v)", "t_put_real", n); return;
    case T_DECIMAL: out("%r(%v)", "t_put_dec", n); return;
    case T_BIG: out("%r(%v)", "t_put_big", n); return;
    }
    if (t->kind == T_MAYBE && real_type(t->a)->kind == T_TEXT) {
        out("%r(%v)", "t_put_maybe_text", n);      /* without the quotes that it has in a list */
        return;
    }
    out("%r(%v, %t)", "t_show", n, t);
}

/* --- constants in tables --- */

/* A list, pair or map with these items. Many constants stand in a table of their own. */
static void put_items(struct node *n, const char *name, const char *table_name, int first, int count)
{
    int all = count > 3;
    struct node *values[MOST_ARGS];
    int temps[MOST_ARGS];
    int i = 0;
    for (struct node *a = n->a; a; a = a->next) {
        all &= is_static(a);
    }
    if (all) {
        int number = data_number();
        struct buffer row = { NULL, 0, 0 };
        struct buffer *kept = to;
        const char *before = "";
        to = &row;                         /* the texts in it write into data, too */
        for (struct node *a = n->a; a; a = a->next) {
            out("%s%v", before, a);
            before = ++i % 9 ? ", " : ",\n    ";
        }
        out("%s", "");
        row.at[row.length] = 0;
        to = &data;
        out("static int l%d[] = { %s };\n", number, row.at);
        to = kept;
        dos_free(row.at);
        out("%r(%d, %d, l%d)", table_name, first, count, number);
        return;
    }
    if (count > MOST_ARGS) {
        /* A long list with values in it that are worked out: one by one. */
        int x = temporary();
        if (n->kind == N_MAP) {
            out("(t%d = %r(%d)", x, "t_map_new", n->op ? 4 * first : first);
        } else {
            out("(t%d = %r(0, %d, %d)", x, "t_list_new", first, n->at);
        }
        for (struct node *a = n->a; a; a = a->next) {
            if (n->kind == N_MAP && n->op == 0) {
                out(", %r(t%d, %v, %v, %d)", "t_map_set", x, a, a->next, a->at);
                a = a->next;
            } else {
                out(", %r(t%d, %v, %d)", n->kind == N_MAP ? "t_set_add" : "t_add", x, a, a->at);
            }
        }
        out(", t%d)", x);
        return;
    }
    for (struct node *a = n->a; a; a = a->next) {
        values[i++] = a;
    }
    out("(");
    hoist(values, count, temps);
    out("%r(%d, %d", name, first, count);
    put_args(values, temps, 0, count, ", ");
    out("))");
}

static int length_of(struct node *list)
{
    int count = 0;
    for (; list; list = list->next) {
        count++;
    }
    return count;
}

/* --- function values --- */

/* The variables that go along stand behind the address of the code. */
static void put_closure(struct node *n)
{
    struct fun *f = n->fun;
    int count = 0;
    for (struct capture *c = f->captures; c; c = c->next) {
        count++;
    }
    if (count == 0) {
        int number = data_number();
        struct buffer *kept = to;
        to = &data;
        out("static int w%d[] = { (int)%f };\n", number, f);
        to = kept;
        out("(int)w%d", number);
        return;
    }
    out("%r(1, %d, (int)%f", "t_tuple", count + 1, f);
    for (struct capture *c = f->captures; c; c = c->next) {
        out(c->inner->boxed ? ", %n" : ", %a", c->outer);
    }
    out(")");
}

/* A function of the program as a value: a small function in between drops the block that it does not need. */
static void put_wrapper(struct fun *f)
{
    if (f->wrapped == 0) {
        struct buffer *kept = to;
        int i = 0;
        f->wrapped = data_number();
        to = &data;
        out("static int w%d_code(int env", f->wrapped);
        for (struct types *t = f->args; t; t = t->next) {
            out(", int a%d", ++i);
        }
        out(")\n{\n    return %f(", f);
        for (int k = 1; k <= i; k++) {
            out(k > 1 ? ", a%d" : "a%d", k);
        }
        out(");\n}\nstatic int w%d[] = { (int)w%d_code };\n", f->wrapped, f->wrapped);
        to = kept;
    }
    out("(int)w%d", f->wrapped);
}

/* --- everything --- */

void put_variable(struct sym *s)
{
    out(s->boxed ? "*(int *)%n" : "%n", s);
}

/* A list of its numbers. */
static void put_range(struct node *r)
{
    if (r->c) {
        out("%r(%v, %v, %v, %d)", "t_range_by", r->a, r->b, r->c, r->at);
    } else {
        put_two("t_range", r->a, r->b, r->at);
    }
}

static void put_convert(struct node *n)
{
    struct type *from = real_type(n->a->type);
    struct type *t = real_type(n->type);
    switch (t->kind) {
    case T_REAL:
        if (is_whole(from)) {
            if (n->a->kind == N_INT) {
                float f = n->a->value;
                out("%d", *(int *)&f);
            } else {
                out("%r(%v)", "__ffrom", n->a);
            }
            return;
        }
        break;
    case T_DECIMAL:
        if (is_whole(from)) {
            out("%r(%v)", "t_dec_from", n->a);
            return;
        }
        break;
    case T_BIG:
        if (is_whole(from)) {
            out("%r(%v)", "t_big_from", n->a);
            return;
        }
        break;
    case T_LIST:
        if (from->kind == T_RANGE) {
            put_range(n->a);
            return;
        }
        break;
    case T_TRYTE:
    case T_TRIT:
        if (from->kind == T_INT || from->kind == T_TRYTE && t->kind == T_TRIT) {
            out("%r(%v, %d, %d)", "t_fit", n->a, t->kind == T_TRIT ? 1 : 9841, n->at);
            return;
        }
        break;
    case T_MAYBE:
        if (from->kind == T_NOTHING) {
            out("%d", nothing_of(t));
            return;
        }
        if (from->kind != T_MAYBE && is_boxed(t)) {
            out("%r(%v)", "t_box", n->a);
            return;
        }
    }
    put_value(n->a);
}

/* match with a value: conditions behind each other. */
static void put_choice(struct node *n)
{
    int x = temporary();
    out("(t%d = %v", x, n->a);
    for (struct node *arm = n->b; arm; arm = arm->next) {
        out(arm == n->b ? ", " : " : ");
        if (arm->next) {
            put_arm(arm, n->a->type, x);
            out(" ? %v", arm->b);
        } else {
            /* The check has seen that this one takes all that is left; only its names are needed. */
            out("(");
            put_arm(arm, n->a->type, x);
            out(", %v)", arm->b);
        }
    }
    out(")");
}

void put_value(struct node *n)
{
    look_at_stack();
    if (is_test(n)) {
        out("(");
        put_test_of(n, 0);
        out(" ? 1 : -1)");
        return;
    }
    switch (n->kind) {
    case N_INT:
    case N_REAL:
    case N_TRUTH:
        out(n->value < 0 ? "(%d)" : "%d", n->value);
        return;
    case N_DECIMAL: {
        struct buffer *kept = to;
        int number = data_number();
        to = &data;
        out("static int d%d[] = { %d, %d };\n", number, n->high, n->value);
        to = kept;
        out("(int)d%d", number);
        return;
    }
    case N_STRING:
        put_string(n);
        return;
    case N_TEXT: {
        int x = temporary();
        out("(t%d = %r(%d), ", x, "t_open", n->at);
        put_show(n);
        out(", %r(t%d))", "t_close", x);
        return;
    }
    case N_NOTHING:
        out("%d", nothing_of(n->type));
        return;
    case N_LIST:
        if (n->a && n->a->kind == N_RANGE && n->a->next == NULL) {
            put_range(n->a);
            return;
        }
        put_items(n, "t_list_of", "t_list_words", scans(n->type->a), length_of(n->a));
        return;
    case N_TUPLE:
        put_items(n, "t_tuple", "t_tuple_words", 1, length_of(n->a));
        return;
    case N_MAP:
        if (is_a_set(n->type)) {
            put_items(n, "t_set_of", "t_set_words", real_type(n->type->a)->kind == T_TEXT, length_of(n->a));
            return;
        }
        put_items(n, "t_map_of", "t_map_words", (real_type(n->type->a)->kind == T_TEXT) + 3 * scans(n->type->b), length_of(n->a));
        return;
    case N_NAME:
        if (n->sym->kind == S_FUN) {
            put_wrapper(n->fun);
            return;
        }
        if (n->op == K_WATCH_BOX) {
            out("%n", n->sym);
            return;
        }
        {
            int told = put_reads(n);
            if (n->type->kind != T_MAYBE && real_type(n->sym->type)->kind == T_MAYBE && is_boxed(n->sym->type)) {
                out("*(int *)%a", n->sym);
            } else {
                out("%a", n->sym);
            }
            out(told ? ")" : "");
        }
        return;
    case N_SELF:
        out("%a", n->sym);
        return;
    case N_MEMBER:
        put_member(n);
        return;
    case N_INDEX: {
        struct type *t = real_type(n->a->type);
        if (n->sym) {
            put_method(n, n->sym, n->fun, n->a, n->b, 0);
        } else if (n->b->kind == N_RANGE) {
            struct node *values[3];
            int temps[3];
            values[0] = n->a;
            values[1] = n->b->a;
            values[2] = n->b->b;
            out("(");
            hoist(values, 3, temps);
            out("%r(", t->kind == T_TEXT ? "t_part" : "t_list_part");
            put_args(values, temps, 0, 3, "");
            out(", %d))", n->at);
        } else if (t->kind == T_TUPLE) {
            out("((int *)%v)[%d]", n->a, bare(n->b)->value);
        } else if (is_whole(t)) {
            if (n->b->kind == N_INT) {
                out("__trit(%v, %d)", n->a, n->b->value);
            } else {
                put_two("t_trit", n->a, n->b, n->at);
            }
        } else {
            put_two(t->kind == T_TEXT ? "t_letter" : t->kind == T_MAP ? "t_map_at" : t->kind == T_POINTER ? told_by(t, 0) ? "t_follow_told" : "t_follow" : "t_at", n->a, n->b, n->at);
        }
        return;
    }
    case N_ROW:
    case N_CALL:
        put_call(n);
        return;
    case N_BINARY:
        put_binary(n);
        return;
    case N_UNARY:
        if (n->sym) {
            put_method(n, n->sym, n->fun, n->a, NULL, 0);
        } else if (n->type->kind == T_REAL) {
            out("%r(%v)", "__fneg", n->a);
        } else if (n->type->kind == T_DECIMAL) {
            out("%r(%v)", "t_dec_neg", n->a);
        } else if (n->type->kind == T_BIG) {
            out("%r(%v)", "t_big_neg", n->a);
        } else {
            out("(-%v)", n->a);            /* turns every trit round, so ~x is the same */
        }
        return;
    case N_REGION:
        out("%r(%v, ", "t_region", n->a);
        if (n->b) {
            out("%v, ", n->b);
        } else {
            out("0, ");
        }
        if (n->c) {
            out("%v, 1, %d)", n->c, n->at);
        } else {
            out("0, 0, %d)", n->at);
        }
        return;
    case N_ADDRESS:
        put_address(n);
        return;
    case N_NOT:
        out("(-%v)", n->a);
        return;
    case N_AND:
    case N_OR:
        if (harmless(n->b)) {
            put_operator(n->a, n->kind == N_AND ? "&" : "|", n->b);
        } else {
            int x = temporary();
            if (n->kind == N_AND) {
                out("((t%d = %v) < 0 ? -1 : t%d & %v)", x, n->a, x, n->b);
            } else {
                out("((t%d = %v) > 0 ? 1 : t%d | %v)", x, n->a, x, n->b);
            }
        }
        return;
    case N_CHOOSE:
        out("(%y ? %v : %v)", n->a, n->b, n->c);
        return;
    case N_SYSTEM:
        put_system(n);
        return;
    case N_WAIT:
        put_wait(n, temporary());
        return;
    case N_ASK:
        out("%r(%v)", "t_ask", n->a);
        return;
    case N_CONVERT:
        put_convert(n);
        return;
    case N_FN:
        put_closure(n);
        return;
    case N_EACH: {
        const char *before = "(";
        out("%f", n->fun);
        for (struct capture *c = n->fun->captures; c; c = c->next) {
            out(c->inner->boxed ? "%s%n" : "%s%a", before, c->outer);
            before = ", ";
        }
        out(*before == '(' ? "()" : ")");
        return;
    }
    case N_MATCH:
        put_choice(n);
        return;
    case N_SAFE: {
        int x = temporary();
        n->d->value = x;
        out("((t%d = %v) != %d ? %v : %d)", x, n->a, nothing_of(n->a->type), n->b, nothing_of(n->type));
        return;
    }
    case N_WITH: {
        int x = temporary();
        struct class *c = n->type->class;
        if (c->kind == C_PACKED) {
            out("(t%d = %v", x, n->a);
        } else {
            out("(t%d = %r(%v, %d)", x, "t_clone", n->a, n->at);
        }
        for (struct node *a = n->d; a; a = a->next) {
            struct node temp;
            struct node field;
            memset(&temp, 0, sizeof(temp));
            memset(&field, 0, sizeof(field));
            temp.kind = N_TEMP;
            temp.type = n->type;
            temp.value = x;
            field.kind = N_MEMBER;
            field.at = a->at;
            field.a = &temp;
            field.sym = a->sym;
            out(", ");
            put_store(&field, a->a);
        }
        if (c->kind == C_CLASS) {
            char copy[14];
            sprintf(copy, "t%d", x);
            put_watched_class(c, copy, 1);
            put_new_object(c, copy, ", ", "");
            if (tells_new(c)) {
                touch();
            }
        }
        out(", t%d)", x);
        return;
    }
    case N_TEMP:
        out(n->op ? "((int *)t%d)[%d]" : "t%d", n->value, n->op - 1);
        return;
    case N_PUT:
        /* a packed record in which one field is changed; see put_store */
        if (n->op) {
            out("(%v - (((%v >> %d) @ %d) << %d) + (t%d << %d))", n->a, n->a, n->op, n->high, n->op, n->value, n->op);
        } else {
            out("(%v - (%v @ %d) + t%d)", n->a, n->a, n->high, n->value);
        }
        return;
    case N_PUT_TRIT:
        out("%r(%v, t%d, t%d, %d)", "t_put_trit", n->a, n->value, n->high, n->at);
        return;
    }
    error(n->at, "this expression is not there yet");
}

/* --- patterns --- */

/* The subject as a value of the type behind the ?. */
static void put_subject(struct type *t, int subject)
{
    out(t->kind == T_MAYBE && is_boxed(t) ? "*(int *)t%d" : "t%d", subject);
}

static void put_equal(struct type *plain, struct type *t, int subject, struct node *value, const char *op)
{
    if (is_word(plain)) {
        put_subject(t, subject);
        out(" %s %v", op, value);
    } else {
        out("%r(", plain->kind == T_TEXT ? "t_compare_text" : plain->kind == T_REAL ? "__fcmp" : "t_compare");
        put_subject(t, subject);
        out(", %v", value);
        if (plain->kind != T_TEXT && plain->kind != T_REAL) {
            out(", %t", plain);
        }
        out(") %s 0", op);
    }
}

void put_test(struct node *n, struct type *t, int subject)
{
    struct type *plain = real_kind(t);
    t = real_type(t);
    if (n->kind == N_ELSE) {
        out("1");
        return;
    }
    if (n->kind == N_NOTHING || n->kind == N_CONVERT && n->a->kind == N_NOTHING) {
        out("t%d == %d", subject, nothing_of(t));
        return;
    }
    if (t->kind == T_MAYBE) {
        out("t%d != %d && ", subject, nothing_of(t));
    }
    switch (n->kind) {
    case N_SIGN:
        if (is_whole(plain)) {
            put_subject(t, subject);
        } else {
            out("%r(", plain->kind == T_REAL ? "t_real_sign" : plain->kind == T_BIG ? "t_big_sign" : "t_dec_sign");
            put_subject(t, subject);
            out(")");
        }
        out(n->value > 0 ? " > 0" : " < 0");
        return;
    case N_TRITS:
        if (n->high == 0) {
            out("1");
            return;
        }
        out("(");
        put_subject(t, subject);
        out(" @ %d) == %d", n->high, n->value);
        return;
    case N_IS:
        if (n->sym->class->kind == C_ROLE) {
            out("%r(t%d, %d)", "t_has_role", subject, n->sym->class->number);
        } else {
            want_class(n->sym->class);
            out("%r(t%d, k_%c)", "t_is", subject, n->sym->class->name);
        }
        return;
    case N_RANGE:
        put_equal(plain, t, subject, n->a, ">=");
        out(" && ");
        put_equal(plain, t, subject, n->b, "<=");
        return;
    }
    put_equal(plain, t, subject, n, "==");
}

void put_arm(struct node *arm, struct type *t, int subject)
{
    int open = arm->c != NULL;
    struct node *p = arm->a;
    out("(");
    if (p && p->next) {
        const char *before = open ? "(" : "";
        for (; p; p = p->next) {
            out("%s(", before);
            put_test(p, t, subject);
            out(")");
            before = " || ";
        }
        out(open ? ")" : "");
    } else if (p) {
        put_test(p, t, subject);
    } else {
        out("1");
    }
    p = arm->a;
    if (p && p->kind == N_IS && p->b) {
        local(p->b->sym);
        out(" && (%n = t%d, 1)", p->b->sym, subject);
    } else if (p && p->kind == N_IS && p->a) {
        struct sym *field = p->sym->class->members;
        for (struct node *x = p->a; x; x = x->next, field = field->below) {
            if (x->sym) {
                local(x->sym);
                out(" && (%n = ((struct c_%c *)t%d)->%c_, 1)", x->sym, p->sym->class->name, subject, field->name);
            }
        }
    } else if (p && p->kind == N_TRITS) {
        for (struct node *b = p->a; b; b = b->next) {
            local(b->sym);
            out(" && (%n = ", b->sym);
            put_subject(real_type(t), subject);
            if (b->value) {
                out(" >> %d", b->value);
            }
            if (b->value + b->high < 18) {
                out(" @ %d", mask_of(b->high));
            }
            out(", 1)");
        }
    }
    if (arm->c) {
        out(" && %y", arm->c);
    }
    out(")");
}

/* --- new values for variables --- */

void put_store(struct node *target, struct node *value)
{
    struct type *t;
    switch (target->kind) {
    case N_NAME:
        out("%a = %v", target->sym, value);
        return;
    case N_SYSTEM:
        put_system_store(target, value);
        return;
    case N_TEMP:
        out("t%d = %v", target->value, value);
        return;
    case N_MEMBER:
        if (target->a->type->kind == T_POINTER) {
            struct node *both[2];
            both[0] = target->a;
            both[1] = value;
            put_hoisted(told_by(target->a->type, 1) ? "t_put_value_told" : "t_put_value", both, 2, target->at);
            return;
        }
        if (target->a->type->kind == T_PACKED) {
            /* The old trits go out, the new ones come in: only the field changes. */
            struct sym *s = target->sym;
            struct node whole;
            int mask = mask_of(s->tree->value);
            int x = temporary();
            out("t%d = %r(%v, %d, %d), ", x, "t_fit", value, mask, target->at);
            memset(&whole, 0, sizeof(whole));
            whole.kind = N_PUT;
            whole.at = target->at;
            whole.a = target->a;
            whole.value = x;
            whole.high = mask;
            whole.op = s->number;
            whole.type = target->a->type;
            put_store(target->a, &whole);
            return;
        }
        if (target->a->type->kind == T_STRUCT) {
            put_struct_store(target, value);
            return;
        }
        want_class(target->a->type->class);
        if (target->a->effect == 2 || value->effect == 2 && target->a->effect) {
            int x = temporary();
            out("t%d = %v, ((struct c_%c *)t%d)->%c_ = %v", x, target->a, target->a->type->class->name, x, target->sym->name, value);
            return;
        }
        put_field(target);
        out(" = %v", value);
        return;
    case N_INDEX: {
        struct node *values[3];
        int temps[3];
        t = real_type(target->a->type);
        values[0] = target->a;
        values[1] = target->b;
        values[2] = value;
        if (is_whole(t)) {
            struct node whole;
            int x = temporary();
            int y = temporary();
            out("t%d = %v, t%d = %v, ", x, target->b, y, value);
            memset(&whole, 0, sizeof(whole));
            whole.kind = N_PUT_TRIT;
            whole.at = target->at;
            whole.a = target->a;
            whole.value = x;
            whole.high = y;
            whole.type = target->a->type;
            put_store(target->a, &whole);
            return;
        }
        hoist(values, 3, temps);
        out("%r(", t->kind == T_MAP ? "t_map_set" : t->kind == T_POINTER ? told_by(t, 1) ? "t_put_at_told" : "t_put_at" : "t_set");
        put_args(values, temps, 0, 3, "");
        out(", %d)", target->at);
        return;
    }
    }
    error(target->at, "this cannot get a new value");
}
