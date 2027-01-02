/* express.c - translates expressions. Each function handles the operators of one rank and calls the function for the
   next higher rank for what stands between them. The code leaves the result on top of the stack; the function
   returns its type.

       OR XOR   AND   NOT   = <> < > <= >=   + -   MOD   \   * /   sign   ^        (weakest to strongest) */
#include "basic.h"

#define MOST_DEPTH 30

static int depth;                      /* brackets inside brackets: this translator calls itself for them */

void expression_begin(void)
{
    depth = 0;
}

int comparison(void)
{
    if (token.kind != T_SIGN) {
        return 0;
    }
    switch (token.key) {
    case '<':  return WHEN(1, -1, -1);
    case '=':  return WHEN(-1, 1, -1);
    case '>':  return WHEN(-1, -1, 1);
    case S_LE: return WHEN(1, 1, -1);
    case S_GE: return WHEN(-1, 1, 1);
    case S_NE: return WHEN(1, -1, 1);
    }
    return 0;
}

/* Brings the two values on top to the same type and returns it. */
static int agree(int left, int right)
{
    if (left == TEXT || right == TEXT || left == NOTHING || right == NOTHING) {
        if (left != right && !checking) {
            fail("A text and a number do not go together here");
        }
        return left;
    }
    if (left == WHOLE && right == REAL) {
        emit_op(O_TOREAL2);
    } else {
        convert(right, left | right);
    }
    return left | right;               /* | is the larger one, trit by trit */
}

void compare(int left, int right, int when)
{
    int type = agree(left, right);
    emit1(type == TEXT ? O_COMPARETEXT : type == WHOLE ? O_COMPARE : O_COMPAREREAL, when);
}

/* --- names, functions and brackets --- */

/* "(1, 2)" behind the name of an array */
int index_values(void)
{
    int dims = 0;
    need_sign('(');
    do {
        if (++dims > MOST_DIMS) {
            fail("An array has at most 4 indices");
        }
        expression_of(WHOLE);
    } while (take_sign(','));
    need_sign(')');
    return dims;
}

/* Makes the address of the element out of them. */
void element(struct name *n, int dims)
{
    emit1(O_ELEMENT, n->ref);
    emit(n->type);
    emit(dims);
}

struct name *element_here(const char *bare, const char *name, int type)
{
    struct name *whole = record_count ? find_name(bare, N_RECORDS) : NULL;
    struct name *n;
    if (whole) {
        int dims = index_values();
        n = field_of(bare, whole);
        element(n, dims);
        return n;
    }
    n = use_name(name, type, N_ARRAY);
    element(n, index_values());
    if (checking && take_sign('.')) {  /* a field, but nobody knows of which type */
        next();
    }
    return n;
}

static union cell *do_fixed(union cell *sp)
{
    struct text *t = sp[-1].text;
    int length = sp->whole;
    if (text_length(t) != length) {
        struct text *new = text_make(length);
        int have = text_length(t) < length ? text_length(t) : length;
        memset(new->at, ' ', length);
        memcpy(new->at, text_at(t), have);
        text_drop(t);
        sp[-1].text = new;
    }
    return sp - 1;
}

static union cell *do_check_trit(union cell *sp)
{
    if (sp->whole < -1 || sp->whole > 1) {
        failf("A TRIT is -1, 0 or 1, but not %d", sp->whole);
    }
    return sp;
}

/* A STRING * 5 has its 5 characters from the moment that somebody looks at it. What is stored may be longer or shorter. */
static void make_fixed(struct name *n)
{
    if (n->fixed > 0) {
        emit1(O_PUSH, n->fixed);
        emit_do(do_fixed);
    }
}

void fetch_value(struct name *n)
{
    emit_op(n->type == TEXT ? O_FETCHTEXT : n->type == REAL ? O_FETCHREAL : O_FETCH);
    make_fixed(n);
}

void get_value(struct name *n)
{
    emit1(n->type == TEXT ? O_GETTEXT : O_GET, n->ref);
    make_fixed(n);
}

void check_store(struct name *n)
{
    if (n->fixed == IS_TRIT) {
        emit_do(do_check_trit);
    }
}

/* The fields of a record, as the next parameters of the SUB */
static void record_argument(struct routine *r, int first)
{
    int record = r->param_record[first];
    if (r->param_array[first]) {
        char name[NAME_MAX];
        struct name *n = token.kind == T_NAME ? find_name(token.name, N_RECORDS) : NULL;
        if (n == NULL || n->fixed != record) {
            failf("I expected an array of the TYPE %s here", record_name(record));
        }
        strcpy(name, token.name);
        next();
        if (take_sign('(')) {
            need_sign(')');
        }
        for (int i = 0; i < record_fields(record); i++) {
            struct name *field = record_field(name, record, i, 0, N_ARRAY);
            if (field) {
                emit1(O_PUSHARRAY, field->ref);
                emit(field->type);
            }
        }
    } else {
        struct whole w;
        if (!record_here(&w) || w.record != record) {
            failf("I expected a record of the TYPE %s here", record_name(record));
        }
        for (int i = 0; i < record_fields(record); i++) {
            fetch_field(&w, i);
        }
    }
}

/* The arguments of a SUB or FUNCTION. closed: they stand in brackets. */
void arguments(int number, int closed)
{
    struct routine *r = &routines[number];
    int count = 0;
    if (closed) {
        need_sign('(');
    }
    if (!at_end() && !(closed && is_sign(')'))) {
        do {
            if (count == r->params) {
                break;
            }
            if (r->param_record[count]) {
                int record = r->param_record[count];
                record_argument(r, count);
                for (int i = 0; i < record_fields(record); i++) {
                    count += !is_record_field(record, i);
                }
                continue;
            }
            if (r->param_array[count]) {
                struct name *n;
                char name[NAME_MAX];
                if (token.kind != T_NAME || variable_name(name) != r->param_type[count] && !checking) {
                    fail("I expected the name of an array of the right type here");
                }
                no_record(token.name, N_RECORDS, token.start);
                n = use_name(name, r->param_type[count], N_ARRAY);
                next();
                if (take_sign('(')) {
                    need_sign(')');
                }
                emit1(O_PUSHARRAY, n->ref);
                emit(n->type);
            } else {
                expression_of(r->param_type[count]);
            }
            count++;
        } while (take_sign(','));
    }
    if (count < r->params || is_sign(',') || !closed && !at_end()) {
        failf("%s needs %d %s", r->name, r->params, r->params == 1 ? "value" : "values");
    }
    if (closed) {
        need_sign(')');
    }
    emit1(O_CALL, (int)r);
}

static const struct function *find_function(const struct function *f, const char *name)
{
    int letter = name[0];
    if (name[1] == 0 || isdigit(name[1])) {
        return NULL;                   /* A and A1 are the names old programs are made of */
    }
    for (; f->name; f++) {
        if (f->name[0] == letter && strcmp(f->name, name) == 0) {
            return f;
        }
    }
    return NULL;
}

/* Functions that came later than the first programs: without brackets they are the variables that these may have. */
int is_late(const char *name)
{
    /* 2026-12-31: a list, since there are more of them now.
       return strcmp(name, "PLAY") == 0 || strcmp(name, "FRE") == 0 || strcmp(name, "SHELL") == 0; */
    static const char late[] = " PLAY FRE SHELL CBRT LOG2 LOG3 HELD STICK STRIG LIKE PARTS PART$ REPLACE$ TRIM$ ";
    const char *found = strstr(late, name);
    return found && found[-1] == ' ' && found[strlen(name)] == ' ';
}

int is_function(const char *name)
{
    return find_function(functions, name) || find_function(math_functions, name);
}

static int call_function(const struct function *f)
{
    const char *p = f->takes;
    int type = f->type;
    int optional = 0;
    int first = 1;
    int type_given;
    action what = f->real;
    int brackets;
    next();
    if (f->name[0] == 'U' && strcmp(f->name, "UBOUND") == 0 || f->name[0] == 'L' && strcmp(f->name, "LBOUND") == 0) {
        struct name *n;
        char name[NAME_MAX];
        need_sign('(');
        if (token.kind != T_NAME) {
            fail("I expected the name of an array here");
        }
        type_given = variable_name(name);
        n = find_name(token.name, N_RECORDS);
        if (n) {                       /* the arrays for its fields have all the same size */
            int i = 0;
            while (is_record_field(n->fixed, i)) {
                i++;
            }
            n = record_field(token.name, n->fixed, i, 0, N_ARRAY);
        } else {
            n = use_name(name, type_given, N_ARRAY);
        }
        next();
        if (take_sign('(')) {
            need_sign(')');
        }
        emit1(O_PUSHARRAY, n->ref);
        emit(n->type);
        if (take_sign(',')) {
            expression_of(WHOLE);
        } else {
            emit1(O_PUSH, 1);
        }
        need_sign(')');
        emit_do(what);
        return WHOLE;
    }
    if (record_count && strcmp(f->name, "LEN") == 0 && is_sign('(')) {     /* LEN(record): its size in a file */
        char *start = token.start;
        struct whole w;
        next();
        if (record_here(&w)) {
            emit1(O_PUSH, record_size(w.record));
            need_sign(')');
            return WHOLE;
        }
        source = start;
        next();
    }
    if (*p == 0) {
        emit_do(what);
        return type;
    }
    brackets = is_sign('(');
    if (brackets) {
        next();
    } else if (*p != '?') {
        failf("%s needs a value in brackets", f->name);
    }
    for (; *p; p++) {
        if (*p == '?') {
            optional = 1;
            continue;
        }
        if (optional && (!brackets || is_sign(')'))) {
            emit1(O_PUSH, *p == 'p' ? 1 : -1);        /* the function knows what to do with it */
            continue;
        }
        if (!first) {
            need_sign(',');
        }
        switch (*p) {
        case 'f':                      /* the number of a file: #1 or 1 */
            take_sign('#');
            expression_of(WHOLE);
            break;
        case 'w':
            if (what == do_point && mapped) {              /* POINT(x, y) in the coordinates of a WINDOW */
                expression_of(REAL);
                if (!first) {
                    emit1(O_PUSH, 0);
                    emit_do(do_point_map);
                }
                break;
            }
            expression_of(WHOLE);
            break;
        case 'x':                      /* a text or a number: two functions */
            type_given = expression();
            if (type_given != TEXT) {
                convert(type_given, WHOLE);
                what = f->whole;
            }
            break;
        case 'p':
        case 'r':
            expression_of(REAL);
            break;
        case 't':
            expression_of(TEXT);
            break;
        case 'c':                      /* a character: "x" or its number */
            type_given = expression();
            if (type_given != TEXT) {
                convert(type_given, WHOLE);
                emit_do(do_chr);
            }
            break;
        case 's':                      /* INSTR: the first of three may be missing */
            type_given = expression();
            if (type_given == TEXT) {
                emit1(O_PUSH, 1);
                emit_do(do_swap);
                p++;
            } else {
                convert(type_given, WHOLE);
            }
            break;
        case 'n':
            type_given = expression();
            if (type_given == TEXT) {
                fail("I expected a number here, not a text");
            }
            if (type_given == WHOLE) {
                what = f->whole;
                type = type == REAL ? WHOLE : type;
            }
        }
        first = 0;
    }
    if (brackets) {
        need_sign(')');
    }
    if (what) {
        emit_do(what);
    }
    return type;
}

static int name_value(void)
{
    const struct function *f = find_function(functions, token.name);
    struct name *n;
    int routine;
    if (f == NULL) {
        f = find_function(math_functions, token.name);
    }
    if (f && is_late(f->name) && (source[strspn(source, " ")] != '(' || find_name(f->name, N_ARRAY))) {
        f = NULL;                      /* it may also be a variable, see is_young() */
    }
    if (f) {
        return call_function(f);
    }
    routine = find_routine(token.name);
    if (routine) {
        next();
        if (routine != current_routine || is_sign('(')) {
            if (routines[routine].type == NOTHING) {
                failf("%s is a SUB and has no value. CALL it", routines[routine].name);
            }
            if (!is_sign('(') && routines[routine].params == 0) {
                emit1(O_CALL, (int)&routines[routine]);
            } else {
                arguments(routine, is_sign('('));
            }
            return routines[routine].type;
        }
        n = find_name(routines[routine].name, N_VARIABLE);
    } else {
        char bare[NAME_MAX];
        char *start = token.start;
        char name[NAME_MAX];
        int type = variable_name(name);
        if (record_count) {
            strcpy(bare, token.name);
        }
        next();
        if (is_sign('(')) {
            n = element_here(bare, name, type);
            fetch_value(n);
            return n->type;
        }
        if (record_count) {
            no_record(bare, N_RECORD, start);
        }
        n = use_name(name, type, N_VARIABLE);
    }
    get_value(n);
    return n->type;
}

static int primary(void)
{
    int type;
    switch (token.kind) {
    case T_WHOLE:
        emit1(O_PUSH, token.whole);
        next();
        return WHOLE;
    case T_REAL: {
        union cell value;
        value.real = token.real;
        emit_op(O_PUSHREAL);
        emit(value.whole);
        emit(((int *)&value)[1]);
        next();
        return REAL;
    }
    case T_STRING:
        emit1(O_PUSHTEXT, (int)text_from(token.start, token.length));
        next();
        return TEXT;
    case T_NAME:
        return name_value();
    case T_SIGN:
        if (token.key == '(') {
            next();
            type = expression();
            need_sign(')');
            return type;
        }
    }
    if (token.kind == T_KEY) {
        failf("I expected a value here, but %s is a word of BASIC", token.name);
    }
    fail("I expected a value here: a number, a text or a name");
    return 0;
}

/* --- operators --- */

static int power(void)
{
    int type = primary();
    while (is_sign('^')) {
        int minus;
        next();
        convert(type, REAL);
        minus = take_sign('-');        /* 2 ^ -3 */
        convert(primary(), REAL);
        if (minus) {
            negate(REAL);
        }
        emit_op(O_POWER);
        type = REAL;
    }
    return type;
}

static int signed_value(void)
{
    if (is_sign('-') || is_sign('+')) {
        int minus = is_sign('-');
        int type;
        next();
        type = signed_value();
        if (minus) {
            negate(type);
        } else if (type == TEXT) {
            fail("A text has no sign");
        }
        return type;
    }
    return power();
}

/* Code for a result of whole numbers or of reals. */
static int arithmetic(int left, int right, int whole_op, int real_op)
{
    int type = agree(left, right);
    if (type == TEXT) {
        if (checking) {
            return right == TEXT ? left : right;
        }
        fail("I can add texts, but not subtract or multiply them");
    }
    if (type == WHOLE) {
        int folded = fold(whole_op);
        if (folded != NOTHING) {
            return folded;
        }
    }
    emit_op(type == REAL ? real_op : whole_op);
    return type;
}

static int product(void)
{
    int type = signed_value();
    for (;;) {
        if (take_sign('*')) {
            type = arithmetic(type, signed_value(), O_MUL, O_MULREAL);
        } else if (take_sign('/')) {
            convert(type, REAL);
            convert(signed_value(), REAL);
            emit_op(O_DIVREAL);
            type = REAL;
        } else {
            return type;
        }
    }
}

static int whole_quotient(void)
{
    int type = product();
    while (take_sign('\\')) {
        convert(type, WHOLE);
        convert(product(), WHOLE);
        emit_op(O_DIV);
        type = WHOLE;
    }
    return type;
}

static int remainder(void)
{
    int type = whole_quotient();
    while (take_key(K_MOD)) {
        convert(type, WHOLE);
        convert(whole_quotient(), WHOLE);
        emit_op(O_MOD);
        type = WHOLE;
    }
    return type;
}

static int sum(void)
{
    int type = remainder();
    for (;;) {
        if (take_sign('+')) {
            int right = remainder();
            if (type == TEXT && right == TEXT) {
                emit_op(O_JOIN);
            } else {
                type = arithmetic(type, right, O_ADD, O_ADDREAL);
            }
        } else if (take_sign('-')) {
            type = arithmetic(type, remainder(), O_SUB, O_SUBREAL);
        } else {
            return type;
        }
    }
}

static int relation(void)
{
    int type = sum();
    int when = comparison();
    while (when) {
        next();
        compare(type, sum(), when);
        type = WHOLE;
        when = comparison();
    }
    return type;
}

static int inversion(void)
{
    if (take_key(K_NOT)) {
        convert(inversion(), WHOLE);
        negate(WHOLE);                 /* turning every trit around is the same as changing the sign */
        return WHOLE;
    }
    return relation();
}

static int logic(int type, int (*next_rank)(void), int op)
{
    convert(type, WHOLE);
    convert(next_rank(), WHOLE);
    emit_op(op);
    return WHOLE;
}

static int conjunction(void)
{
    int type = inversion();
    while (take_key(K_AND)) {
        type = logic(type, inversion, O_AND);
    }
    return type;
}

int expression(void)
{
    int type;
    if (++depth > MOST_DEPTH) {
        fail("There are too many brackets inside each other");
    }
    type = conjunction();
    for (;;) {
        if (take_key(K_OR)) {
            type = logic(type, conjunction, O_OR);
        } else if (take_key(K_XOR)) {
            type = logic(type, conjunction, O_XOR);
        } else {
            depth--;
            return type;
        }
    }
}

void expression_of(int type)
{
    char *start = token.start - (token.kind == T_STRING);
    int given = expression();
    if ((given == TEXT) != (type == TEXT)) {
        token.start = start;           /* the message shall point at the beginning */
        token.kind = T_NAME;
    }
    convert(given, type);
}

void condition(void)
{
    int type = expression();
    if (type == TEXT && !checking) {
        fail("A condition must be a number, such as the result of a comparison");
    }
    if (type == REAL) {
        emit_op(O_SIGN);
    }
}

/* A variable or an element of an array that shall get a value: pushes its address. */
/* What stores through an address cannot look at the value. */
static void no_trit(struct name *n)
{
    if (n->fixed == IS_TRIT) {
        fail("A TRIT gets its value only by =, so that it can be checked. Take another variable here");
    }
}

int place(void)
{
    struct name *n = variable_here();
    no_trit(n);
    return n->type;
}

/* A variable or an element: pushes its address. */
struct name *variable_here(void)
{
    char bare[NAME_MAX];
    char *start = token.start;
    char name[NAME_MAX];
    int type;
    struct name *n;
    if (token.kind != T_NAME) {
        fail("I expected a variable here");
    }
    type = variable_name(name);
    if (record_count) {
        strcpy(bare, token.name);
    }
    next();
    if (is_sign('(')) {
        return element_here(bare, name, type);
    }
    if (record_count) {
            no_record(bare, N_RECORD, start);
        }
    n = use_name(name, type, N_VARIABLE);
    if (n->kind == N_CONSTANT) {
        failf("%s is a constant and cannot be changed", name);
    }
    emit1(O_ADDRESS, n->ref);
    return n;
}
