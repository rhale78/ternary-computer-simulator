/* compile.c - translates a whole program, or one line from the prompt. */
#include "basic.h"

int compile_line;
int tracing;
int stepping;
int checking;
int direct_routine;
int skipping;
int mapped;
int eventing;
int warn_line;

/* "name:" at the start of a line */
static void line_label(void)
{
    if (token.kind == T_NAME && *source == ':' && !find_routine(token.name)) {
        label_here(token.name);
        next();
        next();
    }
}

static void compile_all(void)
{
    names_clear();
    labels_clear();
    blocks_begin();
    data_clear();
    current_routine = 0;
    compiled = 0;
    marks_begin(0);
    for (int i = 0; i < line_count && !marking; i++) {
        marks_begin(stristr(lines[i].text, "RESUME") != NULL);
    }
    warn_line = -1;
    skipping = 0;
    lowest = 0;
    commons_clear();
    here = 1;                          /* place 0 stands for "no jump" in the chains */
    no_fold();
    mark();
    default_types_clear();
    find_routines();
    default_types_clear();             /* they begin to count again where they stand */
    for (int i = 0; i < line_count; i++) {
        poll();
        compile_line = i;
        lines[i].code = here;
        lines[i].data = data_count;
        token_begin(lines[i].text);
        if (skipping) {
            skipping = !is_key(K_END);
            continue;
        }
        line_label();
        if (tracing) {
            emit1(O_TRACE, i);
        }
        statements();
        no_fold();
        if (mapped == MAP_LATE || eventing == MAP_LATE) {
            return;
        }
    }
    blocks_end();
    emit_op(O_END);
    program_end = here;
    labels_resolve();
    compiled = 1;
}

void compile_program(void)
{
    mapped = 0;
    eventing = 0;
    compile_all();
    while (mapped == MAP_LATE || eventing == MAP_LATE) {
        if (mapped == MAP_LATE) {      /* a VIEW or WINDOW stands behind points that take no notice of it */
            mapped = 1;
        } else {                       /* an ON TIMER stands behind statements that do not look for events */
            eventing = 1;
        }
        compile_all();
    }
}

/* DEF FNA(X) = X * X + B: a FUNCTION of one line, whose other names are those of the main program. */
void formula_statement(void)
{
    struct routine *r;
    char *start = token.start;
    int around = 0;
    int i;
    if (current_routine || compile_line < 0) {
        fail(current_routine ? "DEF belongs into the main program" : "DEF works only in a program, not at the prompt");
    }
    next();
    i = find_routine(token.name);
    if (i == 0) {                      /* it is not the first word of its line */
        source = start;
        next();
        routine_line(compile_line);
        source = start;
        next();
        next();
        i = routine_count - 1;
    }
    r = &routines[i];
    if (r->code) {
        failf("%s is there twice", r->name);
    }
    chain(O_JUMP, &around);
    r->code = here;
    current_routine = i;
    frame_cells = 0;
    next();
    if (take_sign('(')) {
        while (!take_sign(')')) {
            char name[NAME_MAX];
            int is_array;
            int type = parameter(name, &is_array, 1);
            new_name(name, type, N_VARIABLE, i)->ref = new_cells(1);
            take_sign(',');
        }
    }
    emit1(O_ENTER, r->params);
    emit(r->params + 1);
    no_fold();
    need_sign('=');
    in_formula = 1;
    mark();
    expression_of(r->type);
    in_formula = 0;
    emit1(r->type == TEXT ? O_PUTTEXT : O_PUT, -r->params);
    mark();
    for (i = 0; i < r->params; i++) {
        if (r->param_type[i] == TEXT) {
            emit1(O_DROPTEXT, -i);
        }
    }
    emit1(O_RESULT, -r->params);
    current_routine = 0;
    land_all(around);
}

static int direct_begin(char *line)
{
    if (!compiled) {
        program_end = 1;
        labels_clear();
        routine_count = 1;
        direct_routine = 0;
    }
    marking = 0;
    here = program_end;
    compile_line = -1;
    current_routine = direct_routine;
    blocks_begin();
    no_fold();
    mapped = points_mapped() || stristr(line, "WINDOW") != NULL || stristr(line, "VIEW") != NULL;
    token_begin(line);
    return here;
}

static void direct_end(void)
{
    emit_op(O_END);
    labels_resolve();
    current_routine = 0;
}

/* A line typed at the prompt is translated behind the program and can use its variables and SUBs. */
int compile_direct(char *line)
{
    int start = direct_begin(line);
    statements();
    blocks_end();
    direct_end();
    return start;
}

struct text *value_taken;

static union cell *do_take(union cell *sp)
{
    text_drop(value_taken);
    value_taken = sp->text;
    return sp - 1;
}

int compile_value(char *text)
{
    int start = direct_begin(text);
    int type;
    expression_begin();
    type = expression();
    if (token.kind != T_END) {
        fail("I do not understand the rest of this");
    }
    if (type != TEXT) {
        emit_do(type == REAL ? do_text_of_real : do_text_of_whole);
    }
    emit_do(do_take);
    direct_end();
    return start;
}

/* Is there a mistake in the form of this line? The routines are those that the caller has put into the table. */
void compile_check(char *line, int routine)
{
    names_clear();
    labels_clear();
    blocks_begin();
    data_clear();
    marks_begin(0);
    default_types_clear();
    compiled = 0;
    here = 1;
    compile_line = 0;
    current_routine = routine;
    frame_cells = 0;
    no_fold();
    token_begin(line);
    if (is_key(K_SUB) || is_key(K_FUNCTION)) {
        routine_line(0);
        take_key(K_STATIC);
        if (token.kind != T_END) {
            fail("I do not understand the rest of this statement");
        }
        return;
    }
    if ((token.kind == T_KEY || token.kind == T_NAME) && strnicmp(source + strspn(source, " \t"), "AS ", 3) == 0) {
        next();                        /* a field in a TYPE, whose name may be a word of BASIC */
        next();
        as_type();
        if (token.kind != T_END) {
            fail("I do not understand the rest of this statement");
        }
        return;
    }
    mapped = 1;                        /* a WINDOW may stand anywhere, and it allows broken numbers */
    line_label();
    statements();
}
