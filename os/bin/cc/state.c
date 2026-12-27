/* state.c - statements. A function body becomes a list of statements, each with its expressions. */
#include "cc.h"

struct state **tail;
int has_assembly;
int jumps;

static int loops;
static int breakable;
static struct state **case_tail;       /* the cases of the innermost switch, or NULL */
static struct state *first_case;
static struct sym *labels;             /* goto labels of the function */

struct state *add_state(int op, int at)
{
    struct state *s = take(sizeof(struct state));
    memset(s, 0, sizeof(struct state));
    nodes++;
    s->op = op;
    s->at = at;
    *tail = s;
    tail = &s->next;
    return s;
}

static int body_off;                   /* #pragma bounds off function counts for this one */

static void parse_statement(void);

/* One statement as a list of its own. */
static struct state *parse_inner(void)
{
    struct state *list = NULL;
    struct state **outer = tail;
    tail = &list;
    parse_statement();
    tail = outer;
    return list;
}

/* After an error in a statement: continue behind the next ; or in front of the closing brace. */
static void skip_statement(void)
{
    int braces = 0;
    unchecked = body_off;
    report_wrong();
    while (tk.kind != T_END) {
        if (tk.kind == '{') {
            braces++;
        } else if (tk.kind == '}') {
            if (braces == 0) {
                return;
            }
            if (--braces == 0) {
                advance();
                return;
            }
        } else if (tk.kind == ';' && braces == 0) {
            advance();
            return;
        }
        advance();
    }
}

static struct state *parse_block(int new_scope)
{
    struct state *list = NULL;
    struct state **outer = tail;
    jmp_buf *outer_recover = recover;
    jmp_buf again;
    int at = tk.at;
    int inside;
    int outer_loops = loops;
    int outer_breakable = breakable;
    int outer_weight = weight;
    struct state **outer_cases = case_tail;
    expect('{', "at the start of a block");
    if (new_scope) {
        open_scope();
    }
    inside = depth;
    tail = &list;
    recover = &again;
    if (setjmp(again)) {
        while (depth > inside) {
            close_scope(previous);
        }
        loops = outer_loops;
        breakable = outer_breakable;
        weight = outer_weight;
        case_tail = outer_cases;
        excuse_unfinished();
        tail = &list;                  /* nothing is compiled any more, only checked */
        skip_statement();
    }
    while (tk.kind != '}') {
        if (tk.kind == T_END) {
            error(at, "this { has no closing }");
            recover = outer_recover;
            longjmp(*recover, 1);
        }
        parse_statement();
        report_wrong();
    }
    recover = outer_recover;
    tail = outer;
    if (new_scope) {
        close_scope(tk.at);
    }
    advance();
    return list;
}

static struct node *parse_test(const char *word)
{
    int at;
    struct node *e;
    char after[24];
    sprintf(after, "after %s", word);
    expect('(', after);
    at = tk.at;
    in_parentheses = NULL;
    e = parse_expression();
    if (e->op == N_ASSIGN && in_parentheses != e) {
        warn(at, "this condition assigns with =; use == to compare, or put a second pair of parentheses around it if the assignment is meant");
    }
    if (tk.kind != ')') {
        char text[40];
        sprintf(text, "after the %s condition", word);
        expect(')', text);
    }
    advance();
    return condition(at, e);
}

static struct state *parse_loop_body(void)
{
    struct state *body;
    loops++;
    breakable++;
    body = parse_inner();
    loops--;
    breakable--;
    return body;
}

/* What is used inside a loop counts three times as much when registers are given out. */
static int enter_loop(void)
{
    int outer = weight;
    if (weight < 729) {
        weight *= 3;
    }
    return outer;
}

static void parse_for(int at)
{
    struct state *s;
    struct state **outer;
    struct state *start = NULL;
    int outer_weight;
    expect('(', "after for");
    open_scope();
    if (!accept(';')) {
        outer = tail;
        tail = &start;
        if (at_type(&tk)) {
            parse_local();
        } else {
            s = add_state(X_EXPRESSION, tk.at);
            s->a = parse_expression();
            expect(';', "after the first part of for");
        }
        tail = outer;
    }
    s = add_state(X_FOR, at);
    s->value = moment;
    s->other = start;
    outer_weight = enter_loop();
    if (tk.kind != ';') {
        int where = tk.at;
        s->a = condition(where, parse_expression());
    }
    expect(';', "after the for condition");
    if (tk.kind != ')') {
        s->b = parse_expression();
    }
    expect(')', "after the for parts");
    s->body = parse_loop_body();
    s->end = at;
    weight = outer_weight;
    close_scope(previous);
}

static void parse_switch(int at)
{
    struct state *s;
    struct state **outer = case_tail;
    struct state *outer_first = first_case;
    struct node *value = parse_test("switch");
    if (IS_FLOAT(value->type)) {
        error(at, "switch needs a whole number, not 'float'");
        value = number(0, &type_int);
    }
    s = add_state(X_SWITCH, at);
    s->a = value;
    case_tail = &s->third;
    first_case = NULL;
    breakable++;
    s->body = parse_inner();
    breakable--;
    case_tail = outer;
    first_case = outer_first;
}

static void parse_case(int at, int is_default)
{
    struct state *s;
    int value = 0;
    advance();
    if (!is_default) {
        value = parse_constant("a case value");
    }
    expect(':', is_default ? "after default" : "after the case value");
    s = add_state(X_CASE, at);
    s->a = is_default ? NULL : number(value, &type_int);
    s->value = value;
    if (case_tail == NULL) {
        error(at, "case outside a switch");
    } else {
        for (struct state *other = first_case; other; other = other->third) {
            if (is_default ? other->a == NULL : other->a && other->value == value) {
                if (is_default) {
                    error(at, "this switch already has a default");
                } else {
                    error(at, "case %d appears twice in this switch", value);
                }
                break;
            }
        }
        *case_tail = s;
        case_tail = &s->third;
        if (first_case == NULL) {
            first_case = s;
        }
    }
    if (tk.kind != '}') {
        parse_statement();
    }
}

/* neg: zero: pos: - which one stands here, or -1? */
static int branch_part(void)
{
    static const char *parts[] = { "neg", "zero", "pos" };
    if (tk.kind == T_NAME) {
        for (int i = 0; i < 3; i++) {
            if (strcmp(((struct name *)tk.value)->text, parts[i]) == 0 && peek()->kind == ':') {
                return i;
            }
        }
    }
    return -1;
}

static void parse_branch(int at)
{
    struct state *s;
    struct state *parts[3];
    char seen[3];
    struct state **outer = tail;
    struct node *value = sign_word(at, parse_test("branch"));
    int before = nodes;
    memset(parts, 0, sizeof(parts));
    memset(seen, 0, sizeof(seen));
    expect('{', "after branch (...)");
    while (tk.kind != '}') {
        int part_at = tk.at;
        int which = branch_part();
        struct state *body = NULL;
        if (which < 0) {
            fail("a branch has the parts neg:, zero: and pos:, found %s", describe());
        }
        if (seen[which]) {
            error(part_at, "the part %s: appears twice", ((struct name *)tk.value)->text);
        }
        seen[which] = 1;
        advance();
        advance();
        open_scope();
        tail = &body;
        while (tk.kind != '}' && tk.kind != T_END && branch_part() < 0) {
            parse_statement();
        }
        tail = outer;
        close_scope(tk.at);
        parts[which] = body;
    }
    advance();
    s = add_state(X_BRANCH, at);
    s->a = value;
    s->value = nodes - before;
    s->body = parts[0];
    s->other = parts[1];
    s->third = parts[2];
}

static void parse_return(int at)
{
    struct type *result = function->type->to;
    struct state *s;
    struct node *e = NULL;
    if (tk.kind != ';') {
        e = parse_expression();
        if (result->kind == Y_VOID) {
            if (e->type->kind != Y_VOID) {
                error(at, "'%s' is void and cannot return a value", function->name->text);
            }
        } else {
            e = convert(at, result, e, "return");
        }
    } else if (result->kind != Y_VOID) {
        warn(at, "return without a value in '%s', which promises '%s'", function->name->text, show(result));
    }
    expect(';', "after return");
    s = add_state(X_RETURN, at);
    s->a = e;
}

static struct sym *label_of(struct name *name, int at)
{
    struct sym *s = name->label;
    if (s == NULL) {
        s = take(sizeof(struct sym));
        memset(s, 0, sizeof(struct sym));
        s->name = name;
        s->kind = S_LABEL;
        s->at = at;
        s->value = ++jumps;
        s->next = labels;
        labels = s;
        name->label = s;
    }
    return s;
}

/* The lines of asm("..."). Strings that follow each other become lines of their own. */
char *parse_asm(void)
{
    struct text_list *first;
    char *text;
    char *end;
    int length = 1;
    advance();
    expect('(', "after asm");
    if (tk.kind != T_STRING) {
        fail("asm needs its lines as text: asm(\"NOP\")");
    }
    first = parse_strings();
    for (struct text_list *s = first; s; s = s->next) {
        length += s->text->length + 1;
    }
    text = take(length);
    end = text;
    for (struct text_list *s = first; s; s = s->next) {
        if (end > text && end[-1] != '\n') {
            *end++ = '\n';
        }
        strcpy(end, s->text->s);
        end += strlen(end);
    }
    *end = 0;
    expect(')', "after the assembly text");
    expect(';', "after asm(...)");
    return text;
}

static void parse_do(int at)
{
    struct state *s;
    struct state *body;
    struct node *test;
    int end;
    int outer_weight = enter_loop();
    body = parse_loop_body();
    end = tk.at;
    if (!AT_NAME(K_WHILE)) {
        fail("'while' expected at the end of the do loop, found %s", describe());
    }
    advance();
    test = parse_test("while");
    weight = outer_weight;
    expect(';', "after do ... while (...)");
    s = add_state(X_DO, at);
    s->value = moment;
    s->a = test;
    s->body = body;
    s->end = end;
}

static void parse_statement(void)
{
    CHECK_STACK();
    int at = tk.at;
    struct state *s;
    struct node *e;
    int keyword;
    if (tk.kind == '{') {
        struct state *body = parse_block(1);
        if (body) {
            s = add_state(X_BLOCK, at);
            s->body = body;
        }
        return;
    }
    if (accept(';')) {
        return;
    }
    if (tk.kind == T_NAME) {
        struct name *name = (struct name *)tk.value;
        keyword = name->keyword;
        switch (keyword) {
        case K_IF:
            advance();
            e = parse_test("if");
            s = add_state(X_IF, at);
            s->a = e;
            s->body = parse_inner();
            if (accept_word(K_ELSE)) {
                s->other = parse_inner();
            }
            return;
        case K_WHILE: {
            int outer_weight = enter_loop();
            advance();
            e = parse_test("while");
            s = add_state(X_LOOP, at);
            s->value = moment;
            s->a = e;
            s->body = parse_loop_body();
            s->end = previous;
            weight = outer_weight;
            return;
        }
        case K_DO:
            advance();
            parse_do(at);
            return;
        case K_FOR:
            advance();
            parse_for(at);
            return;
        case K_SWITCH:
            advance();
            parse_switch(at);
            return;
        case K_BRANCH:
            advance();
            parse_branch(at);
            return;
        case K_CASE:
        case K_DEFAULT:
            parse_case(at, keyword == K_DEFAULT);
            return;
        case K_BREAK:
            advance();
            if (breakable == 0) {
                error(at, "break outside a loop or switch");
            }
            expect(';', "after break");
            add_state(X_BREAK, at);
            return;
        case K_CONTINUE:
            advance();
            if (loops == 0) {
                error(at, "continue outside a loop");
            }
            expect(';', "after continue");
            add_state(X_CONTINUE, at);
            return;
        case K_RETURN:
            advance();
            parse_return(at);
            return;
        case K_GOTO: {
            struct sym *label;
            advance();
            at = tk.at;
            label = label_of(expect_name("a label"), at);
            label->used = 1;
            label->taken |= label->defined;            /* somebody goes back to it */
            expect(';', "after goto");
            add_state(X_GOTO, at)->sym = label;
            return;
        }
        case K_ASM: {
            char *text;
            has_assembly = 1;
            text = parse_asm();
            add_state(X_ASM, at)->text = text;
            return;
        }
        }
        if (keyword == 0 && peek()->kind == ':') {
            struct sym *label = label_of(name, at);
            if (label->defined) {
                error(at, "label '%s' appears twice in this function", name->text);
            }
            label->defined = 1;
            advance();
            advance();
            add_state(X_LABEL, at)->sym = label;
            if (tk.kind != '}') {
                parse_statement();
            }
            return;
        }
        if (at_type(&tk)) {
            parse_local();
            return;
        }
    }
    e = parse_expression();
    expect(';', "after the statement");
    if (!e->effect && e->op != N_COMMA && errors == 0 && e->type->kind != Y_VOID) {
        warn(at, "this statement does nothing with its value");
    }
    add_state(X_EXPRESSION, at)->a = e;
}

/* --- can control fall out at the end? For the warning about a missing return. --- */

static int has_break(struct state *s)
{
    for (; s; s = s->next) {
        if (s->op == X_BREAK) {
            return 1;
        }
        if ((s->op == X_IF || s->op == X_BLOCK || s->op == X_BRANCH) && (has_break(s->body) || has_break(s->other))) {
            return 1;
        }
        if (s->op == X_BRANCH && has_break(s->third)) {
            return 1;
        }
    }
    return 0;
}

static int falls_through(struct state *s)
{
    int reachable = 1;
    for (; s; s = s->next) {
        struct state *item;
        if (s->op == X_LABEL || s->op == X_CASE) {
            reachable = 1;
        }
        if (!reachable) {
            continue;
        }
        switch (s->op) {
        case X_RETURN:
        case X_GOTO:
        case X_BREAK:
        case X_CONTINUE:
            reachable = 0;
            break;
        case X_BLOCK:
            reachable = falls_through(s->body);
            break;
        case X_IF:
            reachable = falls_through(s->body) || falls_through(s->other);
            break;
        case X_BRANCH:
            reachable = falls_through(s->body) || falls_through(s->other) || falls_through(s->third);
            break;
        case X_LOOP:
        case X_FOR:
        case X_DO:
            reachable = s->a && !(s->a->op == N_NUMBER && s->a->value) || has_break(s->body);
            break;
        case X_SWITCH:
            for (item = s->third; item && item->a; item = item->third) {
            }
            reachable = item == NULL || has_break(s->body) || falls_through(s->body);
            break;
        case X_EXPRESSION:
            if (s->a->op == N_CALL && s->a->a->op == N_ADDRESS && s->a->a->sym->name) {
                const char *name = s->a->a->sym->name->text;
                reachable = !(strcmp(name, "exit") == 0 || strcmp(name, "sys_exit") == 0 || strcmp(name, "abort") == 0);
            }
            break;
        }
    }
    return reachable;
}

/* --- functions --- */

void parse_body(struct sym *f, struct member *parameters)
{
    struct state *body;
    int end;
    int i = 0;
    struct sym *older = globals;
    f->defined = 1;
    function = f;
    locals = NULL;
    labels = NULL;
    has_assembly = 0;
    function_calls = 0;
    loops = 0;
    breakable = 0;
    case_tail = NULL;
    first_case = NULL;
    weight = 1;
    body_off = function_off != 0;
    places_off += body_off;
    function_off = 0;
    unchecked = body_off;
    open_scope();
    for (struct member *p = parameters; p; p = p->next) {
        i++;
        if (p->name == NULL) {
            error(p->at, "parameter %d of '%s' needs a name", i, f->name->text);
        } else {
            struct sym *s = declare(p->name, S_LOCAL, p->type, p->at);
            s->parameter = 1;
            s->value = 2 + 2 * i;
            s->next = locals;
            locals = s;
        }
    }
    body = parse_block(0);
    unchecked = 0;
    close_scope(previous);
    end = previous;
    locals = reversed(locals);
    labels = reversed(labels);
    for (struct sym *s = labels; s; s = s->next) {
        if (!s->defined) {
            error(s->at, "goto to '%s', but there is no such label in this function", s->name->text);
        }
        s->name->label = NULL;
    }
    for (struct sym *s = locals; s; s = s->next) {
        if (!s->used && !s->parameter) {
            warn(s->at, "variable '%s' is never used", s->name->text);
        }
    }
    if (f->type->to->kind != Y_VOID && strcmp(f->name->text, "main") != 0 && !has_assembly && falls_through(body)) {
        warn(end, "function '%s' can end without return and a value", f->name->text);
    }
    if (errors == 0) {
        choose_registers(f);
        write_function(f, body, older);
    }
    function = NULL;
}
