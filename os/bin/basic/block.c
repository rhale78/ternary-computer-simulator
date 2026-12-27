/* block.c - translates the statements that contain others: IF, SELECT CASE, BRANCH, FOR, WHILE, DO, SUB, FUNCTION.
   Open blocks lie on a stack. At the end of a block all jumps to its end are known and get their target. */
#include "basic.h"

enum { B_IF, B_SELECT, B_BRANCH, B_FOR, B_WHILE, B_DO, B_ROUTINE };

#define MOST_BLOCKS 32
struct block {
    int kind;
    int line;
    int start;                         /* loops: where the next turn begins */
    int exits;                         /* chain of jumps to the end */
    int next;                          /* IF and SELECT: chain of jumps to the next part */
    int seen;                          /* ELSE, or a part of BRANCH, has been there */
    int type;
    int ref;                           /* FOR: the variable. SELECT: the value */
    int limit;                         /* FOR: the last value; the step lies in the next cell */
    char name[NAME_MAX];
};
static struct block blocks[MOST_BLOCKS];
static int block_count;
static int ifs_in_line;                /* IF ... THEN ... ELSE on one line, inside each other */

static const char *const beginnings[] = { "IF", "SELECT CASE", "BRANCH", "FOR", "WHILE", "DO", "SUB or FUNCTION" };
static const char *const endings[] = { "END IF", "END SELECT", "END BRANCH", "NEXT", "WEND", "LOOP", "END SUB" };

void blocks_begin(void)
{
    in_formula = 0;
    block_count = 0;
    ifs_in_line = 0;
}

int inside_if(void)
{
    return ifs_in_line > 0;
}

void blocks_end(void)
{
    if (block_count) {
        struct block *b = &blocks[block_count - 1];
        compile_line = b->line;
        token.kind = T_END;
        failf("This %s has no %s", beginnings[b->kind], endings[b->kind]);
    }
}

static struct block *open_block(int kind)
{
    struct block *b = &blocks[block_count];
    if (block_count == MOST_BLOCKS) {
        fail("There are too many blocks inside each other");
    }
    block_count++;
    memset(b, 0, sizeof(struct block));
    b->kind = kind;
    b->line = compile_line;
    return b;
}

static struct block unknown;           /* the block around a line that is looked at alone */

/* The innermost block, which has to be of this kind. */
static struct block *innermost(int kind, const char *word)
{
    struct block *b = &blocks[block_count - 1];
    if (checking && (block_count == 0 || b->kind != kind)) {
        memset(&unknown, 0, sizeof(struct block));
        unknown.kind = kind;
        memset(code, 0, 3 * sizeof(int));                  /* where the parts of a BRANCH would be */
        return &unknown;
    }
    if (block_count == 0) {
        failf("This %s has no %s before it", word, beginnings[kind]);
    }
    if (b->kind != kind) {
        failf("I expected %s before this %s", endings[b->kind], word);
    }
    return b;
}

static void close_block(struct block *b)
{
    land_all(b->exits);
    block_count -= b != &unknown;
}

/* --- IF --- */

/* What follows THEN or ELSE on the same line: statements, or just a line number. Statements behind the number belong to
   the IF, too, so that they are never carried out. */
static void part_of_line(void)
{
    if (token.kind == T_WHOLE) {
        emit_op(O_JUMPBACK);
        label_use(L_JUMP);
        if (!at_end()) {
            fail("I do not understand the rest of this statement");
        }
    }
    statements();
}

static void if_statement(void)
{
    int otherwise = 0;
    int end = 0;
    int open = block_count;
    next();
    condition();
    chain(O_UNLESS, &otherwise);
    if (!is_key(K_GOTO)) {
        need_key(K_THEN, "THEN");
    }
    if (token.kind == T_END) {
        struct block *b;
        if (ifs_in_line) {
            fail("After THEN there must be something to do on this line");
        }
        b = open_block(B_IF);
        b->next = otherwise;
        return;
    }
    ifs_in_line++;
    part_of_line();
    if (take_key(K_ELSE)) {
        chain(O_JUMP, &end);
        land_all(otherwise);
        part_of_line();
        land_all(end);
    } else {
        land_all(otherwise);
    }
    ifs_in_line--;
    if (block_count != open) {
        fail("A block inside a line with IF must end on the same line");
    }
}

/* A stop for the debugger at the word that has begun this part. */
static void part_mark(char *start)
{
    char *kept = token.start;
    token.start = start;
    step_mark();
    token.start = kept;
}

static void else_part(void)
{
    char *start = token.start;
    int with_condition = is_key(K_ELSEIF);
    struct block *b = innermost(B_IF, token.name);
    next();
    if (!with_condition && take_key(K_IF)) {       /* ELSE IF means ELSEIF when a block begins here */
        with_condition = 1;
    }
    if (b->seen) {
        fail("There is an ELSE before this one already");
    }
    chain(O_JUMP, &b->exits);
    land_all(b->next);
    b->next = 0;
    mark();
    if (with_condition) {
        part_mark(start);
        condition();
        chain(O_UNLESS, &b->next);
        need_key(K_THEN, "THEN");
    } else {
        b->seen = 1;
    }
    if (!at_end()) {                   /* ELSE PRINT "x": the first statement may stand on the same line */
        part_of_line();
    }
}

/* --- SELECT CASE --- */

static void select(void)
{
    struct block *b;
    struct name *n;
    int type;
    next();
    need_key(K_CASE, "CASE");
    type = expression();
    b = open_block(B_SELECT);
    b->type = type;
    n = new_name("", type, N_VARIABLE, current_routine);   /* it has a name entry so that a text in it is freed */
    n->ref = new_cells(1);
    b->ref = n->ref;
    emit1(type == TEXT ? O_PUTTEXT : O_PUT, b->ref);
    chain(O_JUMP, &b->next);
}

static void push_choice(struct block *b)
{
    emit1(b->type == TEXT ? O_GETTEXT : O_GET, b->ref);
}

/* CASE 1, 5 TO 9, IS > 20 */
static void case_part(void)
{
    struct block *b = innermost(B_SELECT, "CASE");
    char *start = token.start;
    int hit = 0;
    if (b->seen) {
        fail("CASE ELSE must be the last one");
    }
    next();
    chain(O_JUMP, &b->exits);
    land_all(b->next);
    b->next = 0;
    mark();                            /* RESUME looks at this CASE again and not at the jump before it */
    if (take_key(K_ELSE)) {
        b->seen = 1;
        return;
    }
    part_mark(start);
    do {
        push_choice(b);
        if (take_key(K_IS)) {
            int when = comparison();
            if (when == 0) {
                fail("I expected a comparison such as > here");
            }
            next();
            compare(b->type, expression(), when);
        } else {
            int type = expression();
            if (take_key(K_TO)) {
                int too_small = 0;
                compare(b->type, type, WHEN(-1, 1, 1));
                chain(O_UNLESS, &too_small);
                push_choice(b);
                compare(b->type, expression(), WHEN(1, 1, -1));
                chain(O_WHEN, &hit);
                land_all(too_small);
                continue;
            }
            compare(b->type, type, WHEN(-1, 1, -1));
        }
        chain(O_WHEN, &hit);
    } while (take_sign(','));
    chain(O_JUMP, &b->next);
    land_all(hit);
}

/* --- BRANCH: three ways, by the sign of a number --- */

static void branch_statement(void)
{
    struct block *b;
    next();
    condition();
    b = open_block(B_BRANCH);
    emit_op(O_BRANCH);
    b->start = here;
    emit(0);
    emit(0);
    emit(0);
    no_fold();
}

static void branch_part(int which)
{
    struct block *b = innermost(B_BRANCH, token.name);
    int *target = &code[b->start + which];
    if (*target) {
        failf("%s is there twice", token.name);
    }
    if (b->seen) {
        chain(O_JUMP, &b->exits);
    }
    b->seen = 1;
    *target = (int)&code[here];
    no_fold();
    next();
}

/* --- loops --- */

static void for_statement(void)
{
    struct name *n;
    struct block *b;
    char name[NAME_MAX];
    int type;
    int real;
    next();
    type = token.kind == T_NAME ? variable_name(name) : TEXT;
    if (type == TEXT) {
        fail("I expected the name of a number variable here");
    }
    real = type == REAL;
    next();
    if (!is_sign('=')) {
        fail("I expected = here, as in FOR I = 1 TO 10");
    }
    n = use_name(name, type, N_VARIABLE);
    if (n->kind == N_CONSTANT) {
        failf("%s is a constant and cannot be changed", name);
    }
    if (n->fixed == IS_TRIT) {
        fail("A FOR counts past its end, and a TRIT cannot do that");
    }
    next();
    expression_of(type);
    emit1(O_PUT, n->ref);
    b = open_block(B_FOR);
    strcpy(b->name, name);
    b->type = type;
    b->ref = n->ref;
    b->limit = new_cells(2);
    need_key(K_TO, "TO");
    expression_of(type);
    emit1(O_PUT, b->limit);
    if (take_key(K_STEP)) {
        expression_of(type);
    } else {
        emit1(O_PUSH, 1);
        convert(WHOLE, type);
    }
    emit1(O_PUT, b->limit <= 0 ? b->limit - 1 : b->limit + sizeof(union cell));
    emit_op(real ? O_FORREAL : O_FOR);
    emit(b->ref);
    emit(b->limit);
    emit(b->exits);
    b->exits = here - 1;
    no_fold();
    b->start = here;
}

static void next_statement(void)
{
    next();
    do {
        struct block *b = innermost(B_FOR, "NEXT");
        if (token.kind == T_NAME) {
            char name[NAME_MAX];
            variable_name(name);
            if (strcmp(name, b->name) != 0 && b != &unknown) {
                failf("I expected NEXT %s here", b->name);
            }
            next();
        }
        emit_op(b->type == REAL ? O_NEXTREAL : O_NEXT);
        emit(b->ref);
        emit(b->limit);
        emit((int)&code[b->start]);
        close_block(b);
    } while (take_sign(','));
}

/* WHILE c or UNTIL c: jumps out of the block when it is over. */
static void loop_test(struct block *b)
{
    int until = is_key(K_UNTIL);
    if (!until && !is_key(K_WHILE)) {
        return;
    }
    next();
    condition();
    chain(until ? O_WHEN : O_UNLESS, &b->exits);
}

static void loop_begin(int kind)
{
    struct block *b;
    no_fold();
    b = open_block(kind);
    b->start = here;
    if (kind == B_DO) {
        next();
    }
    loop_test(b);
}

static void loop_end(int kind, const char *word)
{
    struct block *b = innermost(kind, word);
    next();
    if (kind == B_DO) {
        loop_test(b);
    }
    emit1(O_JUMPBACK, (int)&code[b->start]);
    close_block(b);
}

/* --- SUB and FUNCTION --- */

/* The parameters for the fields of a record. For an array the caller owns the elements. */
static void record_cells(int record)
{
    char name[NAME_MAX];
    int kind;
    strcpy(name, token.name);
    next();
    kind = take_sign('(') ? N_ARRAY : N_VARIABLE;
    if (kind == N_ARRAY) {
        need_sign(')');
    }
    need_key(K_AS, "AS");
    next();
    record_made(name, record, 0, kind);
    for (int i = 0; i < record_fields(record); i++) {
        struct name *n = record_field(name, record, i, 0, kind);
        if (n) {
            n->ref = new_cells(1);
            n->borrowed = kind == N_ARRAY;
        }
    }
}

static void routine_begin(void)
{
    struct block *b;
    struct routine *r;
    int i;
    if (block_count || current_routine || compile_line < 0) {
        fail("A SUB or FUNCTION cannot stand inside another block");
    }
    next();
    i = find_routine(token.name);
    if (i == 0) {
        fail("SUB and FUNCTION must be the first word of a line");
    }
    r = &routines[i];
    b = open_block(B_ROUTINE);
    b->next = 0;
    chain(O_JUMP, &b->next);           /* the main program goes around it */
    current_routine = i;
    r->code = here;
    frame_cells = 0;
    /* The values the caller has pushed are the first cells of the frame. */
    next();
    if (take_sign('(')) {
        while (!take_sign(')')) {
            char name[NAME_MAX];
            int is_array;
            int record = token.kind == T_NAME ? record_ahead(source) : 0;
            if (record) {
                record_cells(record);
                take_sign(',');
                continue;
            }
            int type = parameter(name, &is_array, 1);
            struct name *n = new_name(name, type, is_array ? N_ARRAY : N_VARIABLE, i);
            n->ref = new_cells(1);
            n->borrowed = is_array;
            n->fixed = as_fixed;
            take_sign(',');
        }
    }
    if (r->type != NOTHING && take_key(K_AS)) {
        as_type();                     /* routine_line() has made use of it */
    }
    r->lasting = take_key(K_STATIC);
    if (r->type != NOTHING) {
        b->ref = new_name(r->name, r->type, N_VARIABLE, i)->ref = new_cells(1);
    }
    emit1(O_ENTER, r->params);
    b->start = here;
    emit(0);                           /* the size of the frame is known at the end */
    no_fold();
}

static void routine_end(int key)
{
    struct block *b = innermost(B_ROUTINE, key == K_SUB ? "END SUB" : "END FUNCTION");
    struct routine *r = &routines[current_routine];
    if (checking) {
        next();
        return;
    }
    if ((r->type == NOTHING) != (key == K_SUB)) {
        fail(key == K_SUB ? "A FUNCTION ends with END FUNCTION" : "A SUB ends with END SUB");
    }
    next();
    land_all(b->exits);
    b->exits = 0;
    /* Texts and arrays of this call give their memory back. The result stays. */
    for (int i = 0; i < name_count; i++) {
        struct name *n = &names[i];
        if (n->owner != current_routine || n->borrowed || r->type != NOTHING && n->ref == b->ref) {
            continue;
        }
        if (n->kind == N_ARRAY) {
            emit1(O_DROPARRAY, n->ref);
        } else if (n->type == TEXT) {
            emit1(O_DROPTEXT, n->ref);
        }
    }
    if (r->type == NOTHING) {
        emit_op(O_LEAVE);
    } else {
        emit1(O_RESULT, b->ref);
    }
    code[b->start] = frame_cells;
    r->last = compile_line;
    current_routine = 0;
    land_all(b->next);
    close_block(b);
}

/* --- EXIT and END --- */

static void exit_statement(void)
{
    int kind;
    next();
    kind = is_key(K_FOR) ? B_FOR : is_key(K_DO) ? B_DO : is_key(K_WHILE) ? B_WHILE : is_key(K_SELECT) ? B_SELECT
         : is_key(K_SUB) || is_key(K_FUNCTION) ? B_ROUTINE : -1;
    if (kind < 0) {
        fail("I expected FOR, DO, WHILE, SELECT, SUB or FUNCTION here");
    }
    for (int i = block_count - 1; i >= 0; i--) {
        if (blocks[i].kind == kind) {
            next();
            chain(O_JUMP, &blocks[i].exits);
            return;
        }
    }
    if (checking) {
        next();
        return;
    }
    failf("There is no %s around this EXIT", beginnings[kind]);
}

/* ENDIF, or the IF of END IF */
static void end_if(void)
{
    struct block *b = innermost(B_IF, "END IF");
    land_all(b->next);
    close_block(b);
    next();
}

static void end_statement(void)
{
    struct block *b;
    next();
    switch (token.kind == T_KEY ? token.key : 0) {
    case K_IF:
        end_if();
        return;
    case K_SELECT:
        b = innermost(B_SELECT, "END SELECT");
        land_all(b->next);
        break;
    case K_BRANCH:
        b = innermost(B_BRANCH, "END BRANCH");
        for (int i = 0; i < 3; i++) {
            if (code[b->start + i] == 0) {         /* a missing part does nothing */
                code[b->start + i] = (int)&code[here];
            }
        }
        break;
    case K_SUB:
    case K_FUNCTION:
        routine_end(token.key);
        return;
    default:
        emit_op(O_END);
        return;
    }
    close_block(b);
    next();
}

int block_statement(int key)
{
    switch (key) {
    case K_IF:       if_statement(); return 1;
    case K_ELSE:
    case K_ELSEIF:   else_part(); return 1;
    case K_ENDIF:    end_if(); return 1;
    case K_SELECT:   select(); return 1;
    case K_CASE:     case_part(); return 1;
    case K_BRANCH:   branch_statement(); return 1;
    case K_NEGATIVE: branch_part(0); return 1;
    case K_ZERO:     branch_part(1); return 1;
    case K_POSITIVE: branch_part(2); return 1;
    case K_FOR:      for_statement(); return 1;
    case K_NEXT:     next_statement(); return 1;
    case K_WHILE:    loop_begin(B_WHILE); return 1;
    case K_WEND:     loop_end(B_WHILE, "WEND"); return 1;
    case K_DO:       loop_begin(B_DO); return 1;
    case K_LOOP:     loop_end(B_DO, "LOOP"); return 1;
    case K_SUB:
    case K_FUNCTION: routine_begin(); return 1;
    case K_EXIT:     exit_statement(); return 1;
    case K_END:      end_statement(); return 1;
    }
    return 0;
}
