/* build.c - expressions. The parser calls this for every operator. It checks the types, converts, scales the steps of
   pointers and works out what is constant, so the tree it returns only has to be written down as instructions. */
#include "cc.h"

struct sym *strings;
int function_calls;
int weight = 1;
int nodes;

static int string_count;
static struct sym library[9];          /* the functions for floats that were called */
static int library_count;
static struct sym *same_place[243];    /* the strings by their hash, linked through ->outer */

void build_start(void)
{
    strings = NULL;
    string_count = 0;
    library_count = 0;
    unchecked = 0;
    wrong_indexes = NULL;
    memset(same_place, 0, sizeof(same_place));
}

/* --- nodes --- */

int unchecked;
struct wrong *wrong_indexes;

struct node *new_node(int op, struct type *type, struct node *a, struct node *b)
{
    struct node *n = take(sizeof(struct node));
    memset(n, 0, sizeof(struct node));
    nodes++;
    n->op = op;
    n->type = type;
    n->a = a;
    n->b = b;
    if (a) {
        n->effect = a->effect;
        n->calls = a->calls;
        n->need = a->need;
        if (b) {
            n->effect |= b->effect;
            n->calls |= b->calls;
            if (b->need >= n->need && b->op != N_NUMBER) {
                n->need = b->need + 1;
            }
        }
    }
    return n;
}

struct node *number(int value, struct type *type)
{
    struct node *n = new_node(N_NUMBER, type, NULL, NULL);
    n->value = value;
    return n;
}

#define ZERO() number(0, &type_int)
#define IS_NUMBER(e) ((e)->op == N_NUMBER)
#define IS_ZERO(e) ((e)->op == N_NUMBER && (e)->value == 0)

struct node *string_node(struct text *text)
{
    struct node *n = new_node(N_STRING, array_of(&type_char, text->length + 1), NULL, NULL);
    n->sym = (struct sym *)text;
    return n;
}

/* Every text is stored once per file. */
static struct sym *string_symbol(struct text *text)
{
    struct sym *s;
    struct sym **place;
    int hash = text->length;
    for (int i = 0; i < text->length; i++) {
        hash += (hash << 3) + text->s[i];
    }
    place = &same_place[(hash @ 0t11111) + 121];
    for (s = *place; s; s = s->outer) {
        struct text *other = (struct text *)s->label;
        if (s->weight == hash && other->length == text->length && memcmp(other->s, text->s, text->length) == 0) {
            return s;
        }
    }
    s = keep(sizeof(struct sym));
    memset(s, 0, sizeof(struct sym));
    s->label = (char *)text;
    s->weight = hash;
    s->outer = *place;
    *place = s;
    s->value = ++string_count;
    s->next = strings;
    strings = s;
    return s;
}

struct node *variable(struct sym *s)
{
    struct node *n;
    s->used = 1;
    switch (s->kind) {
    case S_CONSTANT:
        return number(s->value, &type_int);
    case S_FUNCTION:
        n = new_node(N_FUNCTION, s->type, NULL, NULL);
        break;
    default:
        s->weight += weight;
        n = new_node(N_VARIABLE, s->type, NULL, NULL);
    }
    n->sym = s;
    return n;
}

/* The address of a variable, or of a part of it. */
static struct node *symbol_address(struct sym *s, int offset, struct type *type)
{
    struct node *n = new_node(s->kind == S_LOCAL ? N_FRAME : N_ADDRESS, type, NULL, NULL);
    s->taken = 1;
    n->sym = s;
    n->value = offset;
    return n;
}

/* pointer + constant */
static struct node *add_offset(struct node *p, int offset, struct type *type)
{
    struct node *n;
    if (p->op == N_NUMBER || p->op == N_ADDRESS || p->op == N_FRAME) {
        n = new_node(p->op, type, NULL, NULL);
        n->sym = p->sym;
        n->value = p->value + offset;
        return n;
    }
    if (offset == 0) {
        return retype(p, type);
    }
    if ((p->op == N_ADD || p->op == N_SUB) && IS_NUMBER(p->b)) {
        n = new_node(N_ADD, type, p->a, number((p->op == N_ADD ? p->b->value : -p->b->value) + offset, &type_int));
        return n;
    }
    return new_node(N_ADD, type, p, number(offset, &type_int));
}

static struct node *place_address(struct node *e, struct type *type)
{
    if (e->op == N_VARIABLE) {
        return symbol_address(e->sym, 0, type);
    }
    if (e->op == N_DEREF) {
        return add_offset(e->a, e->value, type);
    }
    return retype(e, type);            /* a struct that is the result of an assignment: its value is its address */
}

/* Arrays become pointers to their first element and functions become pointers to themselves. */
struct node *decay(struct node *e)
{
    if (e->op == N_STRING) {
        struct node *n = new_node(N_ADDRESS, char_pointer, NULL, NULL);
        n->sym = string_symbol((struct text *)e->sym);
        return n;
    }
    if (e->type->kind == Y_ARRAY) {
        return place_address(e, pointer_to(e->type->to));
    }
    if (e->type->kind == Y_FUNCTION) {
        struct type *pointer = pointer_to(e->type);
        struct node *n;
        if (e->op == N_DEREF) {
            return e->a;
        }
        if (e->op == N_FUNCTION) {
            n = new_node(N_ADDRESS, pointer, NULL, NULL);
            n->sym = e->sym;
            return n;
        }
        return e;
    }
    return e;
}

/* --- conversions --- */

/* The same value under another type. Only used where no trits change. */
struct node *retype(struct node *e, struct type *type)
{
    if (e->type == type) {
        return e;
    }
    switch (e->op) {
    case N_VARIABLE:
    case N_DEREF:
    case N_ASSIGN:
    case N_UPDATE:
    case N_NARROW:
        e = new_node(N_CAST, type, e, NULL);     /* their own type says how they are read and written */
        break;
    default:
        e->type = type;
    }
    return e;
}

/* --- floats --- */

/* A call of a function in os/lib/float.c, see cc.h. It changes nothing, so it has no effect besides its value. */
static struct node *runtime(const char *name, struct type *type, struct node *a, struct node *b)
{
    int i = 0;
    struct node *function;
    struct node *second = NULL;
    struct node *n;
    while (i < library_count && strcmp(library[i].label, name) != 0) {
        i++;
    }
    if (i == library_count) {
        struct sym *s = &library[library_count++];
        memset(s, 0, sizeof(struct sym));
        s->kind = S_FUNCTION;
        s->label = (char *)name;
    }
    function = new_node(N_ADDRESS, void_pointer, NULL, NULL);
    function->sym = &library[i];
    if (b) {
        second = new_node(N_ARGUMENT, &type_int, b, NULL);
    }
    n = new_node(N_CALL, type, function, NULL);
    n->b = new_node(N_ARGUMENT, &type_int, a, second);
    n->effect = n->b->effect;
    n->value = b ? 2 : 1;
    n->calls = 1;
    function_calls = 1;
    return n;
}

static struct node *to_scalar(struct node *e, struct type *type)
{
    int kind = type->kind;
    int from = e->type->kind;
    if (kind == Y_FLOAT && from != Y_FLOAT) {
        return IS_NUMBER(e) ? number(__ffrom(e->value), type) : runtime("__ffrom", type, e, NULL);
    }
    if (from == Y_FLOAT && kind != Y_FLOAT) {
        e = IS_NUMBER(e) ? number(__fint(e->value), &type_int) : runtime("__fint", &type_int, e, NULL);
        from = Y_INT;
    }
    if (!(kind == Y_CHAR && from != Y_CHAR && from != Y_TRIT || kind == Y_TRIT && from != Y_TRIT)) {
        return retype(e, type);
    }
    if (IS_NUMBER(e)) {
        return number(kind == Y_CHAR ? (char)e->value : (e->value @ 1), type);
    }
    return new_node(N_NARROW, type, e, NULL);
}

static int float_and_pointer(struct type *a, struct type *b)
{
    return IS_FLOAT(a) && b->kind == Y_POINTER || IS_FLOAT(b) && a->kind == Y_POINTER;
}

struct node *cast(int at, struct type *type, struct node *e)
{
    if (type->kind == Y_VOID) {
        return retype(e, type);
    }
    e = decay(e);
    if (!IS_SCALAR(type) || !IS_SCALAR(e->type)) {
        if (type->kind == Y_STRUCT && same_type(type, e->type)) {
            return e;
        }
        error(at, "cannot convert '%s' to '%s'", show(e->type), show(type));
        return number(0, IS_SCALAR(type) ? type : &type_int);
    }
    if (float_and_pointer(type, e->type)) {
        error(at, "cannot convert '%s' to '%s'", show(e->type), show(type));
        return number(0, type);
    }
    return to_scalar(e, type);
}

/* Conversion as if by assignment, with the usual complaints. */
struct node *convert(int at, struct type *type, struct node *e, const char *what)
{
    struct type *from;
    e = decay(e);
    from = e->type;
    if (type == from && IS_SCALAR(type)) {
        return e;
    }
    if (type->kind == Y_STRUCT || from->kind == Y_STRUCT) {
        if (!same_type(type, from)) {
            error(at, "%s: '%s' cannot be converted to '%s'", what, show(from), show(type));
            return number(0, IS_SCALAR(type) ? type : &type_int);
        }
        return e;
    }
    if (from->kind == Y_VOID) {
        error(at, "%s: the expression has no value", what);
        return number(0, IS_SCALAR(type) ? type : &type_int);
    }
    if (!IS_SCALAR(type)) {
        error(at, "%s: cannot give a value to '%s'", what, show(type));
        return e;
    }
    if (float_and_pointer(type, from)) {
        error(at, "%s: '%s' cannot be converted to '%s'", what, show(from), show(type));
        return number(0, type);
    }
    if (IS_INTEGER(type) && IS_FLOAT(from) && IS_NUMBER(e) && __ffrom(__fint(e->value)) != e->value) {
        warn(at, "%s: the fraction of this number is cut off; add a cast if that is meant", what);
    }
    if (type->kind == Y_POINTER && from->kind == Y_POINTER) {
        if (type->to->kind != Y_VOID && from->to->kind != Y_VOID && !same_type(type->to, from->to)) {
            warn(at, "%s: '%s' used as '%s'; add a cast if that is meant", what, show(from), show(type));
        }
    } else if (type->kind == Y_POINTER) {
        if (!IS_ZERO(e)) {
            warn(at, "%s: a number is used as the pointer '%s'; add a cast if that is meant", what, show(type));
        }
    } else if (from->kind == Y_POINTER) {
        warn(at, "%s: the pointer '%s' is used as a number; add a cast if that is meant", what, show(from));
    }
    return to_scalar(e, type);
}

/* --- constants --- */

static int shift(int value, int count)
{
    if (count >= 18 || count <= -18) {
        return 0;
    }
    if (count > 13) {
        value <<= 13;
        count -= 13;
    } else if (count < -13) {
        value >>= 13;
        count += 13;
    }
    return value << count;
}

int fold(int op, int a, int b)
{
    switch (op) {
    case N_ADD:
        return a + b;
    case N_SUB:
        return a - b;
    case N_MUL:
        return a * b;
    case N_MULH:
        return __mulh(a, b);
    case N_DIV:
        return a / b;
    case N_MOD:
        return a % b;
    case N_AND:
        return a & b;
    case N_OR:
        return a | b;
    case N_XOR:
        return a ^ b;
    case N_MASK:
        return a @ b;
    case N_CONSENSUS:
        return __cons(a, b);
    case N_DOT:
        return __dot(a, b);
    case N_SHL:
        return shift(a, b);
    case N_SHR:
        return shift(a, -b);
    case N_COMPARE:
        return a <=> b;
    case N_EQ:
        return a == b;
    case N_NE:
        return a != b;
    case N_LT:
        return a < b;
    case N_LE:
        return a <= b;
    case N_GT:
        return a > b;
    }
    return a >= b;
}

/* --- operators --- */

static const char *op_text(int op)
{
    static const char *texts[] = {
        "+", "-", "*", "*", "/", "%", "&", "|", "^", "@", "", "", "<<", ">>", "<=>", "==", "!=", "<", "<=", ">", ">="
    };
    return texts[op - N_ADD];
}

static int need_scalar(int at, struct node *e, const char *what)
{
    if (IS_SCALAR(e->type)) {
        return 1;
    }
    error(at, "%s needs a number or a pointer, not '%s'", what, show(e->type));
    return 0;
}

struct node *condition(int at, struct node *e)
{
    e = decay(e);
    return need_scalar(at, e, "a condition") ? e : ZERO();
}

static struct node *arithmetic(int at, int op, struct node *a, struct node *b);

/* Shifting the exponent of a float out leaves its mantissa, which has the sign. */
struct node *sign_word(int at, struct node *e)
{
    return IS_FLOAT(e->type) ? arithmetic(at, N_SHL, retype(e, &type_int), number(4, &type_int)) : e;
}

static struct node *float_arithmetic(int at, int op, struct node *a, struct node *b)
{
    if (a->type->kind == Y_POINTER || b->type->kind == Y_POINTER) {
        error(at, "'%s' does not work on '%s' and '%s'", op_text(op), show(a->type), show(b->type));
        return ZERO();
    }
    if (op != N_ADD && op != N_SUB && op != N_MUL && op != N_DIV) {
        error(at, "'%s' needs whole numbers, not '%s' and '%s'%s", op_text(op), show(a->type), show(b->type),
              op == N_MOD ? "; fmod(a, b) works on floats" : "");
        return ZERO();
    }
    if (op == N_DIV && IS_ZERO(b)) {
        warn(at, "dividing a float by zero gives the largest number");
    }
    a = to_scalar(a, &type_float);
    b = to_scalar(b, &type_float);
    if (IS_NUMBER(a) && IS_NUMBER(b)) {
        int (*function)(int a, int b) = op == N_ADD ? __fadd : op == N_SUB ? __fsub : op == N_MUL ? __fmul : __fdiv;
        return number(function(a->value, b->value), &type_float);
    }
    return runtime(op == N_ADD ? "__fadd" : op == N_SUB ? "__fsub" : op == N_MUL ? "__fmul" : "__fdiv", &type_float, a, b);
}

static struct node *compare_nodes(int at, int op, struct node *a, struct node *b)
{
    if (IS_FLOAT(a->type) || IS_FLOAT(b->type)) {
        a = to_scalar(a, &type_float);
        b = to_scalar(b, &type_float);
        if (op == N_EQ || op == N_NE) {
            /* Every value is written in one way only, so equal floats are equal words. */
            a = retype(a, &type_int);
            b = retype(b, &type_int);
        } else {
            a = IS_NUMBER(a) && IS_NUMBER(b) ? number(__fcmp(a->value, b->value), &type_int)
                : IS_ZERO(b) ? sign_word(at, a) : runtime("__fcmp", &type_int, a, b);
            b = ZERO();
        }
    }
    if ((a->type->kind == Y_POINTER) != (b->type->kind == Y_POINTER) && !IS_ZERO(a) && !IS_ZERO(b)) {
        warn(at, "a pointer is compared with a number; add a cast if that is meant");
    }
    if (IS_NUMBER(a) && IS_NUMBER(b)) {
        return number(fold(op, a->value, b->value), &type_int);
    }
    if (IS_ZERO(b) && a->op >= N_EQ && a->op <= N_OROR && (op == N_NE || op == N_EQ && a->op <= N_GE)) {
        /* (x < 5) != 0 is x < 5, and !(x < 5) is x >= 5 */
        static const char opposites[] = { N_NE, N_EQ, N_GE, N_GT, N_LE, N_LT };
        if (op == N_EQ) {
            a->op = opposites[a->op - N_EQ];
        }
        return a;
    }
    if (IS_NUMBER(a) && op != N_COMPARE) {
        /* 5 < x is x > 5: the constant belongs on the right side. */
        struct node *swap = a;
        a = b;
        b = swap;
        if (op >= N_LT) {
            op = op == N_LT ? N_GT : op == N_GT ? N_LT : op == N_LE ? N_GE : N_LE;
        }
    }
    return new_node(op, op == N_COMPARE ? &type_trit : &type_int, a, b);
}

static struct node *arithmetic(int at, int op, struct node *a, struct node *b)
{
    if ((op == N_DIV || op == N_MOD) && IS_ZERO(b)) {
        error(at, "division by zero");
        return ZERO();
    }
    if (IS_NUMBER(a)) {
        struct node *swap = a;
        if (IS_NUMBER(b)) {
            return number(fold(op, a->value, b->value), &type_int);
        }
        if (op != N_SUB && op != N_DIV && op != N_MOD && op != N_SHL && op != N_SHR) {
            a = b;                     /* constants stand on the right side in instructions */
            b = swap;
        }
    }
    if (op == N_SUB && IS_NUMBER(b)) {
        op = N_ADD;
        b = number(-b->value, &type_int);
    }
    if (op == N_ADD && IS_NUMBER(b) && a->op == N_ADD && IS_NUMBER(a->b)) {
        b = number(a->b->value + b->value, &type_int);
        a = a->a;
    }
    return new_node(op, &type_int, a, b);
}

static int element_size(int at, struct type *pointer)
{
    struct type *element = pointer->to;
    if (element->kind == Y_VOID) {
        return 1;
    }
    if (element->kind == Y_FUNCTION || !is_complete(element) || size_of(element) == 0) {
        error(at, "cannot step a pointer to '%s': its size is not known", show(element));
        return 1;
    }
    return size_of(element);
}

static struct node *scale(int at, struct node *index, int size)
{
    if (size == 1) {
        return retype(index, &type_int);
    }
    if (index->op == N_ADD && IS_NUMBER(index->b)) {
        /* (i + 1) * size becomes i * size + size, and the constant ends in the address. */
        return arithmetic(at, N_ADD, scale(at, index->a, size), number(index->b->value * size, &type_int));
    }
    return arithmetic(at, N_MUL, index, number(size, &type_int));
}

static struct node *step(int at, int op, struct node *pointer, struct node *index)
{
    struct type *type = pointer->type;
    struct node *n = scale(at, index, element_size(at, type));
    if (IS_NUMBER(n)) {
        return add_offset(pointer, op == N_SUB ? -n->value : n->value, type);
    }
    if (op == N_ADD && n->op == N_ADD && IS_NUMBER(n->b)) {
        /* p + (i + 1): the constant part goes into the address of the access */
        return add_offset(new_node(N_ADD, type, pointer, n->a), n->b->value, type);
    }
    return new_node(op, type, pointer, n);
}

static struct node *pointer_difference(int at, struct node *a, struct node *b)
{
    int size;
    int power = 0;
    if (!same_type(a->type->to, b->type->to)) {
        warn(at, "subtracting '%s' from '%s'", show(b->type), show(a->type));
    }
    size = element_size(at, a->type);
    if (a->op == N_ADDRESS && b->op == N_ADDRESS && a->sym == b->sym) {
        return number((a->value - b->value) / size, &type_int);
    }
    a = arithmetic(at, N_SUB, a, b);
    while (size % 3 == 0) {
        size /= 3;
        power++;
    }
    /* There is no remainder, so dividing by three is a shift. */
    if (power) {
        a = arithmetic(at, N_SHR, a, number(power, &type_int));
    }
    return size == 1 ? a : arithmetic(at, N_DIV, a, number(size, &type_int));
}

struct node *binary(int at, int op, struct node *a, struct node *b)
{
    int left;
    int right;
    a = decay(a);
    b = decay(b);
    if (!need_scalar(at, a, op_text(op)) || !need_scalar(at, b, op_text(op))) {
        return ZERO();
    }
    if (float_and_pointer(a->type, b->type) || op < N_COMPARE && (IS_FLOAT(a->type) || IS_FLOAT(b->type))) {
        return float_arithmetic(at, op, a, b);
    }
    if (op >= N_COMPARE) {
        return compare_nodes(at, op, a, b);
    }
    left = a->type->kind == Y_POINTER;
    right = b->type->kind == Y_POINTER;
    if (left || right) {
        if (op == N_ADD && left != right) {
            return left ? step(at, op, a, b) : step(at, op, b, a);
        }
        if (op == N_SUB && left) {
            return right ? pointer_difference(at, a, b) : step(at, op, a, b);
        }
        error(at, "'%s' does not work on '%s' and '%s'", op_text(op), show(a->type), show(b->type));
        return ZERO();
    }
    return arithmetic(at, op, a, b);
}

struct node *unary(int at, int mark, struct node *e)
{
    if (mark == '&') {
        return address_of(at, e);
    }
    if (mark == '*') {
        return dereference(at, e);
    }
    e = decay(e);
    if (mark == '!') {
        if (!need_scalar(at, e, "!")) {
            return ZERO();
        }
        return compare_nodes(at, N_EQ, e, number(0, e->type));
    }
    if (!IS_INTEGER(e->type)) {
        if (IS_FLOAT(e->type)) {
            if (mark == '~') {
                error(at, "unary ~ needs a whole number, not 'float'");
                return ZERO();
            }
            return mark == '+' ? e : IS_NUMBER(e) ? number(__fneg(e->value), &type_float) : runtime("__fneg", &type_float, e, NULL);
        }
        error(at, "unary %s needs a number, not '%s'", mark_text(mark), show(e->type));
        return ZERO();
    }
    if (mark == '+') {
        return retype(e, &type_int);
    }
    /* Inverting every trit is the same as negating, so ~ and - are one operation. */
    return IS_NUMBER(e) ? number(-e->value, &type_int) : new_node(N_NEG, &type_int, e, NULL);
}

static int is_place(struct node *e)
{
    return e->op == N_VARIABLE || e->op == N_DEREF;
}

/* A constant index that is too large. These are in memory from keep(): the element itself may be gone when they are
   reported, because the values of a list give their memory back one by one.
   2026-12-26: they came from take(), and "the newest check" and "the newest open array" were pointers to nodes that
   nobody cleared. New nodes got the same addresses, and some indexes were not checked. What belongs to a node is in it now. */
struct wrong {
    struct wrong *next;
    int allowed;                       /* there is an & before it */
    int at;
    int index;
    int count;
};

void report_wrong(void)
{
    struct wrong *w = NULL;
    while (wrong_indexes) {            /* the newest is the first */
        struct wrong *next = wrong_indexes->next;
        wrong_indexes->next = w;
        w = wrong_indexes;
        wrong_indexes = next;
    }
    for (; w; w = w->next) {
        if (w->allowed) {
            continue;
        }
        if (w->count == 1) {
            error(w->at, "index %d is outside of the array: it has 1 element, 0", w->index);
        } else {
            error(w->at, "index %d is outside of the array: it has %d elements, 0 to %d", w->index, w->count, w->count - 1);
        }
    }
}

/* &a[n] may name the place right behind the last element. */
static void allow_behind(struct node *e)
{
    if (e->check) {
        e->check->old = 1;
    }
    if (e->wrong && e->wrong->index == e->wrong->count) {
        e->wrong->allowed = 1;
    }
}

struct node *element(int at, struct node *array, struct node *index)
{
    struct node *n;
    struct node *check;
    int count;
    if (want_checks && !unchecked && !checks_off) {
        if (array->type->kind != Y_ARRAY) {
            n = array;                 /* 5[a] is a[5] */
            array = index;
            index = n;
        }
        count = array->type->length;
        index = decay(index);
        if (array->type->kind == Y_ARRAY && count > 0 && !array->open && IS_INTEGER(index->type)) {
            if (IS_NUMBER(index)) {
                n = dereference(at, binary(at, N_ADD, array, index));
                if (index->value < 0 || index->value >= count) {
                    struct wrong *w = keep(sizeof(struct wrong));
                    w->next = wrong_indexes;
                    w->allowed = 0;
                    w->at = at;
                    w->index = index->value;
                    w->count = count;
                    wrong_indexes = w;
                    n->wrong = w;
                }
                return n;
            }
            check = new_node(N_CHECK, &type_int, index, NULL);
            check->value = count;
            check->at = at;
            check->effect = 1;         /* so nobody works it out where the source does not: i < 3 && a[i] */
            n = dereference(at, binary(at, N_ADD, array, check));
            n->check = check;
            return n;
        }
    }
    return dereference(at, binary(at, N_ADD, array, index));
}

struct node *address_of(int at, struct node *e)
{
    allow_behind(e);
    if (e->type->kind == Y_FUNCTION) {
        return decay(e);
    }
    if (e->op == N_STRING) {
        struct type *type = pointer_to(e->type);
        return retype(decay(e), type);
    }
    if (!is_place(e)) {
        error(at, "& needs something with an address: a variable, an array element or a member");
        return number(0, void_pointer);
    }
    return place_address(e, pointer_to(e->type));
}

struct node *dereference(int at, struct node *e)
{
    struct type *type;
    struct node *n;
    int offset = 0;
    e = decay(e);
    if (e->type->kind != Y_POINTER) {
        error(at, "* needs a pointer, not '%s'", show(e->type));
        return ZERO();
    }
    type = e->type->to;
    if (type->kind == Y_VOID) {
        error(at, "a void pointer has no type to read; cast it first, for example *(int *)p");
        return ZERO();
    }
    if (type->kind == Y_STRUCT && !type->complete) {
        error(at, "'%s' is declared but its members are not known here", show(type));
        return ZERO();
    }
    if (e->op == N_CAST) {
        e = e->a;                      /* a cast changes nothing about where a pointer points */
    }
    if ((e->op == N_ADD || e->op == N_SUB) && IS_NUMBER(e->b)) {
        offset = e->op == N_ADD ? e->b->value : -e->b->value;
        e = e->a;
    }
    if (e->op == N_VARIABLE) {
        e->sym->weight += weight;      /* a pointer in a register saves the most */
    }
    n = new_node(N_DEREF, type, e, NULL);
    n->value = offset;
    return n;
}

/* An array of 1 at the end of a struct is the usual way to say "as many as there is memory for": nobody knows its size. */
static void note_open(struct node *n, struct type *type, struct member *m)
{
    if (m->next == NULL && !type->is_union && m->type->kind == Y_ARRAY && m->type->length == 1) {
        n->open = 1;
    }
}

struct node *member(int at, struct node *e, struct name *name, int through_pointer)
{
    struct member *m;
    struct type *type;
    struct node *n;
    if (through_pointer) {
        e = decay(e);
        if (e->type->kind != Y_POINTER || e->type->to->kind != Y_STRUCT) {
            if (e->type->kind == Y_STRUCT) {
                error(at, "use . instead of ->: this is a struct, not a pointer to one");
            } else {
                error(at, "-> needs a pointer to a struct, not '%s'", show(e->type));
            }
            return ZERO();
        }
        e = dereference(at, e);
    }
    if (e->type->kind != Y_STRUCT) {
        if (!IS_NUMBER(e)) {
            if (e->type->kind == Y_POINTER && e->type->to->kind == Y_STRUCT) {
                error(at, "use -> instead of .: this is a pointer to a struct");
            } else {
                error(at, ". needs a struct, not '%s'", show(e->type));
            }
        }
        return ZERO();
    }
    for (m = e->type->members; m && m->name != name; m = m->next) {
    }
    if (m == NULL) {
        error(at, "'%s' has no member '%s'", show(e->type), name->text);
        return ZERO();
    }
    type = e->type->is_volatile ? as_volatile(m->type) : m->type;
    if (e->op == N_DEREF) {
        n = new_node(N_DEREF, type, e->a, NULL);
        n->value = e->value + m->offset;
        note_open(n, e->type, m);
        return n;
    }
    if (e->op == N_VARIABLE) {
        n = new_node(N_DEREF, type, symbol_address(e->sym, 0, pointer_to(e->type)), NULL);
    } else {
        n = new_node(N_DEREF, type, e, NULL);    /* a struct value is the address of the struct */
    }
    n->value = m->offset;
    note_open(n, e->type, m);
    return n;
}

struct node *logical(int at, int op, struct node *a, struct node *b)
{
    struct node *n;
    a = condition(at, a);
    b = condition(at, b);
    if (IS_NUMBER(a)) {
        if ((a->value != 0) != (op == N_ANDAND)) {
            return number(op == N_OROR, &type_int);
        }
        return compare_nodes(at, N_NE, b, number(0, b->type));
    }
    n = new_node(op, &type_int, a, b);
    n->need++;                         /* the conditions have no register of their own */
    return n;
}

/* The type that all parts of ?: or ?? are converted to, or NULL. */
static struct type *common_type(int at, struct node **parts, int count)
{
    struct type *pointer = NULL;
    int all_trits = 1;
    int all_scalars = 1;
    int any_float = 0;
    for (int i = 0; i < count; i++) {
        struct type *t = parts[i]->type;
        if (t->kind == Y_VOID) {
            return t;
        }
        all_trits &= t->kind == Y_TRIT;
        all_scalars &= IS_SCALAR(t);
        any_float |= IS_FLOAT(t);
        if (t->kind == Y_POINTER && (pointer == NULL || pointer->to->kind == Y_VOID)) {
            pointer = t;
        }
    }
    if (all_scalars && !(pointer && any_float)) {
        if (pointer == NULL) {
            return any_float ? &type_float : all_trits ? &type_trit : &type_int;
        }
        for (int i = 0; i < count; i++) {
            if (parts[i]->type->kind != Y_POINTER && !IS_ZERO(parts[i])) {
                warn(at, "a pointer and a number are mixed in one choice; add a cast if that is meant");
            }
        }
        return pointer;
    }
    if (parts[0]->type->kind == Y_STRUCT && same_type(parts[0]->type, parts[1]->type)
        && same_type(parts[0]->type, parts[count - 1]->type)) {
        return parts[0]->type;
    }
    if (count == 2) {
        error(at, "the choices have types that do not go together: '%s' and '%s'", show(parts[0]->type), show(parts[1]->type));
    } else {
        error(at, "the choices have types that do not go together: '%s' and '%s' and '%s'", show(parts[0]->type),
              show(parts[1]->type), show(parts[2]->type));
    }
    return NULL;
}

/* Takes over what a further part of the node needs. */
static void also(struct node *n, struct node *part)
{
    n->effect |= part->effect;
    n->calls |= part->calls;
    if (part->need >= n->need) {
        n->need = part->need + 1;      /* a condition has no register of its own */
    }
}

static struct node *convert_part(struct node *part, struct type *type)
{
    return IS_FLOAT(type) ? to_scalar(part, type) : retype(part, type);
}

struct node *choose(int at, struct node *c, struct node *yes, struct node *no)
{
    struct node *parts[2];
    struct type *type;
    struct node *n;
    c = condition(at, c);
    parts[0] = decay(yes);
    parts[1] = decay(no);
    type = common_type(at, parts, 2);
    if (type == NULL) {
        return ZERO();
    }
    yes = convert_part(parts[0], type);
    no = convert_part(parts[1], type);
    if (IS_NUMBER(c)) {
        return c->value ? yes : no;
    }
    n = new_node(N_CHOOSE, type, yes, no);
    n->c = c;
    also(n, c);
    return n;
}

struct node *select(int at, struct node *s, struct node *neg, struct node *zero, struct node *pos)
{
    struct node *parts[3];
    struct type *type;
    struct node *n;
    s = sign_word(at, condition(at, s));
    parts[0] = decay(neg);
    parts[1] = decay(zero);
    parts[2] = decay(pos);
    type = common_type(at, parts, 3);
    if (type == NULL) {
        return ZERO();
    }
    for (int i = 0; i < 3; i++) {
        parts[i] = convert_part(parts[i], type);
    }
    if (IS_NUMBER(s)) {
        return parts[(s->value <=> 0) + 1];
    }
    n = new_node(N_SELECT, type, parts[0], parts[1]);
    n->c = s;
    n->d = parts[2];
    also(n, s);
    also(n, parts[2]);
    return n;
}

static int need_place(int at, struct node *e, const char *op, const char *more)
{
    if (e->type->kind == Y_ARRAY) {
        error(at, "%s%s does not work on a whole array; copy it element by element or with memcpy", op, more);
        return 0;
    }
    if (!is_place(e) || e->type->kind == Y_FUNCTION) {
        if (errors == 0 || !IS_NUMBER(e)) {
            error(at, "%s%s needs a variable on its left side", op, more);
        }
        return 0;
    }
    return 1;
}

struct node *assign(int at, struct node *place, struct node *value)
{
    struct node *n;
    if (!need_place(at, place, "=", "")) {
        return ZERO();
    }
    value = convert(at, place->type, value, "assignment");
    n = new_node(N_ASSIGN, place->type, value, place);
    n->effect = 1;
    if (place->type->kind == Y_STRUCT) {
        n->need += 2;
        if (size_of(place->type) > 12) {
            n->calls = 1;              /* a loop that needs all registers */
            function_calls = 1;
        }
    }
    return n;
}

/* x += y where one of the two is a float: x = x + y, with every conversion that needs. What has an effect or takes time
   to find is done once, with the address or the old value in a variable of our own. */
static struct node *float_update(int at, int op, struct node *place, struct node *value, int old)
{
    struct node *before = NULL;
    struct node *n;
    struct node *result;
    int mistakes = errors;
    if (place->op == N_DEREF && place->a->op != N_ADDRESS && place->a->op != N_FRAME && (place->a->op != N_VARIABLE || place->a->effect)) {
        struct sym *pointer = hidden_variable(pointer_to(place->type));
        before = assign(at, variable(pointer), place_address(place, pointer->type));
        if (value->effect) {           /* the right side comes first, as in every assignment */
            struct sym *right = hidden_variable(value->type);
            before = comma(assign(at, variable(right), value), before);
            value = variable(right);
        }
        place = dereference(at, variable(pointer));
    }
    result = place;
    if (old) {
        struct sym *kept = hidden_variable(place->type->is_volatile ? &type_float : place->type);
        n = assign(at, variable(kept), place);
        before = before ? comma(before, n) : n;
        result = variable(kept);
    }
    value = float_arithmetic(at, op, result, value);
    if (errors > mistakes) {
        return ZERO();
    }
    if (place->op == N_VARIABLE) {
        place->sym->weight += weight;
    }
    n = assign(at, place, to_scalar(value, place->type));
    if (before) {
        n = comma(before, n);
    }
    return old ? comma(n, variable(result->sym)) : n;
}

/* Compound assignment, ++ and --. old: the result is the value from before. */
struct node *update(int at, int op, struct node *place, struct node *value, int old)
{
    struct node *n;
    if (!need_place(at, place, op_text(op), old ? op_text(op) : "=")) {
        return ZERO();
    }
    value = decay(value);
    if (!need_scalar(at, place, op_text(op)) || !need_scalar(at, value, op_text(op))) {
        return ZERO();
    }
    if (place->type->kind != Y_POINTER && (IS_FLOAT(place->type) || IS_FLOAT(value->type))) {
        return float_update(at, op, place, value, old);
    }
    if (place->type->kind == Y_POINTER) {
        if (op != N_ADD && op != N_SUB || !IS_INTEGER(value->type)) {
            error(at, "'%s=' does not work on a pointer", op_text(op));
            return ZERO();
        }
        value = scale(at, value, element_size(at, place->type));
    } else if (value->type->kind == Y_POINTER) {
        error(at, "'%s=' cannot use the pointer '%s' as a number", op_text(op), show(value->type));
        return ZERO();
    }
    if ((op == N_DIV || op == N_MOD) && IS_ZERO(value)) {
        error(at, "division by zero");
        return ZERO();
    }
    n = new_node(N_UPDATE, place->type, value, place);
    n->effect = 1;
    n->how = op;
    n->old = old;
    if (IS_NUMBER(value)) {
        n->need = place->need + 1 + old;
    } else {
        n->need = value->need + 1 > place->need + 2 ? value->need + 1 : place->need + 2;
    }
    return n;
}

struct node *comma(struct node *a, struct node *b)
{
    struct node *n;
    b = decay(b);
    n = new_node(N_COMMA, b->type, a, b);
    n->need = a->need >= b->need ? a->need + 1 : b->need;
    return n;
}

struct node *call(int at, struct node *function, struct node *arguments, int count)
{
    struct type *type = function->type;
    char *name = function->op == N_FUNCTION ? function->sym->name->text : "the function";
    struct member *p;
    struct node *n;
    int i = 0;
    if (type->kind == Y_POINTER && type->to->kind == Y_FUNCTION) {
        type = type->to;
    }
    if (type->kind != Y_FUNCTION) {
        error(at, "this is not a function but '%s'", show(function->type));
        return ZERO();
    }
    if (!type->open && (count < type->length || count > type->length && !type->variadic)) {
        error(at, "%s takes %s%d argument%s, not %d", name, type->variadic ? "at least " : "", type->length,
              type->length == 1 ? "" : "s", count);
    }
    p = type->members;
    for (n = arguments; n; n = n->b) {
        i++;
        if (p) {
            char what[80];
            if (p->type != n->a->type) {
                snprintf(what, sizeof(what), "argument %d of %s", i, name);
            }
            n->a = convert(at, p->type, n->a, what);
            p = p->next;
        } else {
            n->a = decay(n->a);
            if (type->variadic && IS_FLOAT(n->a->type)) {
                /* Tells printf that this program needs its part for %f, which it leaves out of all others. */
                n->a = runtime("__fpass", n->a->type, n->a, NULL);
            }
        }
        if (!IS_SCALAR(n->a->type)) {
            if (n->a->type->kind == Y_STRUCT) {
                error(at, "structs cannot be passed by value in Tern C; pass a pointer with &");
            } else {
                error(at, "argument %d of %s has no value", i, name);
            }
            n->a = ZERO();
        }
    }
    n = new_node(N_CALL, type->to, decay(function), NULL);
    n->b = arguments;
    n->value = count;
    n->effect = 1;
    n->calls = 1;
    function_calls = 1;
    return n;
}

struct node *builtin(int at, struct name *name, struct node *arguments, int count)
{
    static const struct { const char *name; char op; char least; char most; } builtins[] = {
        { "__in", N_IN, 1, 1 }, { "__out", N_OUT, 2, 2 }, { "__syscall", N_SYSCALL, 1, 5 }, { "__trit", N_TRIT, 2, 2 },
        { "__nti", N_NTI, 1, 1 }, { "__pti", N_PTI, 1, 1 }, { "__cons", N_CONSENSUS, 2, 2 }, { "__mulh", N_MULH, 2, 2 },
        { "__dot", N_DOT, 2, 2 }, { "__swap", N_SWAP, 2, 2 }
    };
    int i = 0;
    int least;
    int most;
    int number_of = 0;
    struct node *n;
    struct node *a;
    struct node *b;
    while (strcmp(builtins[i].name, name->text) != 0) {
        i++;
    }
    for (n = arguments; n; n = n->b) {
        number_of++;
        n->a = decay(n->a);
        if (!IS_SCALAR(n->a->type)) {
            error(at, "argument %d of %s has no value", number_of, name->text);
            n->a = ZERO();
        }
    }
    least = builtins[i].least;
    most = builtins[i].most;
    if (count < least || count > most) {
        if (least == most) {
            error(at, "%s takes %d argument%s, not %d", name->text, least, most == 1 ? "" : "s", count);
        } else {
            error(at, "%s takes %d to %d arguments, not %d", name->text, least, most, count);
        }
        return ZERO();
    }
    a = arguments->a;
    b = count > 1 ? arguments->b->a : NULL;
    switch (builtins[i].op) {
    case N_NTI:
    case N_PTI:
        if (IS_NUMBER(a)) {
            return number(builtins[i].op == N_NTI ? __nti(a->value) : __pti(a->value), &type_int);
        }
        return new_node(builtins[i].op, &type_int, a, NULL);
    case N_CONSENSUS:
    case N_DOT:
    case N_MULH:
        return arithmetic(at, builtins[i].op, a, b);
    case N_TRIT:
        if (!IS_NUMBER(b)) {
            n = new_node(N_TRIT, &type_trit, a, b);
            n->need += 2;
            return n;
        }
        a = arithmetic(at, N_SHR, retype(a, &type_int), b);
        return retype(arithmetic(at, N_MASK, a, number(1, &type_int)), &type_trit);
    case N_IN:
        n = new_node(N_IN, &type_int, a, NULL);
        break;
    case N_OUT:
        n = new_node(N_OUT, &type_void, a, b);
        n->need++;
        break;
    case N_SWAP:
        if (a->type->kind != Y_POINTER || !IS_SCALAR(a->type->to) || size_of(a->type->to) != 2) {
            error(at, "__swap needs the address of a word, such as &lock with int lock, not '%s'", show(a->type));
            return ZERO();
        }
        n = dereference(at, a);
        n = new_node(N_SWAP, n->type, n, convert(at, n->type, b, "argument 2 of __swap"));
        n->need++;
        break;
    default:
        n = new_node(N_SYSCALL, &type_int, NULL, arguments);
        n->value = count;
        n->calls = 1;
        function_calls = 1;
    }
    n->effect = 1;
    return n;
}
