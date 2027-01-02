/* call.c - calls: functions of the program, methods, new objects, and what is built in. */
#include "tct.h"

/* What a built-in function wants: one letter for each argument. i int, r real, t text, l list, m map, n number,
   p pointer, * anything, I and T an int or a text that may be left out, and see the cases below. screen.line is what the program writes;
   the library has it as t_picture_line. */
static const struct { const char *name; char what; char *args; } known_names[] = {
    { "min", B_MIN, "**" }, { "max", B_MAX, "**" }, { "agree", B_AGREE, "**" }, { "abs", B_ABS, "n" }, { "sign", B_SIGN, "n" },
    { "int", B_INT, "*" }, { "real", B_REAL, "*" }, { "text", B_TEXT, "*" }, { "decimal", B_DECIMAL, "*" },
    { "tryte", B_TRYTE, "i" }, { "trit", B_TRIT, "*" }, { "truth", B_TRUTH, "*" }, { "sum", B_SUM, "l" },
    { "count", B_COUNT, "l" }, { "least", B_LEAST, "l" }, { "most", B_MOST, "l" }, { "first", B_FIRST, "l" }, { "any", B_ANY, "l" },
    { "all", B_ALL, "l" }, { "trits", B_TRITS, "i" }, { "cycles", B_CYCLES, "" }, { "random", B_RANDOM, "ii" },
    { "char", B_CHAR, "i" }, { "list", B_LIST, "i*" }, { "args", B_ARGS, "" }, { "sleep", B_SLEEP, "i" }, { "time", B_TIME, "" },
    { "sqrt", B_SQRT, "r" }, { "sin", B_SIN, "r" }, { "cos", B_COS, "r" }, { "tan", B_TAN, "r" }, { "atan", B_ATAN, "r" },
    { "cbrt", B_CBRT, "r" }, { "log2", B_LOG2, "r" }, { "log3", B_LOG3, "r" },
    { "exp", B_EXP, "r" }, { "log", B_LOG, "r" }, { "floor", B_FLOOR, "r" }, { "ceil", B_CEIL, "r" }, { "round", B_ROUND, "r" },
    { "save", B_SAVE, "t*" }, { "append", B_APPEND, "t*" }, { "bytes", B_BYTES, "nt" }, { "delete", B_DELETE, "t" }, { "beep", B_BEEP, "iiII" },
    { "send", B_SEND, "tii" }, { "send_serial", B_SEND_SERIAL, "t" }, { "start_counter", B_COUNTER, "iii" }, { "count_pulses", B_PULSES, "ii" }, { "stop_counter", B_HALT, "i" },
    { "gui_do", B_GUI, "iiiiiiiitt" }, { "gui_add", B_GUI_ADD, "ii**" }, { "gui_ask", B_GUI_ASK, "itt" },
    { "clear_screen", B_CLEAR, "" }, { "move_to", B_CURSOR, "ii" }, { "colour", B_COLOUR, "ii" },
    { "collect", B_COLLECT, "" }, { "set", B_SET, "*" },
    { "screen.clear", B_PICTURE, "I" }, { "screen.pixel", B_PICTURE, "iii" }, { "screen.at", B_PICTURE_ASK, "ii" },
    { "screen.line", B_PICTURE, "iiiii" }, { "screen.box", B_PICTURE, "iiiii" }, { "screen.fill", B_PICTURE, "iiiii" },
    { "screen.circle", B_PICTURE, "iiii" }, { "screen.disc", B_PICTURE, "iiii" }, { "screen.draw", B_PICTURE, "iiti" },
    { "screen.art", B_PICTURE, "iitiII" },
    { "screen.rgb", B_PICTURE_ASK, "iii" }, { "screen.palette", B_PICTURE, "iiii" }, { "screen.show", B_PICTURE, "" },
    { "upper", M_UPPER, "t" }, { "lower", M_LOWER, "t" }, { "trim", M_TRIM, "t" }, { "split", M_SPLIT, "tt" },
    { "replace", M_REPLACE, "ttt" }, { "repeat", M_REPEAT, "ti" }, { "starts", M_STARTS, "tt" }, { "ends", M_ENDS, "tt" }, { "like", M_LIKE, "tt" }, { "held", B_HELD, "t" },
    { "find", M_FIND, "**" }, { "code", M_CODE, "t" }, { "to_int", M_TO_INT, "t" }, { "to_real", M_TO_REAL, "t" },
    { "add", M_ADD, "l*" }, { "insert", M_INSERT, "li*" }, { "remove", M_REMOVE, "**" }, { "pop", M_POP, "l" },
    { "clear", M_CLEAR, "*" }, { "copy", M_COPY, "*" }, { "fill", M_FILL, "l*" }, { "sort", M_SORT, "l" },
    { "reverse", M_REVERSE, "l" }, { "join", M_JOIN, "lT" }, { "last", M_LAST, "l" }, { "keys", M_KEYS, "m" },
    { "values", M_VALUES, "m" }, { "get", M_GET, "m*" }, { "pause", M_PAUSE, "w" }, { "resume", M_RESUME, "w" },
    { "int_at", M_INT_AT, "lit" }, { "real_at", M_REAL_AT, "lit" }, { "length", M_LENGTH, "*" },
    { "atan2", B_ATAN2, "rr" }, { "big", B_BIG, "*" }, { "run", B_RUN, "tT" }, { "pad", M_PAD, "tiT" }, { "pad_left", M_PAD_LEFT, "tiT" },
    { "index", M_INDEX, "**" }, { "shuffle", M_SHUFFLE, "l" }, { "sort_by", M_SORT_BY, "l*" }, { "numbered", M_NUMBERED, "l" },
    { "items", M_ITEMS, "m" }, { "from_csv", M_FROM_CSV, "tT" }, { "to_csv", M_TO_CSV, "lT" }, { "check", M_CHECK, "lt" },
    { "buffer", B_BUFFER, "*" }, { "pointer", B_POINTER, "ii" }, { "to_text", M_TO_TEXT, "pI" }, { "span", M_SPAN, "pi" },
    { "set_text", M_SET_TEXT, "pt" },
    { "big_at", M_BIG_AT, "lit" }, { "to_set", M_TO_SET, "l" }, { "to_list", M_TO_LIST, "m" }
};
#define KNOWN (sizeof(known_names) / sizeof(known_names[0]))

static int place_of(struct name *name)
{
    if (name->built == 0) {
        name->built = -1;
        for (int i = 0; i < KNOWN; i++) {
            if (strcmp(known_names[i].name, name->text) == 0) {
                name->built = i + 1;
            }
        }
    }
    return name->built - 1;
}

/* What a name means that is built in, M_ for methods; 0 when it is none. */
int builtin(struct name *name)
{
    int i = place_of(name);
    return i < 0 ? B_NONE : known_names[i].what;
}

/* --- arguments of functions of the program --- */

static struct node *argument(struct node *value)
{
    struct node *n = get(sizeof(struct node));
    n->kind = N_ARG;
    n->at = value->at;
    n->a = value;
    return n;
}

static struct node *fresh(struct node *value)
{
    struct node *n = get(sizeof(struct node));
    *n = *value;
    n->next = NULL;
    return n;
}

static int is_simple(struct node *n)
{
    switch (n->kind) {
    case N_INT: case N_REAL: case N_DECIMAL: case N_STRING: case N_TRUTH: case N_NOTHING:
        return 1;
    case N_LIST: case N_MAP:
        return n->a == NULL;
    }
    return 0;
}

static void wrong_count(struct node *n, struct node *params, const char *what, int given)
{
    char names[120];
    int count = 0;
    names[0] = 0;
    for (struct node *p = params; p; p = p->next) {
        strlcat(names, count++ ? ", " : " (", sizeof(names));
        strlcat(names, p->name->text, sizeof(names));
    }
    strlcat(names, count ? ")" : "", sizeof(names));
    error(n->at, "%s takes %d argument%s%s, and here %s %d", what, count, count == 1 ? "" : "s", names, given == 1 ? "is" : "are", given);
}

/* Puts the arguments of a call into the order of the parameters: n->d. Returns 0 after a mistake. */
int arrange(struct node *n, struct node *params, const char *what)
{
    struct node **last = &n->d;
    int count = 0;
    int given = 0;
    int named = 0;
    n->d = NULL;
    for (struct node *a = n->b; a; a = a->next) {
        given++;
        if (a->kind == N_NAMED) {
            struct node *p = params;
            named = 1;
            while (p && p->name != a->name) {
                p = p->next;
            }
            if (p == NULL) {
                error(a->at, "%s has no argument %n", what, a->name);
                return 0;
            }
        } else if (named) {
            error(a->at, "arguments without a name come before those with one");
            return 0;
        }
    }
    for (struct node *p = params; p; p = p->next, count++) {
        struct node *value = NULL;
        int i = 0;
        for (struct node *a = n->b; a; a = a->next, i++) {
            if (a->kind == N_NAMED ? a->name == p->name : i == count) {
                if (value) {
                    error(a->at, "the argument %n is there twice", p->name);
                    return 0;
                }
                value = a->kind == N_NAMED ? a->a : a;
            }
        }
        if (value == NULL) {
            if (p->b == NULL) {
                wrong_count(n, params, what, given);
                return 0;
            }
            if (!is_simple(p->b)) {
                error(p->b->at, "an argument that may be left out has a simple value: a number, a text, a truth, nothing, [] or {}");
                return 0;
            }
            value = fresh(p->b);
            value->at = n->at;
        }
        *last = argument(value);
        last = &(*last)->next;
    }
    if (given > count) {
        wrong_count(n, params, what, given);
        return 0;
    }
    return 1;
}

/* Gives the arguments of n the types that f wants. */
void check_args(struct node *n, struct types *types, struct node *params)
{
    char what[90];
    int i = 1;
    for (struct node *a = n->d; a && types; a = a->next, types = types->next, i++) {
        if (params) {
            sprintf(what, "the argument %s", params->name->text);
            params = params->next;
        } else {
            sprintf(what, "argument %d", i);
        }
        check_as(&a->a, types->type, what);
    }
}

/* Whatever is wrong with a call, its arguments are looked at. */
static struct type *only_args(struct node *n)
{
    for (struct node **p = &n->b; *p; p = &(*p)->next) {
        check((*p)->kind == N_NAMED ? &(*p)->a : p, NULL);
    }
    return &t_error;
}

static struct type *result_of(struct fun *f)
{
    return f->result ? real_type(f->result) : &t_error;
}

static struct type *call_function(struct node *n, struct sym *s)
{
    struct types *types = NULL;
    struct node *p = s->tree->a;
    if (!arrange(n, p, s->name->text)) {
        return only_args(n);
    }
    for (struct node *a = n->d; a; a = a->next, p = p->next) {
        struct type *t = p->a ? type_from(p->a) : NULL;
        char what[90];
        sprintf(what, "the argument %s", p->name->text);
        if (t) {
            check_as(&a->a, t, what);
        } else {
            t = check_plain(&a->a);
            if (t->kind == T_NOTHING) {
                error(a->a->at, "nothing does not say what %n is; write its type: fun %n(%n: text?)", p->name, s->name, p->name);
                t = &t_error;
            } else if (t->kind == T_RANGE) {
                t = list_of(&t_int);
                convert(&a->a, t, what);
            }
        }
        types = types_add(types, t);
    }
    n->op = CALL_FUN;
    n->fun = instance(s, types, n->at);
    n->effect = 2;
    return result_of(n->fun);
}

/* The fields as arguments, for packed records and the cases of a choice. */
static struct node *fields_as_params(struct class *c, struct types **types)
{
    struct node *params = NULL;
    struct node **last = &params;
    *types = NULL;
    for (struct sym *s = c->members; s; s = s->below) {
        struct node *p = get(sizeof(struct node));
        p->kind = N_PARAM;
        p->name = s->name;
        if (c->kind == C_PACKED) {
            p->b = node(N_INT);
        }
        *last = p;
        last = &p->next;
        *types = types_add(*types, c->kind != C_PACKED ? field_type(s) : s->type->kind == T_TRIT ? &t_trit : &t_int);
    }
    return params;
}

static struct type *call_maker(struct node *n, struct class *c)
{
    struct sym *maker;
    if (c->kind == C_ROLE) {
        error(n->at, "%n is a role; objects are made from classes that have it", c->name);
        return only_args(n);
    }
    if (c->kind == C_ROW) {
        error(n->at, "%n is a table, and its lines are fixed", c->name);
        return only_args(n);
    }
    prepare_class(c);
    n->op = CALL_NEW;
    n->sym = c->sym;
    n->effect = 1;
    if (c->kind == C_CHOICE) {
        error(n->at, "%n is a choice; one of its cases is made", c->name);
        return only_args(n);
    }
    if (c->kind == C_STRUCT && !struct_is_known(c, n->at)) {
        return only_args(n);
    }
    if (c->kind == C_PACKED || c->kind == C_CASE || c->kind == C_STRUCT) {
        /* Colour(red: 13, green: 0, blue: -13) */
        struct types *types;
        struct node *params = c->kind == C_STRUCT ? struct_params(c, &types) : fields_as_params(c, &types);
        if (!arrange(n, params, c->name->text)) {
            only_args(n);
            return object_of(c);
        }
        check_args(n, types, params);
        for (struct node *a = n->d; a; a = a->next) {
            n->effect = a->a->effect > n->effect ? a->a->effect : n->effect;
        }
        return object_of(c);
    }
    c->used = 1;
    note_watches(c, n->at);
    maker = maker_of(c);
    n->effect = 2;
    if (!arrange(n, maker ? maker->tree->a : NULL, c->name->text)) {
        only_args(n);
        return object_of(c);
    }
    if (maker) {
        n->fun = method_fun(maker, n->at);
        check_args(n, n->fun->args, maker->tree->a);
    } else {
        note_use(NULL, c->init, n->at, 0);
    }
    return object_of(c);
}

static struct type *call_method(struct node *n, struct sym *s, struct node *object, int direct)
{
    if (s->hidden && !(inside && is_child(inside, s->class))) {
        error(n->at, "%n is hidden inside of %n", s->name, s->class->name);
    }
    if (!arrange(n, s->tree->a, s->name->text)) {
        return only_args(n);
    }
    n->op = direct ? CALL_DIRECT : CALL_METHOD;
    n->sym = s;
    n->c = object;
    n->fun = method_fun(s, n->at);
    n->effect = 2;
    check_args(n, n->fun->args, s->tree->a);
    return result_of(n->fun);
}

static struct type *call_value(struct node *n, struct type *t)
{
    int given = 0;
    int wanted = 0;
    struct node **last = &n->d;
    if (t->kind == T_ERROR) {
        return only_args(n);
    }
    if (t->kind != T_FN) {
        if (t->kind == T_MAYBE && real_type(t->a)->kind == T_FN) {
            error(n->at, "this function may be nothing: ask 'is nothing' first");
        } else {
            error(n->at, "only functions are called, and this is %t", t);
        }
        return only_args(n);
    }
    n->d = NULL;
    for (struct node *a = n->b; a; a = a->next) {
        if (a->kind == N_NAMED) {
            error(a->at, "the arguments of a function value have no names");
            return only_args(n);
        }
        *last = argument(a);
        last = &(*last)->next;
        given++;
    }
    for (struct types *l = t->list; l; l = l->next) {
        wanted++;
    }
    if (given != wanted) {
        error(n->at, "this function takes %d argument%s, and here %s %d", wanted, wanted == 1 ? "" : "s", given == 1 ? "is" : "are",
              given);
        return only_args(n);
    }
    check_args(n, t->list, NULL);
    n->op = CALL_VALUE;
    n->effect = 2;
    return real_type(t->b);
}

/* --- what is built in --- */

static struct type *no_use(struct node *n, struct name *name, struct type *t)
{
    if (t->kind != T_ERROR) {
        error(n->at, "%n does not work with %t", name, t);
    }
    return &t_error;
}

static const char *const wanted_letters = "*irtnlmT";
static const char *const wanted_words[] = { "a value", "an int", "a real", "a text", "a number", "a list", "a map", "a text" };

/* Arguments are in n->d, the first one is the object of a method. */
static struct type *check_builtin(struct node *n, struct name *name, int what)
{
    struct node *a = n->d;
    struct node *b = a ? a->next : NULL;
    struct node *c = b ? b->next : NULL;
    struct type *t = a ? a->a->type : NULL;
    struct type *item = t && t->kind == T_LIST ? real_type(t->a) : NULL;
    struct type *both;
    int whole = t && is_whole(t);
    n->effect = 1;
    switch (what) {
    case B_MIN:
    case B_MAX:
        both = common(t, b->a->type);
        if (both == NULL || !comparable(both) || both->kind == T_MAYBE) {
            if (t->kind != T_ERROR && b->a->type->kind != T_ERROR) {
                error(n->at, "%n needs two values that can be compared, found %t and %t", name, t, b->a->type);
            }
            return &t_error;
        }
        convert(&a->a, both, "min");
        convert(&b->a, both, "min");
        return both;
    case B_AGREE:
        both = common(t, b->a->type);
        if (both == NULL || !is_whole(both) && both->kind != T_TRUTH) {
            return no_use(n, name, t);
        }
        return both;
    case B_ABS:
        return whole ? &t_int : t;
    case B_SIGN:
        return &t_trit;
    case B_INT:
        return is_number(t) || t->kind == T_TRUTH || t->kind == T_TEXT || t->kind == T_PACKED ? &t_int : no_use(n, name, t);
    case B_REAL:
        return is_number(t) || t->kind == T_TEXT ? &t_real : no_use(n, name, t);
    case B_DECIMAL:
        return is_number(t) && t->kind != T_BIG || t->kind == T_TEXT ? &t_decimal : no_use(n, name, t);
    case B_BIG:
        return is_number(t) || t->kind == T_TEXT ? &t_big : no_use(n, name, t);
    case B_RUN: {
        struct type *both_of = type_new(T_TUPLE, NULL, NULL);
        both_of->list = types_add(types_add(NULL, &t_int), &t_text);
        n->effect = 2;
        return both_of;
    }
    case B_BUFFER:
        return whole || t->kind == T_TEXT ? pointer_to(&t_tryte) : no_use(n, name, t);
    case B_POINTER:
        if (!trusted) {
            error(n->at, "a pointer to an address is only for programs with 'trusted' on the first line");
        }
        return pointer_to(&t_tryte);
    case M_SPAN:
        return t;
    case M_SET_TEXT:
        n->effect = 2;
        return real_type(t->a)->kind == T_TRYTE ? &t_none : no_use(n, name, t);
    case M_TO_TEXT:
        return real_type(t->a)->kind == T_TRYTE ? &t_text : no_use(n, name, t);
    case B_TEXT:
        return &t_text;
    case B_TRYTE:
        return &t_tryte;
    case B_TRIT:
        return whole || t->kind == T_TRUTH ? &t_trit : no_use(n, name, t);
    case B_TRUTH:
        return whole ? &t_truth : no_use(n, name, t);
    case B_SUM:
        if (item && is_number(item)) {
            return is_whole(item) ? &t_int : item;
        }
        return no_use(n, name, t);
    case B_COUNT:
        return &t_int;
    case B_LEAST:
    case B_MOST:
        return comparable(item) ? item : no_use(n, name, t);
    case B_FIRST:
    case M_LAST:
        return item;
    case B_ANY:
    case B_ALL:
        return item->kind == T_TRUTH ? &t_truth : no_use(n, name, t);
    case B_TRITS:
        return list_of(&t_trit);
    case B_CYCLES:
    case B_TIME:
        n->effect = 2;
        return &t_int;
    case B_COLLECT:
        n->effect = 2;
        return &t_int;
    case B_RANDOM:
        n->effect = 2;
        return &t_int;
    case B_PICTURE:
        n->effect = 2;
        return &t_none;
    case B_PICTURE_ASK:
        n->effect = 2;                     /* the next line can have drawn something else there */
        return &t_int;
    case B_CHAR:
        return &t_text;
    case B_LIST:
        if (b->a->type->kind == T_NOTHING) {
            error(b->a->at, "nothing does not say what else can be in this list");
            return &t_error;
        }
        return list_of(b->a->type);
    case B_ARGS:
        return list_of(&t_text);
    case B_GUI:
        n->effect = 2;
        system_used = 1;
        input_used = 1;
        return &t_int;
    case B_GUI_ASK:
        n->effect = 2;
        return maybe_of(&t_text);
    case B_SAVE: case B_APPEND:
        if (b->a->type->kind != T_LIST) {
            convert(&b->a, &t_text, name->text);
        } else if (!is_whole(real_type(b->a->type->a))) {
            convert(&b->a, list_of(&t_int), name->text);
        }
        n->effect = 2;
        return &t_none;
    case B_BYTES:
        return t->kind == T_DECIMAL ? no_use(n, name, t) : list_of(&t_int);
    case M_INT_AT: case M_REAL_AT: case M_BIG_AT: case M_CHECK:
        if (!is_whole(item)) {
            return no_use(n, name, t);
        }
        return what == M_INT_AT ? &t_int : what == M_REAL_AT ? &t_real : what == M_BIG_AT ? &t_big : &t_text;
    case B_DELETE: case B_SEND: case B_SEND_SERIAL: case B_GUI_ADD: case B_BEEP: case B_CLEAR: case B_CURSOR: case B_COLOUR:
    case B_SLEEP: case B_COUNTER: case B_PULSES: case B_HALT: case M_PAUSE: case M_RESUME:
        n->effect = 2;
        return &t_none;
    case B_SQRT: case B_SIN: case B_COS: case B_TAN: case B_ATAN: case B_ATAN2: case B_EXP: case B_LOG: case B_CBRT: case B_LOG2: case B_LOG3:
        return &t_real;
    case B_FLOOR: case B_CEIL: case B_ROUND:
        return &t_int;
    case M_UPPER: case M_LOWER: case M_TRIM: case M_REPLACE: case M_REPEAT: case M_PAD: case M_PAD_LEFT:
        return &t_text;
    case M_SPLIT:
        return list_of(&t_text);
    case M_STARTS: case M_ENDS: case M_LIKE: case B_HELD:
        return &t_truth;
    case M_FIND:
    case M_INDEX:
        convert(&b->a, t->kind == T_TEXT ? t : t->a, name->text);
        return what == M_INDEX ? &t_int : maybe_of(&t_int);
    case M_SHUFFLE:
        n->effect = 2;
        return &t_none;
    case M_SORT_BY: {
        struct type *f = b->a->type;
        if (f->kind != T_FN || f->list == NULL || f->list->next || !fits(item, f->list->type) || !comparable(f->b)) {
            error(b->a->at, "sort_by needs a function that gives a key for each item, something that has an order: fn(x) -> x.age; found %t", f);
            return &t_error;
        }
        forget_globals();
        n->effect = 2;
        return &t_none;
    }
    case M_NUMBERED:
    case M_ITEMS: {
        struct type *pair = type_new(T_TUPLE, NULL, NULL);
        pair->list = what == M_ITEMS ? types_add(types_add(NULL, t->a), t->b) : types_add(types_add(NULL, &t_int), item);
        return list_of(pair);
    }
    case M_FROM_CSV:
        return list_of(list_of(&t_text));
    case M_TO_CSV:
        convert(&a->a, list_of(list_of(&t_text)), "to_csv");
        return &t_text;
    case M_TO_SET:
        if (!is_whole(item) && item->kind != T_TEXT) {
            error(n->at, "a set has int or text in it, not %t", item);
            return &t_error;
        }
        return set_of(is_whole(item) ? &t_int : item);
    case M_TO_LIST:
        return list_of(t->a);
    case M_CODE:
        return &t_int;
    case M_TO_INT:
        return maybe_of(&t_int);
    case M_TO_REAL:
        return maybe_of(&t_real);
    case M_ADD:
        convert(&b->a, t->a, is_a_set(t) ? "an item of this set" : "an item of this list");
        n->effect = 2;
        return &t_none;
    case M_INSERT:
        convert(&c->a, t->a, "an item of this list");
        n->effect = 2;
        return &t_none;
    case M_REMOVE:
        n->effect = 2;
        if (t->kind == T_LIST) {
            convert(&b->a, &t_int, "the place");
            return item;
        }
        if (t->kind == T_MAP) {
            convert(&b->a, t->a, is_a_set(t) ? "an item of this set" : "the key");
            return &t_none;
        }
        return no_use(n, name, t);
    case M_POP:
        n->effect = 2;
        return item;
    case M_CLEAR:
        n->effect = 2;
        return t->kind == T_LIST || t->kind == T_MAP ? &t_none : no_use(n, name, t);
    case M_COPY:
        return t->kind == T_LIST || t->kind == T_MAP ? t : no_use(n, name, t);
    case M_FILL:
        convert(&b->a, t->a, "an item of this list");
        n->effect = 2;
        return &t_none;
    case M_SORT:
        n->effect = 2;
        return comparable(item) ? &t_none : no_use(n, name, t);
    case M_REVERSE:
        n->effect = 2;
        return &t_none;
    case M_JOIN:
        if (item->kind != T_TEXT && item->kind != T_ERROR && is_settled(item)) {
            error(n->at, "join needs a list of text, found %t; [\"{x}\" for x in ...] makes one", t);
        }
        return &t_text;
    case M_KEYS:
        return list_of(t->a);
    case M_VALUES:
        return list_of(t->b);
    case M_GET:
        convert(&b->a, t->a, "the key");
        return maybe_of(t->b);
    }
    return &t_error;
}

/* fn(x) -> any key */
static struct type *key_function(struct type *item)
{
    struct type *t = type_new(T_FN, NULL, unknown());
    t->list = types_add(NULL, item);
    return t;
}

static struct type *call_builtin(struct node *n, struct name *name, struct node *object)
{
    int i = place_of(name);
    int what = known_names[i].what;
    char *letters = known_names[i].args;
    struct node **last = &n->d;
    struct type *first;
    int wanted = 0;
    int most = strlen(letters);
    int given = 0;
    n->d = NULL;
    n->op = CALL_BUILTIN;
    n->value = what;
    if (object) {
        n->d = argument(object);
        last = &n->d->next;
        given++;
    }
    for (struct node *a = n->b; a; a = a->next, given++) {
        if (a->kind == N_NAMED) {
            error(a->at, "%n has no names for its arguments", name);
            return only_args(n);
        }
        *last = argument(a);
        last = &(*last)->next;
    }
    for (char *l = letters; *l; l++) {
        wanted += *l != 'T' && *l != 'I';
    }
    if (given < wanted || given > most) {
        int from = object != NULL;
        error(n->at, "%n takes %d argument%s, and here %s %d", name, wanted - from, wanted - from == 1 ? "" : "s",
              given - from == 1 ? "is" : "are", given - from);
        return only_args(n);
    }
    first = NULL;
    i = 0;
    for (struct node *a = n->d; a; a = a->next, i++) {
        const char *w = strchr(wanted_letters, letters[i]);
        struct type *t;
        if (object && i == 0) {
            first = a->a->type;            /* was looked at by the one who called */
            continue;
        }
        t = check(&a->a, letters[i] == 'i' ? &t_int : letters[i] == 'r' ? &t_real : letters[i] == '*' && i && first->kind == T_LIST
                  && (what == M_ADD || what == M_INSERT || what == M_FILL || what == M_FIND || what == M_INDEX) ? first->a
                  : what == M_SORT_BY ? key_function(first->a) : NULL);
        if (t->kind == T_NONE) {
            t = check_plain(&a->a);
        }
        if (t->kind == T_RANGE && (letters[i] == 'l' || letters[i] == '*')) {
            convert(&a->a, list_of(&t_int), "");
            t = a->a->type;
        }
        if (i == 0) {
            first = t;
        }
        switch (letters[i]) {
        case 'i':
        case 'I': convert(&a->a, &t_int, name->text); break;
        case 'r': convert(&a->a, &t_real, name->text); break;
        case 't':
        case 'T': convert(&a->a, &t_text, name->text); break;
        case 'n':
            if (is_number(t)) {
                break;
            }
        case 'l':
        case 'm':
            if (letters[i] == 'l' && t->kind == T_LIST || letters[i] == 'm' && t->kind == T_MAP) {
                break;
            }
            if (t->kind != T_ERROR) {
                error(a->a->at, "%n needs %s, found %t", name, wanted_words[w - wanted_letters], t);
            }
            return &t_error;
        }
        if (a->a->type->kind == T_ERROR) {
            for (a = a->next; a; a = a->next) {
                check(&a->a, NULL);
            }
            return &t_error;
        }
    }
    first = check_builtin(n, name, what);
    for (struct node *a = n->d; a; a = a->next) {
        n->effect = a->a->effect > n->effect ? a->a->effect : n->effect;
    }
    return first;
}

/* Is there a method of this name for texts, lists and maps? */
static int fits_kind(struct name *name, struct type *t)
{
    int i = place_of(name);
    int what = i < 0 ? 0 : known_names[i].what;
    char letter = i < 0 ? 0 : known_names[i].args[0];
    if (what == B_FIRST || what == B_COUNT) {
        return t->kind == T_LIST;
    }
    if (what == M_LENGTH || what < M_LENGTH) {
        return 0;
    }
    if (is_a_set(t)) {
        return what == M_ADD || what == M_REMOVE || what == M_CLEAR || what == M_COPY || what == M_TO_LIST;
    }
    if (what == M_TO_LIST) {
        return 0;
    }
    if (what == M_FIND || what == M_INDEX) {
        return t->kind == T_TEXT || t->kind == T_LIST;
    }
    if (letter == '*') {
        return t->kind == T_LIST || t->kind == T_MAP;
    }
    return letter == (t->kind == T_TEXT ? 't' : t->kind == T_LIST ? 'l' : t->kind == T_MAP ? 'm' : t->kind == T_WATCH ? 'w' : t->kind == T_POINTER ? 'p' : 0);
}

static struct type *call_member(struct node *n)
{
    struct node *m = n->a;
    struct type *t;
    struct sym *s;
    if (m->a->kind == N_SUPER) {
        struct node *self;
        struct class *parent = inside ? inside->parent : NULL;
        int maker = strcmp(m->name->text, "new") == 0;
        if (parent == NULL) {
            error(n->at, inside ? "this class has no parent" : "'super' belongs into a method");
            return only_args(n);
        }
        s = maker ? maker_of(parent) : member(parent, m->name);
        if (s == NULL || s->kind != S_METHOD || s->tree->value) {
            error(n->at, "%n has no fun %n", parent->name, m->name);
            return only_args(n);
        }
        if (maker && here->kind != F_NEW) {
            error(n->at, "super.new(...) belongs into 'new'");
        }
        self = get(sizeof(struct node));
        self->kind = N_SELF;
        self->at = n->at;
        check(&self, NULL);
        return call_method(n, s, self, 1);
    }
    if (is_screen(m->a)) {
        struct name *name;
        char text[40];
        strcpy(text, "screen.");
        strlcat(text, m->name->text, sizeof(text));
        name = name_of(text);
        if (builtin(name)) {
            return call_builtin(n, name, NULL);
        }
        error(m->at, "screen has no %n(); there are clear, pixel, at, line, box, fill, circle, disc, draw, art, rgb, palette and show", m->name);
        return only_args(n);
    }
    t = check_plain(&m->a);
    if (t->kind == T_OBJECT) {
        s = member(t->class, m->name);
        if (s && s->kind == S_METHOD) {
            return call_method(n, s, m->a, 0);
        }
        if (s == NULL) {
            error(m->at, "%t has no %n", t, m->name);
            return only_args(n);
        }
        return call_value(n, check(&n->a, NULL));
    }
    if (t->kind == T_ERROR) {
        return only_args(n);
    }
    if (!fits_kind(m->name, t)) {
        if (t->kind == T_MAYBE) {
            error(m->at, "this may be nothing, so .%n has to wait: ask 'is nothing' first, or write ?? and another value", m->name);
        } else if (strcmp(m->name->text, "length") == 0 && (t->kind == T_TEXT || t->kind == T_LIST || t->kind == T_MAP)) {
            error(m->at, "length is a number and no function: write .length");
        } else {
            error(m->at, "%t has no %n", t, m->name);
        }
        return only_args(n);
    }
    return call_builtin(n, m->name, m->a);
}

static struct type *check_kind_of_call(struct node **p, struct type *want)
{
    struct node *n = *p;
    struct sym *s;
    n->op = CALL_NONE;
    n->c = NULL;
    n->d = NULL;
    n->fun = NULL;
    if (n->kind == N_ROW) {
        /* A line of a table is an object whose fields are the values. */
        struct class *c = n->name->sym->class;
        struct sym *field = c->members;
        struct node **last = &n->d;
        prepare_class(c);
        n->sym = c->sym;
        for (struct node *a = n->a; a && field; a = a->next, field = field->below) {
            struct node *one = argument(a);
            check_as(&one->a, field_type(field), field->name->text);
            *last = one;
            last = &one->next;
        }
        n->effect = 2;
        return object_of(c);
    }
    if (n->a->kind == N_MEMBER) {
        return call_member(n);
    }
    if (n->a->kind == N_NAME) {
        struct name *name = n->a->name;
        s = n->value == 1 && n->a->sym && n->a->sym->kind == S_CLASS && n->a->sym->class->kind == C_STRUCT ? n->a->sym : find(name);
        if ((s == NULL || s->fun == NULL) && inside) {
            struct sym *m = member(inside, name);
            if (m && m->kind == S_METHOD) {
                struct node *self = get(sizeof(struct node));
                self->kind = N_SELF;
                self->at = n->at;
                check(&self, NULL);
                return call_method(n, m, self, 0);
            }
            if (m) {
                return call_value(n, check(&n->a, NULL));
            }
        }
        if (s && s->kind == S_FUN) {
            s->used = 1;
            return call_function(n, s);
        }
        if (s == NULL && name->foreign && !builtin(name)) {
            s = name->foreign;
        }
        if (s == NULL && !builtin(name)) {
            s = foreign_class(name);
        }
        if (s && s->kind == S_FOREIGN) {
            return call_foreign(n, s, only_args);
        }
        if (s && s->kind == S_CLASS) {
            struct class *c = s->class;
            if (c->kind == C_GENERIC) {
                c = class_of_call(n, c, want);
                if (c == NULL) {
                    return only_args(n);
                }
            } else if (n->a->b) {
                error(n->at, "%n has no types behind 'of'", name);
            }
            return call_maker(n, c);
        }
        if (s == NULL) {
            int what = builtin(name);
            struct type *t = what ? NULL : check_system(n);
            if (t) {
                return t;
            }
            if (what == B_SET && n->b && n->b->next == NULL) {
                /* set(x) is "x is not nothing", and tells as much about x */
                struct node *is = get(sizeof(struct node));
                is->kind = N_IS;
                is->at = n->at;
                is->a = n->b;
                n->kind = N_NOT;
                n->a = is;
                return check(p, want);
            }
            if (what && what < M_LENGTH) {
                return call_builtin(n, name, NULL);
            }
            if (what) {
                error(n->at, "%n stands behind a value: x.%n(...)", name, name);
            } else {
                struct name *near = near_name(name);
                if (near) {
                    error(n->at, "there is no function %n; is %n meant?", name, near);
                } else {
                    error(n->at, "there is no function %n", name);
                }
            }
            return only_args(n);
        }
    }
    return call_value(n, check_plain(&n->a));
}

struct type *check_call(struct node **p, struct type *want)
{
    struct type *t = check_kind_of_call(p, want);
    if ((*p)->kind == N_CALL && (*p)->op != CALL_BUILTIN) {
        forget_globals();
    }
    return t;
}
