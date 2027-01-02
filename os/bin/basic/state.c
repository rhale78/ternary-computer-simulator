/* state.c - translates the statements that do not contain others: assignments, DIM, OPEN, LINE ...
   The values a statement needs go on the stack in the order of the program; then O_DO calls a function for it. */
#include "basic.h"

/* --- small helpers --- */

static void whole(void)
{
    expression_of(WHOLE);
}

/* "(x, y)" or "STEP (x, y)": from the last point on, or from the first point of this statement when it is the second */
static void point(int second)
{
    int step = take_key(K_STEP) ? 1 + second : 0;
    int type = mapped ? REAL : WHOLE;
    need_sign('(');
    expression_of(type);
    need_sign(',');
    expression_of(type);
    need_sign(')');
    if (mapped) {
        emit1(O_PUSH, step);
        emit_do(do_point_map);
    } else if (step) {
        emit1(O_PUSH, step);
        emit_do(do_step);
    }
}

/* ", colour" or nothing */
static void color(void)
{
    if (take_sign(',') && !is_sign(',') && !at_end()) {
        whole();
    } else {
        emit1(O_PUSH, NO_COLOR);
    }
}

/* The name of a variable that is made here, and what is known of its type before AS or the brackets are read. */
struct made {
    char name[NAME_MAX];
    int bare;
    int type;
    int fixed;
};

static void made_name(struct made *m, const char *problem)
{
    if (token.kind != T_NAME) {
        fail(problem);
    }
    strcpy(m->name, token.name);
    m->bare = token.bare;
    m->type = token.type;
    m->fixed = 0;
    next();
}

/* "AS INTEGER" or nothing: now the name gets its character. */
static void made_type(struct made *m, int kind, int shared)
{
    char before[NAME_MAX];
    struct name *n;
    if (is_key(K_AS)) {
        if (!m->bare) {
            failf("The last character of %s tells its type already", m->name);
        }
        strcpy(before, m->name);
        typed_name(before);
        n = find_name(before, kind);
        next();
        declare(m->name, as_type(), shared);
        m->fixed = as_fixed;
        m->type = typed_name(m->name);
        if (n && strcmp(before, m->name) != 0) {
            failf("%s was used before it got this type", before);
        }
    } else if (m->bare) {
        m->type = typed_name(m->name);
    }
}

int is_word(const char *word)
{
    return token.kind == T_NAME && strcmp(token.name, word) == 0;
}

/* "#1," */
void file_value(void)
{
    take_sign('#');
    whole();
}

/* --- values --- */

static void store_op(int type)
{
    emit_op(type == TEXT ? O_STORETEXT : type == REAL ? O_STOREREAL : O_STORE);
}

/* Do the brackets that begin here go to the end of the statement, as in "Draw (1, 2)"? */
static int all_in_brackets(void)
{
    int open = 0;
    const char *p = token.start;
    for (; *p; p++) {
        if (*p == '"') {
            do {
                p++;
            } while (*p && *p != '"');
            if (*p == 0) {
                return 0;
            }
        }
        open += *p == '(';
        if (*p == ')' && --open == 0) {
            p++;
            break;
        }
    }
    while (*p == ' ') {
        p++;
    }
    return *p == 0 || *p == ':' || *p == '\'';
}

static void call(void)
{
    int routine;
    if (token.kind != T_NAME) {
        fail("I expected the name of a SUB here");
    }
    routine = find_routine(token.name);
    if (routine == 0) {
        failf("There is no SUB %s", token.name);
    }
    if (routines[routine].type != NOTHING) {
        failf("%s is a FUNCTION. Use its value, as in PRINT %s", token.name, token.name);
    }
    next();
    arguments(routine, is_sign('(') && all_in_brackets());
}

static void seek(void);
static int event_switch(void);
static void own_key(void);
static void set_middle(void);

static void assignment(void)
{
    char bare[NAME_MAX];
    char name[NAME_MAX];
    struct whole record;
    int type;
    int routine;
    struct name *n;
    if (token.kind != T_NAME) {
        fail("I expected the name of a variable here");
    }
    if (is_formula()) {
        formula_statement();
        return;
    }
    routine = find_routine(token.name);
    if (routine && routine != current_routine || routine && routines[routine].type == NOTHING) {
        call();
        return;
    }
    if (token.name[0] == 'S' && is_word("SEEK") && source[strspn(source, " ")] != '=') {
        seek();
        return;
    }
    if (token.type == TEXT && (is_word("DATE$") || is_word("TIME$"))) {
        action what = token.name[0] == 'D' ? do_set_date : do_set_time;
        next();
        need_sign('=');
        expression_of(TEXT);
        emit_do(what);
        return;
    }
    if (event_switch()) {
        return;
    }
    if (is_word("KEY") && token.bare && source[strspn(source, " ")] != '(' && source[strspn(source, " ")] != '=') {
        own_key();
        return;
    }
    if (is_word("MID$") && source[strspn(source, " ")] == '(') {
        set_middle();
        return;
    }
    if (record_count && record_here(&record)) {
        record_assignment(&record);
        return;
    }
    type = variable_name(name);
    if (record_count) {
        strcpy(bare, token.name);
    }
    next();
    if (is_sign('(')) {
        n = element_here(bare, name, type);
        type = n->type;
        need_sign('=');
        if (checking) {                /* the type of a field is not known */
            expression();
            return;
        }
        expression_of(type);
        check_store(n);
        store_op(type);
        return;
    }
    if (!is_sign('=')) {
        failf("I do not know the statement %s", name);
    }
    n = use_name(name, type, N_VARIABLE);
    if (n->kind == N_CONSTANT) {
        failf("%s is a constant and cannot be changed", name);
    }
    next();
    expression_of(type);
    check_store(n);
    emit1(type == TEXT ? O_PUTTEXT : O_PUT, n->ref);
}

static void constant(void)
{
    next();
    do {
        char name[NAME_MAX];
        int type;
        struct name *n;
        if (token.kind != T_NAME) {
            fail("I expected a name for the constant here");
        }
        type = variable_name(name);
        next();
        need_sign('=');
        expression_of(type);
        if (find_name(name, N_VARIABLE)) {
            failf("%s is in use already", name);
        }
        n = new_name(name, type, N_CONSTANT, current_routine);
        n->ref = new_cells(1);
        n->shared = current_routine == 0;
        emit1(type == TEXT ? O_PUTTEXT : O_PUT, n->ref);
    } while (take_sign(','));
}

/* REDIM: is the array one of this SUB alone, or could somebody else be using it? */
#define OWN    1
#define SHARED 2
#define ONCE   3                       /* the array of a STATIC: only the first time */

/* STATIC a, b(10): variables of a SUB that keep their values until the next call */
static void lasting_name(struct made *m, int kind)
{
    struct name *n = find_name(m->name, kind);
    if (n && n->owner == current_routine && !n->lasting) {
        failf("%s is in use already", m->name);
    }
    if (n == NULL || n->owner != current_routine) {
        make_lasting(new_name(m->name, m->type, kind, current_routine));
    }
}

/* "(10, 1 TO 5)": pushes low, high, low, high ... and returns how many pairs. The first bracket is taken already. */
static int bounds(void)
{
    int dims = 0;
    do {
        if (++dims > MOST_DIMS) {
            fail("An array has at most 4 indices");
        }
        whole();
        if (take_key(K_TO)) {
            whole();
        } else {                       /* DIM A(10) has the elements 0 to 10, or 1 to 10 after OPTION BASE 1 */
            emit1(O_PUSH, lowest);
            emit_do(do_swap);
        }
    } while (take_sign(','));
    need_sign(')');
    return dims;
}

/* DIM p AS PERSON or DIM people(100) AS PERSON: a variable or an array for each field */
static void dimension_record(struct made *m, int record, int key, int shared)
{
    int kind = is_sign('(') ? N_ARRAY : N_VARIABLE;
    char *start = source;              /* behind the bracket */
    int empty = 0;
    if (!m->bare) {
        failf("The last character of %s tells its type already", m->name);
    }
    if (kind == N_ARRAY) {
        empty = source[strspn(source, " ")] == ')';
        if (empty && key != K_STATIC && key != K_COMMON) {
            fail("I expected the size of the array here");
        }
    } else if (key == K_REDIM) {
        fail("REDIM is for arrays");
    }
    record_made(m->name, record, shared, kind);
    for (int i = 0; i < record_fields(record); i++) {
        struct name *n = record_field(m->name, record, i, shared, kind);
        if (n == NULL) {
            continue;
        }
        if (n->ref == 0 && !n->lasting) {                  /* it is new, unless it is the first cell of a frame */
            if (key == K_STATIC || routines[current_routine].lasting) {
                make_lasting(n);
            } else if (compile_line < 0 && current_routine) {
                make_lasting(n);
            } else {
                n->ref = new_cells(1);
                n->lasting = -1;
            }
        }
        if (key == K_COMMON) {
            common_add(n);
        }
        if (kind == N_ARRAY && !empty) {
            int dims;
            source = start;
            next();
            dims = bounds();
            emit1(O_DIM, n->ref);
            emit(n->type);
            emit(dims);
            emit(key == K_REDIM ? n->ref <= 0 && !n->borrowed ? OWN : SHARED : n->lasting > 0 ? ONCE : 0);
        }
    }
    if (kind == N_ARRAY && empty) {
        next();
        next();
    }
    need_key(K_AS, "AS");
    next();
}

/* COMMON SHARED a, b$, c(), p AS PERSON */
static void common(void)
{
    int shared;
    next();
    shared = take_key(K_SHARED);
    if (current_routine || compile_line < 0) {
        fail("COMMON belongs into the main program");
    }
    do {
        struct made m;
        struct name *n;
        int kind;
        int record;
        made_name(&m, "I expected the name of a variable here");
        record = record_ahead(token.start);
        if (record) {
            dimension_record(&m, record, K_COMMON, shared);
            continue;
        }
        kind = take_sign('(') ? N_ARRAY : N_VARIABLE;
        if (kind == N_ARRAY) {
            need_sign(')');
        }
        made_type(&m, kind, shared);
        n = use_name(m.name, m.type, kind);
        n->fixed = m.fixed;
        n->shared |= shared;
        common_add(n);
    } while (take_sign(','));
}

static void dimension(int key)
{
    int again = key == K_REDIM;
    int lasting = key == K_STATIC;
    int shared;
    next();
    shared = take_key(K_SHARED);
    if (shared && current_routine) {
        fail("DIM SHARED belongs into the main program");
    }
    if (lasting && (shared || !current_routine)) {
        fail("STATIC belongs into a SUB or FUNCTION. The variables of the main program keep their values anyway");
    }
    do {
        struct made m;
        int dims;
        int record;
        struct name *n;
        made_name(&m, "I expected the name of an array here");
        record = record_ahead(token.start);
        if (record) {
            dimension_record(&m, record, key, shared);
            continue;
        }
        if (!take_sign('(')) {
            made_type(&m, N_VARIABLE, shared);
            if (lasting) {
                lasting_name(&m, N_VARIABLE);
            }
            n = use_name(m.name, m.type, N_VARIABLE);
            n->shared |= shared;
            n->fixed = m.fixed;
            continue;
        }
        if (lasting && take_sign(')')) {           /* DIM or the first use gives it a size */
            made_type(&m, N_ARRAY, 0);
            lasting_name(&m, N_ARRAY);
            continue;
        }
        dims = bounds();
        made_type(&m, N_ARRAY, shared);
        if (lasting) {
            lasting_name(&m, N_ARRAY);
        }
        n = use_name(m.name, m.type, N_ARRAY);
        n->shared |= shared;
        if (m.fixed) {                 /* REDIM a(5) says nothing about it */
            n->fixed = m.fixed;
        }
        emit1(O_DIM, n->ref);
        emit(m.type);
        emit(dims);
        emit(again ? n->ref <= 0 && !n->borrowed ? OWN : SHARED : n->lasting ? ONCE : 0);
    } while (take_sign(','));
}

/* SHARED p AS PERSON: the variables for the fields. Returns 0 when the name is no record of the main program. */
static int shared_record(const char *name, int kind)
{
    int routine = current_routine;
    struct name *outer;
    int variable = kind == N_RECORDS ? N_ARRAY : N_VARIABLE;
    int record;
    current_routine = 0;
    outer = find_name(name, kind);
    current_routine = routine;
    if (outer == NULL) {
        return 0;
    }
    record = outer->fixed;
    record_made(name, record, 0, variable);
    for (int i = 0; i < record_fields(record); i++) {
        struct name *inner;
        current_routine = 0;
        outer = record_field(name, record, i, 0, variable);
        current_routine = routine;
        inner = record_field(name, record, i, 0, variable);
        if (outer) {
            inner->ref = outer->ref;
            inner->borrowed = 1;
        }
    }
    if (take_key(K_AS)) {
        as_type();
        if (as_record != record) {
            failf("%s has another type in the main program", name);
        }
    }
    return 1;
}

/* SHARED a, b(): in a SUB, uses these variables of the main program. */
static void shared(void)
{
    next();
    if (current_routine == 0) {
        fail("SHARED belongs into a SUB or FUNCTION. In the main program it is DIM SHARED");
    }
    do {
        struct made m;
        int kind;
        int routine = current_routine;
        struct name *outer;
        struct name *inner;
        char bare[NAME_MAX];
        made_name(&m, "I expected the name of a variable here");
        strcpy(bare, m.name);
        kind = is_sign('(') ? N_ARRAY : N_VARIABLE;
        if (take_sign('(')) {
            need_sign(')');
        }
        if (shared_record(bare, kind == N_ARRAY ? N_RECORDS : N_RECORD)) {
            continue;
        }
        current_routine = 0;           /* it has the type that the main program has given to it */
        made_type(&m, kind, 0);
        outer = use_name(m.name, m.type, kind);
        inner = m.bare ? find_name(bare, N_TYPE) : NULL;
        current_routine = routine;
        if (inner) {
            declare(bare, inner->type, 0);
        }
        inner = new_name(m.name, m.type, kind, routine);
        inner->ref = outer->ref;
        inner->borrowed = 1;
        inner->fixed = outer->fixed;
    } while (take_sign(','));
}

/* --- files, pictures and the rest --- */

/* OPEN name FOR mode AS #1 LEN = 40. Without a mode it is RANDOM */
static void open(void)
{
    int mode = 0;
    next();
    expression_of(TEXT);
    if (take_sign(',')) {              /* the old form: OPEN "R", #1, "NAME", 40 */
        file_value();
        need_sign(',');
        expression_of(TEXT);
        if (take_sign(',')) {
            whole();
        } else {
            emit1(O_PUSH, -1);
        }
        emit_do(do_open_old);
        return;
    }
    if (!is_key(K_AS)) {
        need_key(K_FOR, "FOR");
    }
    if (is_word("RANDOM") || is_key(K_AS)) {
        mode = 'R';
    } else if (is_word("BINARY")) {
        mode = 'B';
    } else if (is_key(K_INPUT)) {
        mode = 'r';
    } else if (is_key(K_OUTPUT)) {
        mode = 'w';
    } else if (is_key(K_APPEND)) {
        mode = 'a';
    } else {
        fail("I expected INPUT, OUTPUT, APPEND, RANDOM or BINARY here");
    }
    if (!is_key(K_AS)) {
        next();
    }
    need_key(K_AS, "AS");
    file_value();
    emit1(O_PUSH, mode);
    if (is_word("LEN")) {
        next();
        need_sign('=');
        whole();
    } else {
        emit1(O_PUSH, mode == 'B' ? 1 : 128);
    }
    emit_do(do_open);
}

/* SEEK #1, 5 */
static void seek(void)
{
    next();
    file_value();
    need_sign(',');
    whole();
    emit_do(do_seek);
}

static void value_size(struct name *n)
{
    emit1(O_PUSH, n->type);
    emit1(O_PUSH, n->fixed);
}

/* GET #1, record, variable and PUT #1, record, variable. Without a record it is the next one. The variable may be a record of
   a TYPE: then all its fields go. */
static void transfer(int put)
{
    struct whole w;
    file_value();
    need_sign(',');
    if (is_sign(',')) {
        emit1(O_PUSH, NO_RECORD);
    } else {
        whole();
    }
    need_sign(',');
    emit1(O_PUSH, put);
    emit_do(do_record);
    if (record_here(&w)) {
        if (record_size(w.record) == 0) {
            return;
        }
        for (int i = 0; i < record_fields(w.record); i++) {
            struct name *n;
            if (is_record_field(w.record, i)) {
                continue;
            }
            n = whole_field(&w, i);
            if (!w.index) {
                emit1(O_ADDRESS, n->ref);
            }
            if (put) {
                fetch_value(n);
            }
            value_size(n);
            emit_do(put ? do_record_put : do_record_get);
        }
    } else {
        struct name *n = variable_here();
        if (put) {
            fetch_value(n);
        }
        value_size(n);
        emit_do(put ? do_record_put : do_record_get);
    }
    emit_do(do_record_end);
}

/* --- more pictures --- */

/* The array of GET (x, y)-(x, y), a: a name alone, or with empty brackets */
static struct name *picture_array(void)
{
    char name[NAME_MAX];
    struct name *n;
    int type;
    if (token.kind != T_NAME || (type = variable_name(name)) == TEXT) {
        fail("I expected the name of an array of numbers here");
    }
    n = use_name(name, type, N_ARRAY);
    next();
    if (take_sign('(')) {
        need_sign(')');
    }
    emit1(O_PUSHARRAY, n->ref);
    emit(n->type);
    return n;
}

static void get_statement(void)
{
    next();
    if (!is_sign('(') && !is_key(K_STEP)) {
        transfer(0);
        return;
    }
    point(0);
    need_sign('-');
    point(1);
    need_sign(',');
    picture_array();
    emit_do(do_get_picture);
}

/* PUT (x, y), a, PSET or XOR, AND, OR, PRESET: see mix() in picture.c. A number instead of PSET is a colour that is left out. */
static void put_statement(void)
{
    next();
    if (!is_sign('(') && !is_key(K_STEP)) {
        transfer(1);
        return;
    }
    point(0);
    need_sign(',');
    picture_array();
    if (!take_sign(',') || take_key(K_PSET)) {
        emit1(O_PUSH, NO_COLOR);
    } else if (is_key(K_XOR) || is_key(K_AND) || is_key(K_OR) || is_word("PRESET")) {
        emit1(O_PUSH, is_key(K_XOR) ? PUT_XOR : is_key(K_AND) ? PUT_AND : is_key(K_OR) ? PUT_OR : PUT_PRESET);
        next();
    } else {
        whole();
    }
    emit_do(do_put_picture);
}

/* VIEW (x, y)-(x, y), colour, border and WINDOW (x, y)-(x, y). With SCREEN the coordinates keep their zero (VIEW) or their
   direction (WINDOW). */
static void map_points(void)
{
    if (compile_line >= 0 && mapped == 0) {
        mapped = MAP_LATE;
    }
}

static void view(void)
{
    map_points();
    int whole_screen;
    int kept = mapped;
    next();
    if (at_end()) {
        emit_do(do_view_all);
        return;
    }
    whole_screen = take_key(K_SCREEN);
    mapped = 0;                        /* these are always points of the screen */
    point(0);
    need_sign('-');
    point(1);
    color();
    color();
    mapped = kept;
    emit1(O_PUSH, whole_screen);
    emit_do(do_view);
}

static void window(void)
{
    map_points();
    int down;
    next();
    if (at_end()) {
        emit_do(do_window_none);
        return;
    }
    down = take_key(K_SCREEN);
    for (int i = 0; i < 2; i++) {
        need_sign('(');
        expression_of(REAL);
        need_sign(',');
        expression_of(REAL);
        need_sign(')');
        if (i == 0) {
            need_sign('-');
        }
    }
    emit1(O_PUSH, down);
    emit_do(do_window);
}

static void palette(void)
{
    next();
    if (at_end()) {
        emit_do(do_palette_all);
        return;
    }
    whole();
    need_sign(',');
    whole();
    emit_do(do_palette);
}

/* OPTION BASE 1 */
static void option(void)
{
    next();
    if (!is_word("BASE")) {
        fail("I expected BASE here, as in OPTION BASE 1");
    }
    next();
    if (token.kind != T_WHOLE || token.whole != 0 && token.whole != 1) {
        fail("The first index is 0 or 1");
    }
    lowest = token.whole;
    next();
}


static void close(void)
{
    next();
    if (at_end()) {
        emit_do(do_close_all);
        return;
    }
    do {
        file_value();
        emit_do(do_close);
    } while (take_sign(','));
}

/* LINE (x, y)-(x, y), colour, B or BF. Without the first point the line begins where the last one ended. */
static void line(void)
{
    int kind = 0;
    next();
    if (is_key(K_INPUT)) {
        input_statement(1);
        return;
    }
    if (is_sign('-')) {
        emit1(O_PUSH, NO_COLOR);
        emit1(O_PUSH, 0);
    } else {
        point(0);
    }
    need_sign('-');
    point(1);
    color();
    if (take_sign(',')) {
        kind = is_word("B") ? 1 : is_word("BF") ? 2 : 0;
        if (kind == 0) {
            fail("I expected B (box) or BF (filled box) here");
        }
        next();
    }
    emit1(O_PUSH, kind);
    emit_do(do_line);
}

static void circle(void)
{
    int filled = 0;
    next();
    point(0);
    need_sign(',');
    if (mapped) {
        expression_of(REAL);
        emit_do(do_size_map);
    } else {
        whole();
    }
    color();
    if (take_sign(',')) {
        if (!is_word("F")) {
            fail("I expected F (filled) here");
        }
        filled = 1;
        next();
    }
    emit1(O_PUSH, filled);
    emit_do(do_circle);
}

static void paint(void)
{
    next();
    point(0);
    color();
    color();
    emit_do(do_paint);
}

static void swap(void)
{
    int type;
    struct whole record;
    next();
    if (record_here(&record)) {
        need_sign(',');
        record_swap(&record);
        return;
    }
    type = place();
    need_sign(',');
    if (place() != type && !checking) {
        fail("Only two variables of the same type can change places");
    }
    emit1(O_PUSH, type);
    emit_do(do_exchange);
}

static int local_routine;              /* the last SUB with an ON LOCAL ERROR */

/* ON ERROR GOTO 100: the operand is the place to go to, or 0. */
static void on_error(int local)
{
    int op = local ? O_ONLOCAL : O_ONERROR;
    if (local) {
        local_routine = current_routine;
    }
    next();
    if (compile_line < 0) {
        fail("ON ERROR works only in a program, not at the prompt");
    }
    if (take_key(K_RESUME)) {
        need_key(K_NEXT, "NEXT");
        emit1(op, GO_ON);
        return;
    }
    if (!take_key(K_GOTO)) {
        fail("I expected GOTO here, as in ON ERROR GOTO 100, or RESUME NEXT");
    }
    emit_op(op);
    if (token.kind == T_WHOLE && token.whole == 0) {
        emit(0);
        next();
    } else {
        label_use(local ? L_JUMP : L_MAIN);
    }
}

/* RESUME does the statement with the error again, RESUME NEXT goes on behind it, RESUME 100 somewhere else. */
static void resume(void)
{
    next();
    if (compile_line < 0) {
        fail("RESUME works only in a program, not at the prompt");
    }
    if (current_routine && current_routine != local_routine && !checking) {
        fail("In a SUB, RESUME needs an ON LOCAL ERROR GOTO above it");
    }
    if (is_key(K_NEXT) || at_end() || token.kind == T_WHOLE && token.whole == 0) {
        emit1(O_RESUME, is_key(K_NEXT) + (current_routine ? IN_ROUTINE : 0));
        if (!at_end()) {
            next();
        }
        emit(0);
    } else {
        emit1(O_RESUME, current_routine ? IN_ROUTINE : 0);
        label_use(L_JUMP);
    }
}

/* CLEAR , , 2000: old programs ask for memory here. We have enough and only read the numbers. */
static void clear(void)
{
    next();
    if (current_routine) {
        fail("CLEAR belongs into the main program");
    }
    while (!at_end()) {
        if (token.kind != T_WHOLE && !is_sign(',')) {
            fail("I do not understand the rest of this statement");
        }
        next();
    }
    emit_do(do_clear);
}

/* WIDTH 40, 25 or WIDTH #1, 72 */
static void width(void)
{
    next();
    if (is_sign('#')) {
        file_value();
        need_sign(',');
        whole();
        emit1(O_PUSH, NO_COLOR);
    } else {
        emit1(O_PUSH, 0);
        if (is_sign(',')) {
            emit1(O_PUSH, NO_COLOR);
        } else {
            whole();
        }
        color();                       /* the rows, or nothing */
    }
    emit_do(do_width);
}

static void define_types(void)
{
    char *start = source_line + strspn(source_line, " \t");
    if (current_routine) {
        failf("%s belongs into the main program", token.name);
    }
    if (compile_line >= 0 && strnicmp(start, "DEF", 3) != 0) {
        failf("%s must be the first word of a line", token.name);
    }
    default_types();
}

/* --- events --- */

/* The EVENT_... of the token, or -1 */
static int event_kind(void)
{
    static const char *const events[] = { "TIMER", "PLAY", "COM", "KEY", "PEN", "STRIG" };
    if (token.kind == T_KEY && token.key == K_PLAY) {
        return EVENT_PLAY;
    }
    for (int i = 0; i < 6 && token.kind == T_NAME; i++) {
        if (is_word(events[i])) {
            if (i > EVENT_KEY) {
                fail("This computer has no light pen and no joystick. There are ON TIMER, ON KEY, ON COM and ON PLAY");
            }
            return i;
        }
    }
    return -1;
}

/* ON PLAY(3) GOSUB 100 is no ON ... GOSUB with the value of PLAY(3). Returns 1 when it was such a line. */
static int on_event(void)
{
    int kind;
    if (token.kind != T_NAME || source[strspn(source, " ")] != '(' || find_name(token.name, N_ARRAY)
        || strnicmp(behind_brackets(source), "GOSUB", 5) != 0 || (kind = event_kind()) < 0) {
        return 0;
    }
    if (compile_line < 0) {
        fail("Events work only in a program, not at the prompt");
    }
    if (!eventing && !checking) {
        eventing = MAP_LATE;           /* the program is translated once more, now with an O_EVENT before each statement */
    }
    next();
    need_sign('(');
    if (kind == EVENT_TIMER) {
        expression_of(REAL);
        emit_do(do_milliseconds);
    } else {
        whole();
    }
    need_sign(')');
    need_key(K_GOSUB, "GOSUB");
    emit1(O_PUSH, kind);
    emit_op(O_PUSH);
    no_fold();
    if (token.kind == T_WHOLE && token.whole == 0) {
        emit(0);
        next();
    } else {
        label_use(L_MAIN);
    }
    emit_do(do_on_event);
    return 1;
}

/* TIMER ON, KEY(3) STOP, COM(1) OFF, PLAY ON. The token is the first word. Returns 0 when it is something else. */
static int event_switch(void)
{
    const char *p;
    int state;
    int kind;
    int length;
    if (token.name[0] != 'T' && token.name[0] != 'P' && token.name[0] != 'C' && token.name[0] != 'K' || !token.bare) {
        return 0;
    }
    p = behind_brackets(source);
    state = strnicmp(p, "ON", 2) == 0 ? 1 : strnicmp(p, "OFF", 3) == 0 ? -1 : 0;
    length = state < 0 ? 3 : 2;
    if (state == 0) {
        length = 4;
        if (strnicmp(p, "STOP", 4) != 0) {
            return 0;
        }
    }
    if (isalnum(p[length]) || p[length] == '_' || (kind = event_kind()) < 0) {
        return 0;
    }
    next();
    if (kind == EVENT_COM || kind == EVENT_KEY) {
        if (kind == EVENT_KEY && !is_sign('(')) {
            fail("There is no row of function keys to show. KEY(1) ON is for ON KEY(1) GOSUB");
        }
        need_sign('(');
        whole();
        need_sign(')');
    } else {
        emit1(O_PUSH, 0);
    }
    next();
    emit1(O_PUSH, kind);
    emit1(O_PUSH, state);
    emit_do(do_event_state);
    return 1;
}

/* KEY 15, CHR$(4) + "S" */
static void own_key(void)
{
    next();
    whole();
    need_sign(',');
    expression_of(TEXT);
    emit_do(do_own_key);
}

/* --- parts of texts --- */

/* A text variable: pushes its address and its fixed length. */
static void text_variable(void)
{
    struct name *n = variable_here();
    if (n->type != TEXT && !checking) {
        fail("I expected a text variable here, such as A$");
    }
    emit1(O_PUSH, n->fixed);
}

/* LSET a$ = "x" and RSET */
static void justify(int right)
{
    next();
    if (record_count) {
        struct whole w;
        char *start = token.start;
        if (record_here(&w)) {
            fail("LSET and RSET are for texts. Records of the same TYPE are copied by =");
        }
        source = start;
        next();
    }
    text_variable();
    need_sign('=');
    expression_of(TEXT);
    emit1(O_PUSH, right);
    emit_do(do_justify);
}

/* MID$(a$, 2, 3) = "xyz" */
static void set_middle(void)
{
    next();
    need_sign('(');
    text_variable();
    need_sign(',');
    whole();
    if (take_sign(',')) {
        whole();
    } else {
        emit1(O_PUSH, -1);
    }
    need_sign(')');
    need_sign('=');
    expression_of(TEXT);
    emit_do(do_set_middle);
}

/* --- */

static void on(void)
{
    int gosub;
    int count;
    int number = 0;
    next();
    if (is_key(K_ERROR)) {
        on_error(0);
        return;
    }
    if (is_word("LOCAL")) {            /* ON LOCAL ERROR GOTO: only for this SUB */
        next();
        if (!is_key(K_ERROR)) {
            fail("I expected ERROR here, as in ON LOCAL ERROR GOTO 100");
        }
        on_error(current_routine > 0);
        return;
    }
    if (on_event()) {
        return;
    }
    whole();
    gosub = is_key(K_GOSUB);
    if (!gosub && !is_key(K_GOTO)) {
        fail("I expected GOTO or GOSUB here");
    }
    next();
    emit_op(gosub ? O_ONGOSUB : O_ONGOTO);
    count = here;
    emit(0);
    do {
        label_use(L_JUMP);
        number++;
    } while (take_sign(','));
    code[count] = number;
}

/* LOCATE , 5 and LOCATE 3: numbers with commas between them, at most `count`. What is missing is NO_COLOR. */
static void some_numbers(int count, action what)
{
    next();
    if (at_end()) {
        fail("I expected a number here");
    }
    for (int i = 0; i < count; i++) {
        if (i && !take_sign(',') || is_sign(',') || at_end()) {
            emit1(O_PUSH, NO_COLOR);
        } else {
            whole();
        }
    }
    emit_do(what);
}

static void directory(int what)
{
    next();
    expression_of(TEXT);
    emit1(O_PUSH, what);
    emit_do(do_directory);
}

/* So many whole numbers with commas between them, then a call. */
static void simple(int count, action what)
{
    next();
    while (count-- > 0) {
        whole();
        if (count) {
            need_sign(',');
        }
    }
    emit_do(what);
}

/* The whole TYPE was read when the program was looked through for its SUBs. */
static void type_statement(void)
{
    if (compile_line < 0 || current_routine) {
        fail("TYPE belongs into the main program");
    }
    if (!checking) {
        skipping = 1;
    }
    next();
    if (token.kind != T_NAME || !token.bare) {
        fail("I expected a name for the TYPE here");
    }
    next();
}

/* --- one statement --- */

void statement(void)
{
    int key = token.key;
    if (token.kind == T_NAME) {
        assignment();
        return;
    }
    if (token.kind != T_KEY) {
        fail("I expected a statement here");
    }
    if (block_statement(key)) {
        return;
    }
    switch (key) {
    case K_LET:      next(); assignment(); break;
    case K_CALL:     next(); call(); break;
    case K_CONST:    constant(); break;
    case K_DIM:
    case K_REDIM:
    case K_STATIC:   dimension(key); break;
    case K_DEFDBL:
    case K_DEFINT:
    case K_DEFLNG:
    case K_DEFSNG:
    case K_DEFSTR:   define_types(); break;
    case K_CLEAR:    clear(); break;
    case K_WIDTH:    width(); break;
    case K_RESUME:   resume(); break;
    case K_ERROR:    simple(1, do_error); break;
    case K_SHARED:   shared(); break;
    case K_PRINT:    print_statement(); break;
    case K_INPUT:    input_statement(0); break;
    case K_LINE:     line(); break;
    case K_READ:     read_statement(); break;
    case K_DATA:     data_statement(); break;
    case K_DECLARE:  declare_statement(); break;
    case K_COMMON:   common(); break;
    case K_OPTION:   option(); break;
    case K_GET:      get_statement(); break;
    case K_PUT:      put_statement(); break;
    case K_VIEW:     view(); break;
    case K_WINDOW:   window(); break;
    case K_PALETTE:  palette(); break;
    case K_TYPE:     type_statement(); break;
    case K_MKDIR:    directory('M'); break;
    case K_CHDIR:    directory('C'); break;
    case K_RMDIR:    directory('R'); break;
    case K_ENVIRON:  next(); expression_of(TEXT); emit_do(do_environ); break;
    case K_WRITE:    write_statement(); break;
    case K_LSET:     justify(0); break;
    case K_RSET:     justify(1); break;
    case K_RESET:    simple(0, do_close_all); break;
    case K_NAME:
        next();
        expression_of(TEXT);
        need_key(K_AS, "AS");
        expression_of(TEXT);
        emit_do(do_name);
        break;
    case K_SHELL:
        next();
        if (at_end()) {
            emit1(O_PUSHTEXT, 0);
        } else {
            expression_of(TEXT);
        }
        emit_do(do_shell);
        break;
    case K_DRAW:     next(); expression_of(TEXT); emit_do(do_draw); break;
    case K_PLAY:
        if (event_switch()) {
            break;
        }
        next();
        expression_of(TEXT);
        emit_do(do_play);
        break;
    case K_CHAIN:                      /* CHAIN "NEXT", 100 */
        next();
        expression_of(TEXT);
        if (take_sign(',')) {
            whole();
        } else {
            emit1(O_PUSH, 0);
        }
        emit_do(do_chain);
        break;
    case K_OPEN:     open(); break;
    case K_CLOSE:    close(); break;
    case K_CIRCLE:   circle(); break;
    case K_PAINT:    paint(); break;
    case K_SWAP:     swap(); break;
    case K_ON:       on(); break;
    case K_LOCATE:   some_numbers(5, do_locate); break;
    case K_POKE:
    case K_OUT:
        if (warn_line < 0) {
            warn_line = compile_line;
        }
        simple(2, key == K_POKE ? do_poke : do_out);
        break;
    case K_SOUND:                      /* hertz, milliseconds, and perhaps a side and an envelope */
        next();
        whole();
        need_sign(',');
        whole();
        for (int i = 0; i < 2; i++) {
            if (take_sign(',') && !is_sign(',') && !at_end()) {
                whole();
            } else {
                emit1(O_PUSH, 0);
            }
        }
        emit_do(do_sound);
        break;
    case K_SCREEN:   simple(1, do_screen); break;
    case K_CLS:      simple(0, do_cls); break;
    case K_FLIP:     simple(0, do_flip); break;
    case K_BEEP:     simple(0, do_beep); break;
    case K_TRON:     simple(0, do_tron); break;
    case K_TROFF:    simple(0, do_troff); break;
    case K_COLOR:
        some_numbers(3, do_color);     /* the third, the border of old screens, is only read */
        break;
    case K_PSET:
        next();
        point(0);
        color();
        emit_do(do_pset);
        break;
    case K_KILL:
        next();
        expression_of(TEXT);
        emit_do(do_kill);
        break;
    case K_SLEEP:
        next();
        if (at_end()) {
            emit_do(do_wait_key);
        } else {
            expression_of(REAL);
            emit_do(do_sleep);
        }
        break;
    case K_RANDOMIZE:
        next();
        if (at_end()) {
            emit_do(do_randomize_any);
        } else {
            expression_of(REAL);
            emit_do(do_randomize);
        }
        break;
    case K_GOTO:
        next();
        emit_op(O_JUMPBACK);
        label_use(L_JUMP);
        break;
    case K_GOSUB:
        next();
        emit_op(O_GOSUB);
        label_use(L_JUMP);
        break;
    case K_RETURN:
        next();
        emit_op(O_RETURN);
        if (at_end()) {
            emit(0);
        } else {                       /* RETURN 100: forgets where the GOSUB was */
            no_fold();
            label_use(L_JUMP);
        }
        break;
    case K_RESTORE:
        next();
        emit_op(O_PUSH);
        no_fold();
        if (at_end()) {
            emit(0);
        } else {
            label_use(L_DATA);
        }
        emit_do(do_restore);
        break;
    case K_STOP:
        next();
        emit_op(O_STOP);
        break;
    case K_SYSTEM:
        next();
        emit_op(O_LEAVEBASIC);
        break;
    case K_LIST: case K_NEW: case K_LOAD: case K_SAVE: case K_DELETE: case K_RENUM: case K_RUN: case K_CONT:
    case K_EDIT: case K_FILES:
        failf("%s works only at the prompt, alone on its line", token.name);
    default:
        failf("A statement cannot begin with %s", token.name);
    }
}

/* Where a debugger stops. The parts of an IF and a SELECT say themselves where they begin, because the way to them does
   not lead over the end of the part before. A SUB in the middle of the main program is no stop, nor are DATA. */
void step_mark(void)
{
    if (stepping) {
        emit1(O_HERE, WHERE_COLUMNS * compile_line + (token.start - source_line));
    }
}

static int has_own_mark(int key)
{
    return key == K_ELSE || key == K_ELSEIF || key == K_CASE || key == K_ENDIF || key == K_SUB || key == K_FUNCTION
        || key == K_DATA || key == K_DECLARE || key == K_TYPE || key == K_COMMON || key == K_OPTION;
}

void statements(void)
{
    for (;;) {
        while (take_sign(':')) {
        }
        if (token.kind == T_END || is_key(K_ELSE) && inside_if()) {
            return;
        }
        expression_begin();
        mark();
        if (stepping && !(token.kind == T_KEY && has_own_mark(token.key))) {
            step_mark();
        }
        if (eventing && compile_line >= 0 && !(token.kind == T_KEY && has_own_mark(token.key))) {
            emit_op(O_EVENT);
        }
        statement();
        mark();
        if (!at_end()) {
            fail("I do not understand the rest of this statement");
        }
    }
}
