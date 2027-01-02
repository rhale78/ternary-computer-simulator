/* parse.c - statements, functions and classes become a tree. */
#include "tct.h"

int trusted;

/* The blocks that are open now. Each one closes with `end`, and may say again what it is: `end if`. */
struct open {
    struct open *around;
    const char *kind;
    int at;
    int closed;                        /* there was an `end`, but for a block further out */
};
int inner;
static int on_own_line;                /* the statement is one of the lines of a block */
static struct open *blocks;

/* A line that begins a block, while it is read. If there is a mistake in it, its block is read all the same. */
static const char *header;
static int header_at;

static int short_if;                   /* the last statement was `if ... then` with its statement behind it */

static const char *const closers[] = {
    "if", "while", "for", "match", "fun", "fn", "class", "role", "new", "prop", "try", "table", "packed", "window", "on", "every",
    "after", "asm", "choice", "defer", "when", "once", "together", "graphics", "every", "at", "test", NULL
};

static int is(const char *a, const char *b)
{
    return strcmp(a, b) == 0;
}

static void open_block(const char *kind, int at)
{
    struct open *o = get(sizeof(struct open));
    o->around = blocks;
    o->kind = kind;
    o->at = at;
    blocks = o;
    header = NULL;
}

static int inside_of(const char *kind)
{
    return blocks && is(blocks->kind, kind);
}

/* An arm of match begins with a sign, a value, a pattern, `is`, `where` or `else`. No statement does. */
static int begins_arm(void)
{
    switch (tk.kind) {
    case K_MINUS: case K_PLUS: case K_INT: case K_REAL: case K_DECIMAL: case K_TEXT: case K_PATTERN: case K_YES: case K_NO:
    case K_MAYBE: case K_NOTHING: case K_IS: case K_WHERE: case K_ELSE:
        return 1;
    }
    return 0;
}

/* Is this the end of the block, or one of the words that divide it? */
static int ends_here(void)
{
    int kind = tk.kind;
    if (kind == K_ENDING || kind == K_END) {
        return 1;
    }
    if (inside_of("if")) {
        return kind == K_ELIF || kind == K_ELSE || kind == K_MAYBE;
    }
    if (inside_of("when")) {
        return kind == K_ELSE || kind == K_MAYBE;
    }
    if (inside_of("try")) {
        return kind == K_CATCH || kind == K_ALWAYS;
    }
    return inside_of("match") && begins_arm();
}

/* An `else` behind a short if would be an arm of the match, and somebody may have meant the other thing. */
static void check_else(void)
{
    if (short_if && inside_of("match") && (tk.kind == K_ELSE || tk.kind == K_MAYBE)) {
        short_if = 0;
        fail("this '%s' could belong to the 'if' above it; give that 'if' a block with 'end'", token_name(tk.kind));
    }
}

static void skip_members(void);
static struct node *arms(struct node *n);

/* Statements up to the end of a block, or of the file. A mistake costs only the line it is in. */
static struct node *statements(void)
{
    struct node *list = NULL;
    struct node **last = &list;
    struct open *mine = blocks;
    struct node *handler = NULL;           /* the last `on error` of this block */
    int watched = blocks == NULL;          /* watches of the program itself end with it */
    jmp_buf here;
    jmp_buf *outer = recover;
    recover = &here;
    for (;;) {
        if (setjmp(here)) {
            const char *kind = header;
            blocks = mine;
            header = NULL;
            skip_line();
            if (kind) {                    /* its lines are looked at, too, and its `end` is not taken for another one */
                open_block(kind, header_at);
                if (is(kind, "class") || is(kind, "role") || is(kind, "packed") || is(kind, "table") || is(kind, "asm")) {
                    skip_members();
                } else if (is(kind, "match")) {
                    arms(node(N_MATCH));
                } else {
                    statements();
                    while (tk.kind != K_ENDING && tk.kind != K_END && !blocks->closed) {
                        skip_line();
                        statements();
                    }
                }
                close_block();
            }
        }
        if (blocks && blocks->closed) {
            break;
        }
        while (tk.kind == K_NEWLINE) {
            next();
        }
        check_else();
        if (ends_here()) {
            if (blocks || tk.kind == K_END) {
                break;
            }
            fail("'end' without an open block");
        }
        short_if = 0;
        on_own_line = 1;
        *last = statement();
        if (testing && blocks == NULL && FILE_OF(tk.at) == 0 && *last && (*last)->kind != N_VAR && (*last)->kind != N_UNPACK && (*last)->kind != N_ON
            && (*last)->kind != N_BLOCK && !((*last)->next && (*last)->next->kind == N_TEST)) {
            *last = NULL;                  /* what the program does; the tests only want to have its names and watches */
        }
        if (*last && (*last)->kind == N_HANDLER) {
            /* Everything behind it is tried. Several that stand together are one: the first that fits takes it. */
            if (handler && last == &handler->a) {
                struct node **arm = &handler->b;
                while (*arm) {
                    arm = &(*arm)->next;
                }
                *arm = (*last)->b;
                *last = NULL;
                continue;
            }
            handler = *last;
            handler->kind = N_TRY;
            handler->op = 2;
            handler->value = blocks == NULL;             /* of the program itself: it is the last word */
            handler->b = (*last)->b;
            last = &handler->a;
            continue;
        }
        if (*last && (*last)->kind == N_ON && !watched) {
            /* The first watch of a block: at the end, whatever way it comes, they are gone. */
            struct node *rest = get(sizeof(struct node));
            watched = 1;
            rest->kind = N_TRY;
            rest->op = 1;
            rest->at = (*last)->at;
            rest->a = *last;
            rest->c = get(sizeof(struct node));
            rest->c->kind = N_LEAVE;
            rest->c->at = rest->at;
            *last = rest;
            last = &rest->a->next;
            continue;
        }
        while (*last) {
            last = (*last)->kind == N_TRY && (*last)->op ? &(*last)->a : &(*last)->next;
        }
    }
    if (testing && blocks == NULL && FILE_OF(tk.at) == 0) {
        *last = node(N_TEST);
        (*last)->op = 2;
    }
    recover = outer;
    return list;
}

static void end_of_line(void)
{
    if (tk.kind == K_LEFT && !tk.glued) {
        fail("the end of the line is needed here, found '('; a call has no blank in front of its bracket");
    }
    if (tk.kind != K_NEWLINE && tk.kind != K_END) {
        fail("the end of the line is needed here, found %s", found());
    }
}

/* `end`, and what may stand behind it. */
void close_block(void)
{
    struct open *o = blocks;
    int at = tk.at;
    const char *said = NULL;
    blocks = o->around;
    if (o->closed) {
        return;
    }
    if (tk.kind == K_END) {
        error(o->at, "this '%s' has no 'end'", o->kind);
        for (o = blocks; o; o = o->around) {
            o->closed = 1;                 /* one message is enough */
        }
        return;
    }
    next();
    if (tk.name && tk.at == at) {
        for (int i = 0; closers[i]; i++) {
            if (is(tk.name->text, closers[i])) {
                said = closers[i];
            }
        }
    }
    if (said && !is(said, o->kind)) {
        error(at, "'end %s' does not close the '%s' of line %d", said, o->kind, LINE_OF(o->at));
        for (struct open *b = blocks; b; b = b->around) {
            if (is(b->kind, said)) {
                /* It closes a block further out; those in between have lost their `end`. */
                for (struct open *c = blocks; c != b->around; c = c->around) {
                    c->closed = 1;
                }
                break;
            }
        }
    }
    if (said) {
        next();
    }
}

/* The lines of a block. The present token is the end of the line that opens it, and afterwards its `end`. */
struct node *block(const char *of, int at)
{
    struct node *list;
    if (tk.kind != K_NEWLINE) {
        fail("the block of '%s' begins on the next line; found %s", of, found());
    }
    open_block(of, at);
    next();
    list = statements();
    return list ? list : node(N_NONE);
}

/* The same with its `end`, for a block without parts. */
static struct node *whole_block(const char *of, int at)
{
    struct node *list = block(of, at);
    close_block();
    end_of_line();
    return list;
}

/* The next part of a block: behind else, maybe, catch, always. */
static struct node *part(const char *of)
{
    struct node *list;
    if (tk.kind != K_NEWLINE) {
        fail("the block of '%s' begins on the next line; found %s", of, found());
    }
    next();
    list = statements();
    return list ? list : node(N_NONE);
}

/* From here on a mistake in this line does not lose the block that it opens. */
static void begins_block(const char *kind)
{
    header = kind;
    header_at = tk.at;
}

/* --- match --- */

/* 0t+?-, 0t*+, 0t{high:3}{low:3}: value and mask, and what the names cover. */
static struct node *trit_pattern(void)
{
    struct node *n = node(N_TRITS);
    struct node **last = &n->a;
    char *p = tk.text;
    char *end = p + tk.length;
    char *q;
    int count = 0;
    if (*p == '*') {
        n->op = 1;
        p++;
    }
    for (q = p; q < end; q++) {
        if (*q == '{') {
            struct node *b = node(N_BIND);
            char *name = q + 1;
            char *stop = name;
            while (isalnum(*stop) || *stop == '_') {
                stop++;
            }
            if (stop == name || *stop != ':' || !isalpha(*name)) {
                fail("inside of { } a pattern has a name and how many trits it covers: {high:3}");
            }
            b->name = name_from(name, stop - name);
            b->high = strtol(stop + 1, &q, 10);
            if (*q != '}' || b->high < 1 || b->high > 18) {
                fail("inside of { } a pattern has a name and how many trits it covers: {high:3}");
            }
            count += b->high;
            b->value = -count;             /* where it ends; the length of the whole is not known yet */
            *last = b;
            last = &b->next;
        } else {
            count++;
        }
    }
    if (count == 0 || count > 18) {
        fail("a pattern has 1 to 18 trits, and this one has %d", count);
    }
    for (struct node *b = n->a; b; b = b->next) {
        b->value += count;
    }
    /* Trits above the pattern must be 0, unless it begins with *: then nobody looks at them. */
    for (int i = n->op ? 18 : count; i < 18; i++) {
        n->high = 3 * n->high + 1;
    }
    for (q = p; q < end; q++) {
        int one = *q == '+' || *q == '1' ? 1 : *q == '-' || *q == 'T' ? -1 : 0;
        if (*q == '{') {
            int covers = strtol(strchr(q, ':') + 1, &q, 10);
            while (covers-- > 0) {
                n->high *= 3;
                n->value *= 3;
            }
        } else {
            n->high = 3 * n->high + (*q != '?');
            n->value = 3 * n->value + one;
        }
    }
    next();
    return n;
}

static struct node *pattern(void)
{
    struct node *n;
    int sign = 1;
    if (tk.kind == K_ELSE) {
        n = node(N_ELSE);
        next();
        return n;
    }
    if (tk.kind == K_PATTERN) {
        return trit_pattern();
    }
    if (tk.kind == K_IS) {
        n = node(N_IS);
        next();
        if (tk.kind != K_NAME) {
            fail("a class is needed behind 'is', found %s", found());
        }
        n->name = tk.name;
        next();
        if (tk.kind == K_LEFT && tk.glued) {
            struct node **last = &n->a;
            next();
            do {
                if (tk.kind != K_NAME) {
                    fail("a name is needed for the field, or _, found %s", found());
                }
                *last = node(N_NAME);
                (*last)->name = tk.name;
                last = &(*last)->next;
                next();
            } while (took(K_COMMA));
            need(K_RIGHT, "behind the names");
            return n;
        }
        /* `is Circle c` gives it a name; in `is Circle draw(x)` or `is Circle n += 1` a statement begins. */
        if (tk.kind == K_NAME && !tk.tight && (isalpha(following()) || following() == '_' || strchr("\r\n#(", following()))) {
            n->b = node(N_NAME);
            n->b->name = tk.name;
            next();
        }
        return n;
    }
    if (tk.kind == K_MINUS || tk.kind == K_PLUS) {
        n = node(N_SIGN);
        n->value = tk.kind == K_PLUS ? 1 : -1;
        if (!tk.tight || following() < '0' || following() > '9') {
            next_or_line();
            return n;
        }
        sign = n->value;
        next();
    }
    if (!begins_arm()) {
        if (tk.kind == K_NAME) {
            fail("a name cannot be an arm of match, because statements begin with names; write where x = %n", tk.name);
        }
        fail("an arm of match begins with -, 0, +, a value, a range, a pattern, 'is', 'where' or 'else'; found %s", found());
    }
    n = operand();
    if (sign < 0) {
        negate(n);
    }
    if (tk.kind == K_RANGE) {
        struct node *range = node(N_RANGE);
        next();
        range->a = n;
        sign = took(K_MINUS) ? -1 : 1;
        if (tk.kind == K_NAME) {
            range->b = node(N_NAME);
            range->b->name = tk.name;
            next();
        } else {
            range->b = operand();
        }
        if (sign < 0) {
            negate(range->b);
        }
        return range;
    }
    return n;
}

/* What stands behind the pattern: a statement on this line, or lines up to the next arm. */
static struct node *arm_body(struct node *arm)
{
    struct node *body;
    took(K_THEN);                          /* not needed, but it reads well behind a condition */
    if (tk.kind != K_NEWLINE) {
        return statement();
    }
    next();
    body = statements();
    if (body == NULL) {
        error(arm->at, "this arm has nothing to do; values that share an arm stand on one line, as in 1, 2, 3, and 'pass' does nothing");
        body = node(N_NONE);
    }
    return body;
}

static struct node *one_arm(int as_value)
{
    struct node *arm = node(N_ARM);
    struct node **end = &arm->a;
    if (tk.kind != K_WHERE) {
        do {
            *end = pattern();
            end = &(*end)->next;
        } while (took(K_COMMA));
    }
    if (took(K_WHERE)) {
        arm->c = expression();
    }
    if (!as_value) {
        arm->b = arm_body(arm);
        return arm;
    }
    took(K_THEN);
    if (tk.kind == K_NEWLINE) {
        fail("this arm needs its value on the same line");
    }
    arm->b = expression();
    end_of_line();
    return arm;
}

/* All arms, up to the `end` of the match. */
static struct node *arms(struct node *n)
{
    struct node **last = &n->b;
    struct open *mine = blocks;
    jmp_buf here;
    jmp_buf *outer = recover;
    recover = &here;
    for (;;) {
        if (setjmp(here)) {
            blocks = mine;
            header = NULL;
            skip_line();
            if (!n->op) {
                statements();              /* the lines of an arm whose pattern was wrong */
            }
        }
        if (blocks->closed) {
            break;
        }
        while (tk.kind == K_NEWLINE) {
            next();
        }
        check_else();
        if (tk.kind == K_ENDING || tk.kind == K_END) {
            break;
        }
        short_if = 0;
        *last = one_arm(n->op);
        last = &(*last)->next;
    }
    recover = outer;
    return n;
}

struct node *match_arms(int as_value)
{
    struct node *n = node(N_MATCH);
    int kept;
    n->op = as_value;
    if (!as_value) {
        begins_block("match");
    }
    next();
    kept = no_brackets();
    n->a = expression();
    if (tk.kind != K_NEWLINE) {
        fail("the arms of 'match' begin on the next line; found %s", found());
    }
    open_block("match", n->at);
    next();
    arms(n);
    brackets(kept);
    close_block();
    return n;
}

/* --- statements --- */

/* let x: int = 5, and var and live; also as members of classes. */
static struct name *function_now;      /* the function that is read */

/* A value that is worked out later: a function without arguments. */
struct node *later(struct node *value, struct node *type, int which)
{
    struct node *n = get(sizeof(struct node));
    n->kind = N_FN;
    n->at = value->at;
    n->high = which;
    n->c = type;
    n->b = get(sizeof(struct node));
    n->b->kind = N_RETURN;
    n->b->at = value->at;
    n->b->a = value;
    return n;
}

static struct node *variable(int member)
{
    struct node *n = node(N_VAR);
    int kind = tk.kind;
    n->op = kind;
    next();
    if (tk.kind == K_LEFT && kind != K_LIVE && !member) {
        struct node **last = &n->e;
        n->kind = N_UNPACK;
        next();
        do {
            if (tk.kind != K_NAME) {
                fail("a name is needed between ( and ), found %s", found());
            }
            *last = node(N_NAME);
            (*last)->name = tk.name;
            last = &(*last)->next;
            next();
        } while (took(K_COMMA));
        need(K_RIGHT, "behind the names");
    } else {
        if (tk.kind != K_NAME) {
            if (tk.kind >= K_LET && tk.kind <= K_WHERE) {
                fail("'%s' is a word of the language and cannot be a name", token_name(tk.kind));
            }
            fail("a name is needed behind '%s', found %s", token_name(kind), found());
        }
        n->name = tk.name;
        if (function_now && n->name->inner_at == 0) {
            n->name->inner_at = tk.at;
            n->name->inner_fun = function_now;
        }
        next();
        if (took(K_COLON)) {
            n->b = type_expression();
        }
    }
    if (took(K_SET)) {
        n->a = expression();
    } else if (!member || kind == K_LIVE) {
        fail("'=' and a value are needed here, found %s", found());
    } else if (n->b == NULL) {
        fail("this field needs a type or a value: var x: int, or var x = 0");
    }
    end_of_line();
    if (kind == K_LIVE) {
        n->op = K_LET;
        n->value = 1;
        if (member) {                      /* for an object it is a property */
            n->kind = N_PROP;
            n->c = n->b;
            n->b = node(N_RETURN);
            n->b->at = n->at;
            n->b->op = 1;
            n->b->a = n->a;
            n->a = NULL;
        } else {
            n->a = later(n->a, n->b, FN_LIVE);
            n->b = NULL;
        }
    }
    return n;
}

/* --- watches --- */

static struct node *reaction(struct node *body, struct node *before)
{
    struct node *n = get(sizeof(struct node));
    n->kind = N_FN;
    n->at = body->at;
    n->op = 1;
    n->high = FN_REACTION;
    n->b = body;
    n->a = before;
    return n;
}

static struct node *new_name(struct name *name)
{
    struct node *n = node(N_NAME);
    n->name = name;
    return n;
}

/* on change(a, b) from old as name, when condition, once condition; then `do` and a statement, or a block. */
/* The text of the first line, for messages. */
static char *first_line_of(char *from)
{
    char *text = copy_text(from, tk.text - from);
    for (char *p = text + (tk.text - from); p > text && p[-1] <= ' '; p--) {
        p[-1] = 0;
    }
    return text;
}

/* every 2 s, behind what is watched */
static void how_often(struct node *n)
{
    if (word("every")) {
        struct node *time;
        next();
        time = with_unit(expression());
        if (time->kind != N_INT || time->value < 1) {
            fail("'every' needs a plain number here: every 2 s");
        }
        n->high = time->value;
    }
}

/* The end of the first line: interruptible, as name */
static void watch_name(struct node *n)
{
    if (tk.kind == K_NAME && is(tk.name->text, "interruptible")) {
        next();
        n->effect = 1;                     /* a watch has no other use for it */
    }
    if (tk.kind == K_NAME && is(tk.name->text, "as")) {
        next();
        if (tk.kind != K_NAME) {
            fail("a name is needed for the watch, found %s", found());
        }
        n->name = tk.name;
        next();
    }
}

static struct node *event_name(void)
{
    struct node *e = node(N_PARAM);
    if (tk.kind != K_NAME) {
        fail("a name is needed for the event, found %s", found());
    }
    e->name = tk.name;
    next();
    return e;
}

/* An argument of its own for each function that gets it. */
/* --- small pieces of trees that the source does not have --- */

struct node *node_at(int kind, int at)
{
    struct node *n = get(sizeof(struct node));
    n->kind = kind;
    n->at = at;
    return n;
}

struct node *member_of(struct node *a, struct name *name, int at)
{
    struct node *n = node_at(N_MEMBER, at);
    n->a = a;
    n->name = name;
    return n;
}

static struct node *call_of(struct node *what, struct node *arguments)
{
    struct node *n = node_at(N_CALL, what->at);
    n->a = what;
    n->b = arguments;
    return n;
}

struct node *copy_of(struct node *n)
{
    struct node *copy = get(sizeof(struct node));
    *copy = *n;
    return copy;
}

/* where condition, the name of the watch, and the reactions */
static void event_rest(struct node *n, struct node *event, const char *kind)
{
    if (tk.kind == K_WHERE && event) {
        next();
        n->a = later(expression(), NULL, FN_TEST);
        n->a->a = copy_of(event);
        n->a->b->text = "'where'";
    } else if (n->op == W_WHEN) {
        fail("'when data' needs a condition: %s where ...", n->text);
    }
    watch_name(n);
    inner++;
    if (took(K_DO) && tk.kind != K_NEWLINE) {
        struct node *body = statement();
        n->b = reaction(body ? body : node(N_NONE), event);
    } else {
        n->b = reaction(block(kind, n->at), event);
        if (n->op == W_WHEN && tk.kind == K_ELSE) {
            next();
            n->d = reaction(part("else"), copy_of(event));
        }
        close_block();
        end_of_line();
    }
    inner--;
}

static int handlers;                   /* reactions of `on error` around the present statement */

/* on error(e) where condition: statements() puts everything behind it into its a. The reactions stand in b, one or more. */
static struct node *error_statement(struct node *n)
{
    struct node *event = NULL;
    struct node *arm = node(N_ARM);
    next();
    if (took(K_LEFT)) {
        event = event_name();
        need(K_RIGHT, "behind the name of the event");
    }
    arm->at = n->at;
    arm->e = event;
    n->kind = N_HANDLER;
    n->b = arm;
    if (took(K_WHERE)) {
        arm->a = expression();
    }
    handlers++;
    if (took(K_DO) && tk.kind != K_NEWLINE) {
        arm->b = statement();
    } else {
        arm->b = block("on", n->at);
        close_block();
        end_of_line();
    }
    handlers--;
    return n;
}

/* on data(o) as Type named x, y where condition */
static struct node *data_statement(struct node *n, const char *kind, char *from)
{
    struct node *event;
    struct node **last;
    next();
    need(K_LEFT, "behind 'data'");
    event = event_name();
    need(K_RIGHT, "behind the name of the event");
    if (tk.kind != K_NAME || !is(tk.name->text, "as")) {
        fail("'as' and a type stand behind 'on data(%n)', found %s", event->name, found());
    }
    next();
    n->e = type_expression();
    if (word("named")) {
        next();
        last = &n->e->next;
        do {
            if (tk.kind != K_NAME) {
                fail("a name of a variable is needed, found %s", found());
            }
            *last = new_name(tk.name);
            last = &(*last)->next;
            next();
        } while (took(K_COMMA));
    }
    n->text = first_line_of(from);
    event_rest(n, event, kind);
    return n;
}

struct wanted;
static struct wanted *want_module(const char *name, int at);
static struct node *reaction(struct node *body, struct node *event);
static int in_window;                  /* the members of a `window` are read */


/* on exit, on idle, on key(k), on input(x) from ..., on output(t) to ..., on interrupt(...) */
static struct node *event_statement(struct node *n, char *from)
{
    static const char *const names[] = { "exit", "key", "input", "output", "idle", "interrupt" };
    struct node *event = NULL;
    int which = 0;
    while (which < 6 && !is(tk.name->text, names[which])) {
        which++;
    }
    if (which == 6) {
        fail("behind 'on' stands change, read, write, access, created, erased, added, removed, ref change, data, error, key, input, output, interrupt, idle or exit; found %s", found());
    }
    n->op = W_EXIT + which;
    next();
    if (n->op == W_KEY || n->op == W_INPUT || n->op == W_OUTPUT) {
        need(K_LEFT, "behind the kind of event");
        event = event_name();
        need(K_RIGHT, "behind the name of the event");
    }
    if (n->op == W_INPUT || n->op == W_OUTPUT) {
        const char *word = n->op == W_INPUT ? "from" : "to";
        struct node **last;
        struct node *all = node(N_TUPLE);
        if (tk.kind != K_NAME || !is(tk.name->text, word)) {
            fail("'%s' and a device are needed here, found %s", word, found());
        }
        next();
        n->e = devices(n->op == W_OUTPUT);
        last = &all->a;
        for (struct node *d = n->e; ; d = d->next) {
            *last = d && d->a ? d->a : node(N_INT);
            last = &(*last)->next;
            if (d == NULL) {
                break;
            }
        }
        n->c = later(all, NULL, FN_TIME);
        n->c->at = n->at;
        how_often(n);
    }
    if (n->op == W_BREAK) {
        need(K_LEFT, "behind 'interrupt'");
        if (took(K_BREAK)) {
            need(K_RIGHT, "behind 'break'");
        } else if (tk.kind == K_NAME && is(tk.name->text, "pin")) {
            struct node *value = operand();
            if (value->kind == N_CALL && value->b && !value->b->next) {            /* pin(3) is pin[3] here */
                value->kind = N_INDEX;
                value->b = value->b->kind == N_NAMED ? value->b->a : value->b;
            }
            need(K_RIGHT, "behind the pin");
            n->op = W_CHANGE;
            n->a = later(value, NULL, FN_TEST);
        } else if (tk.kind == K_NAME && is(tk.name->text, "timer")) {
            struct node *time;
            next();
            need(K_RIGHT, "behind 'timer'");
            time = node(N_INT);
            time->value = 10;
            n->op = W_TICKS;
            if (word("times")) {
                struct node *product = node(N_BINARY);
                next();
                product->op = K_STAR;
                product->b = time;
                product->a = expression();
                time = product;
            }
            n->a = later(time, NULL, FN_TIME);
        } else if (tk.kind == K_NAME && is(tk.name->text, "serial")) {
            fail("what comes over the serial line is heard with 'on input(x) from serial'; there is break, pin(n) and timer");
        } else {
            fail("there is no interrupt %s; there is break, pin(n) and timer", found());
        }
    }
    n->text = first_line_of(from);
    event_rest(n, event, "on");
    return n;
}

static const struct { char *name; int kinds; } kind_words[] = {
    { "read", KIND_READ }, { "write", KIND_WRITE }, { "access", KIND_READ + KIND_WRITE }, { "created", KIND_CREATED },
    { "erased", KIND_ERASED }, { "ref", KIND_REF }, { "added", KIND_ADDED }, { "removed", KIND_REMOVED }, { NULL, 0 }
};

static int kind_word(void)
{
    int c = following();
    for (int i = 0; tk.name && kind_words[i].name; i++) {
        if (is(tk.name->text, kind_words[i].name) && (c == '(' || c == ',' || c == 'c' && kind_words[i].kinds == KIND_REF)) {
            return kind_words[i].kinds;
        }
    }
    return 0;
}

/* Is it the name of a type? Those of classes begin with a capital letter. */
static int names_type(void)
{
    return tk.kind == K_NAME && (tk.name->text[0] >= 'A' && tk.name->text[0] <= 'Z' || is(tk.name->text, "int") || is(tk.name->text, "text"));
}

/* on read, write(x) where ..., on created(o) as Type where ... */
static struct node *kind_statement(struct node *n, const char *kind, char *from)
{
    struct node *event = node(N_PARAM);
    struct node *value;
    int kinds = n->op == W_ONCE ? KIND_ONCE : 0;
    event->name = name_of("event");
    do {
        int one = kind_word();
        if (one == 0) {
            fail("a kind of event is needed here: read, write, access, created, erased, ref change, added or removed; found %s", found());
        }
        if (!HAS(kinds, one)) {
            kinds |= one;
        }
        next();
        if (one == KIND_REF) {
            if (tk.kind != K_NAME || !is(tk.name->text, "change")) {
                fail("'ref change' is meant here; found %s", found());
            }
            next();
        }
    } while (took(K_COMMA));
    if (tk.kind != K_LEFT) {
        fail("'(' is needed behind the kind of event, found %s", found());
    }
    deeper(1);
    next();
    value = expression();
    if (tk.kind != K_RIGHT) {
        need(K_RIGHT, "behind the value");
    }
    deeper(-1);
    next();
    KINDS(n) = kinds;
    if (value->kind == N_NAME && tk.kind == K_NAME && is(tk.name->text, "as")) {
        next();
        if (names_type()) {
            event->name = value->name;
            n->e = type_expression();
            n->op = HAS(kinds, KIND_ONCE) ? W_ONCE : W_CHANGE;

            KINDS(n) = HAS(kinds, KIND_ONCE) ? kinds - KIND_ONCE : kinds;
            n->text = first_line_of(from);
            event_rest(n, event, kind);
            return n;
        }
        if (tk.kind != K_NAME) {
            fail("a name is needed for the watch, or a type; found %s", found());
        }
        n->name = tk.name;
        next();
    }
    n->op = kinds % 9 != 0 ? W_ACCESS : W_STATE;
    if (n->op == W_ACCESS ? kinds % 2187 > 4 : kinds % 243 != 0 && kinds % 2187 >= 243) {
        error(n->at, "these kinds of events need a line each: read, write, access / created, erased, ref change / added, removed");
    }
    n->text = first_line_of(from);
    n->a = later(value, NULL, FN_TEST);
    if (took(K_WHERE)) {
        n->c = later(expression(), NULL, FN_TEST);
        n->c->a = copy_of(event);
        n->c->b->text = "'where'";
    }
    if (n->name == NULL) {
        watch_name(n);
    }
    inner++;
    if (took(K_DO) && tk.kind != K_NEWLINE) {
        struct node *body = statement();
        n->b = reaction(body ? body : node(N_NONE), event);
    } else {
        n->b = reaction(block(kind, n->at), event);
        close_block();
        end_of_line();
    }
    inner--;
    return n;
}

/* every frame do ...: `frame` is a name like others when anything else follows, also a unit. */
static int every_frame(void)
{
    int c = following();
    return tk.kind == K_NAME && is(tk.name->text, "frame") && (c == 0 || c == '\n' || c == '\r' || c == '#' || c == 'd' || c == 'a' || c == 'i');
}

static struct node *watch_statement(int own_line)
{
    struct node *n = node(N_ON);
    struct node *value;
    struct node *before = NULL;            /* the argument of the reaction, */
    struct node *parts = NULL;             /* and the names that it is taken apart into */
    struct node *only = NULL;              /* where */
    struct node **last;
    char *from = tk.text;
    const char *kind = tk.name->text;
    if (!own_line) {
        fail("a watch ends with its block, so this one would be gone at once; it needs a line of its own");
    }
    n->op = is(kind, "when") ? W_WHEN : is(kind, "once") ? W_ONCE : is(kind, "every") ? W_EVERY : is(kind, "after") ? W_AFTER
        : is(kind, "at") ? W_AT : W_CHANGE;
    if (!line_has(K_DO, 1)) {
        begins_block(kind);
    }
    next();
    if (word("data") || tk.kind == K_NAME && is(tk.name->text, "data") && following() == '(') {
        return data_statement(n, kind, from);
    }
    if ((n->op == W_CHANGE || n->op == W_ONCE) && kind_word()) {
        return kind_statement(n, kind, from);
    }
    if (n->op == W_CHANGE && tk.kind == K_NAME && is(tk.name->text, "error")) {
        return error_statement(n);
    }
    if (n->op == W_CHANGE && (tk.kind == K_SELF || tk.kind == K_NAME && (following() == '.' || in_window && window_event(tk.name->text)))) {
        struct node *event = NULL;
        struct node *place;
        if (tk.kind == K_NAME && following() != '.') {
            place = member_of(node_at(N_SELF, tk.at), tk.name, tk.at);
            next();
            if (tk.kind == K_LEFT) {
                next();
                place->e = event_name();
                need(K_RIGHT, "behind the name of the event");
            }
        } else {
            place = operand();
        }
        n->op = W_INPUT;
        n->e = control_event(n, place, &event);
        place = node_at(N_TUPLE, n->at);
        place->a = n->e->a;
        place->a->next = node_at(N_INT, n->at);
        n->c = later(place, NULL, FN_TIME);
        n->text = first_line_of(from);
        event_rest(n, event, "on");
        return n;
    }
    if (n->op == W_CHANGE && tk.kind == K_NAME && !is(tk.name->text, "change")) {
        return event_statement(n, from);
    }
    if (n->op == W_CHANGE) {
        if (tk.kind != K_NAME || !is(tk.name->text, "change")) {
            fail("behind 'on' stands change, read, write, access, created, erased, added, removed, ref change, data, error, key, input, output, interrupt, idle or exit; found %s", found());
        }
        next();
        if (tk.kind != K_LEFT) {
            fail("'(' is needed behind 'change', found %s", found());
        }
        deeper(1);
        next();
        value = node(N_TUPLE);
        last = &value->a;
        do {
            *last = expression();
            last = &(*last)->next;
        } while (took(K_COMMA));
        if (tk.kind != K_RIGHT) {
            need(K_RIGHT, "behind the value");
        }
        deeper(-1);
        next();
        value = value->a->next ? value : value->a;
    } else if (n->op == W_EVERY && every_frame()) {
        value = node(N_INT);
        value->value = 16;                 /* 60 in a second; screen.show() waits for the beam */
        next();
    } else {
        value = expression();
        if (n->op == W_EVERY || n->op == W_AFTER) {
            value = with_unit(value);
        }
    }
    n->text = first_line_of(from);
    n->a = later(value, NULL, n->op >= W_EVERY ? FN_TIME : FN_TEST);
    n->a->b->text = n->op == W_WHEN ? "'when'" : n->op == W_ONCE ? "'once'" : NULL;
    if (n->op == W_CHANGE && word("from") || tk.kind == K_NAME && is(tk.name->text, "from")) {
        next();
        before = node(N_PARAM);
        if (tk.kind == K_LEFT) {
            next();
            last = &parts;
            do {
                if (tk.kind != K_NAME) {
                    fail("a name is needed for the value before, found %s", found());
                }
                *last = new_name(tk.name);
                last = &(*last)->next;
                next();
            } while (took(K_COMMA));
            need(K_RIGHT, "behind the names");
            before->name = name_of("before__");
        } else if (tk.kind == K_NAME) {
            before->name = tk.name;
            next();
        } else {
            fail("a name is needed for the value before, found %s", found());
        }
    }
    if (n->op < W_EVERY) {
        how_often(n);
    }
    if (n->op == W_CHANGE && took(K_WHERE)) {
        only = node(N_ARM);
        only->a = expression();
    }
    watch_name(n);
    inner++;
    if (took(K_DO) && tk.kind != K_NEWLINE) {
        struct node *body = statement();
        n->b = reaction(body ? body : node(N_NONE), before);
    } else {
        n->b = reaction(block(kind, n->at), before);
        if (n->op == W_WHEN) {
            if (tk.kind == K_MAYBE) {
                next();
                n->c = reaction(part("maybe"), NULL);
            }
            if (tk.kind == K_ELSE) {
                next();
                n->d = reaction(part("else"), NULL);
            }
            while (tk.kind == K_MAYBE || tk.kind == K_ELSE) {
                int kind = tk.kind;
                error(tk.at, "the parts of 'when' come in this order: maybe, else");
                next();
                part(token_name(kind));
            }
        }
        close_block();
        end_of_line();
    }
    inner--;
    if (only) {                            /* the reaction looks whether it is meant */
        struct node *choice = node_at(N_IF, only->at);
        only->b = n->b->b;
        choice->a = only;
        n->b->b = choice;
    }
    if (parts) {
        struct node *apart = node(N_UNPACK);
        apart->at = n->at;
        apart->op = K_LET;
        apart->e = parts;
        apart->a = new_name(before->name);
        apart->next = n->b->b;
        n->b->b = apart;
    }
    return n;
}

static int starts(const char *text)
{
    return word(text) || tk.kind == K_NAME && is(tk.name->text, text) && !tk.tight && following() == '(';
}

static int starts_watch(void)
{
    return starts("on") || starts("when") || starts("once") || word("every") || word("after") || word("at");
}

static struct node *erase_statement(void)
{
    struct node *n = node(N_ERASE);
    next();
    if (tk.kind != K_NEWLINE && tk.kind != K_END) {
        n->op = 1;
        if (tk.kind == K_NAME && is(tk.name->text, "change") && following() == '(') {
            struct node *tuple = node(N_TUPLE);
            struct node **last = &tuple->a;
            n->op = 2;
            next();
            deeper(1);
            next();
            do {
                *last = expression();
                last = &(*last)->next;
            } while (took(K_COMMA));
            if (tk.kind != K_RIGHT) {
                need(K_RIGHT, "behind the value");
            }
            deeper(-1);
            next();
            n->a = later(tuple->a->next ? tuple : tuple->a, NULL, FN_TEST);
        } else {
            n->a = expression();
        }
    }
    end_of_line();
    return n;
}

/* if x > 0, a block, elif ..., maybe, else, end. Or on one line: if x > 0 then say "yes". */
static struct node *if_statement(void)
{
    struct node *n = node(N_IF);
    struct node **last = &n->a;
    int kind = tk.kind;
    if (!line_has(K_THEN, 1)) {
        begins_block("if");
    }
    do {
        struct node *arm = node(N_ARM);
        next();
        arm->a = expression();
        *last = arm;
        last = &arm->next;
        if (took(K_THEN) && tk.kind != K_NEWLINE) {
            if (kind == K_ELIF) {
                fail("the block of 'elif' begins on the next line; found %s", found());
            }
            arm->b = statement();
            short_if = 1;
            return n;
        }
        arm->b = kind == K_ELIF ? part("elif") : block("if", n->at);
        kind = tk.kind;
    } while (kind == K_ELIF);
    if (took(K_MAYBE)) {
        n->c = part("maybe");
    }
    if (took(K_ELSE)) {
        if (tk.kind == K_IF) {
            fail("write 'elif' for 'else if'");
        }
        n->d = part("else");
    }
    if (tk.kind == K_MAYBE || tk.kind == K_ELSE || tk.kind == K_ELIF) {
        error(tk.at, "the parts of 'if' come in this order: elif, maybe, else");
        while (tk.kind != K_ENDING && tk.kind != K_END && !blocks->closed) {
            skip_line();
            statements();
        }
    }
    close_block();
    end_of_line();
    return n;
}

static struct node *try_statement(void)
{
    struct node *n = node(N_TRY);
    begins_block("try");
    next();
    n->a = block("try", n->at);
    if (took(K_CATCH)) {
        n->e = node(N_NAME);
        if (tk.kind == K_NAME) {
            n->e->name = tk.name;
            next();
        }
        n->b = part("catch");
    }
    if (took(K_ALWAYS)) {
        n->c = part("always");
    }
    if (n->b == NULL && n->c == NULL && tk.kind != K_END && !blocks->closed) {
        error(n->at, "this 'try' needs a part 'catch' or 'always'");
    }
    close_block();
    end_of_line();
    return n;
}

/* test "name": its block in a `try`, and behind it the line that tells how it went. Without TCT /T nothing of it is left. */
static struct node *test_statement(void)
{
    struct node *n = node(N_TRY);
    struct node *told = node(N_TEST);
    int wanted = testing && FILE_OF(tk.at) == 0;
    next();
    told->a = expression();
    n->a = whole_block("test", n->at);
    n->b = node(N_TEST);
    n->b->op = 1;
    n->e = node(N_NAME);
    n->next = told;
    return wanted ? n : NULL;
}

static int is_set(int kind)
{
    return kind >= K_SET && kind <= K_MOD_SET;
}

static struct node *assignment_or_call(void)
{
    struct node *left;
    struct node *n;
    int at = tk.at;
    left = operand();
    if (is_set(tk.kind)) {
        static const int operators[] = { 0, K_PLUS, K_MINUS, K_STAR, K_SLASH, K_IDIV, K_MOD };
        n = node(N_ASSIGN);
        n->at = at;
        n->op = operators[tk.kind - K_SET];
        n->a = left;
        next();
        n->b = expression();
        end_of_line();
        for (struct node *x = left->kind == N_TUPLE ? left->a : left; x; x = x->next) {
            if (x->kind == N_NAME && inner) {
                x->name->inner_set = 1;
            }
        }
        return n;
    }
    n = node(N_DO);
    n->at = at;
    n->a = expression_from(left);
    end_of_line();
    return n;
}

static struct node *function(int member);
static struct node *class_statement(int kind);
static struct node *table_statement(void);
static struct node *choice_statement(void);
static struct node *use_statement(void);

static void only_outside(const char *what)
{
    if (blocks) {
        fail("%s stands outside of all blocks, and the '%s' of line %d is still open", what, blocks->kind, LINE_OF(blocks->at));
    }
}

struct node *statement(void)
{
    struct node *n;
    int kind = tk.kind;
    int own_line = on_own_line;
    on_own_line = 0;
    look_at_stack();
    switch (kind) {
    case K_LET:
    case K_VAR:
    case K_LIVE:
        return variable(0);
    case K_SAY:
    case K_WRITE:
        n = node(N_SAY);
        n->op = kind == K_SAY;
        next();
        if (tk.kind != K_NEWLINE) {
            struct node **last = &n->a;
            do {
                *last = expression();
                last = &(*last)->next;
            } while (took(K_COMMA));
        }
        end_of_line();
        return n;
    case K_IF:
        return if_statement();
    case K_ELIF:
    case K_ELSE:
        fail("'%s' without an 'if' in front of it", token_name(kind));
    case K_CATCH:
    case K_ALWAYS:
        fail("'%s' without a 'try' in front of it", token_name(kind));
    case K_MATCH:
        n = match_arms(0);
        end_of_line();
        return n;
    case K_WHILE:
        n = node(N_WHILE);
        begins_block("while");
        next();
        n->a = expression();
        n->b = whole_block("while", n->at);
        return n;
    case K_FOR:
        n = node(N_FOR);
        begins_block("for");
        each(n);
        n->a = whole_block("for", n->at);
        return n;
    case K_BREAK:
    case K_CONTINUE:
        n = node(kind == K_BREAK ? N_BREAK : N_CONTINUE);
        next();
        end_of_line();
        return n;
    case K_RETURN:
        n = node(N_RETURN);
        next();
        if (tk.kind != K_NEWLINE) {
            n->a = expression();
        }
        end_of_line();
        return n;
    case K_YIELD:
        n = node(N_YIELD);
        next();
        if (tk.kind == K_NEWLINE || tk.kind == K_END) {
            fail("'yield' needs a value");
        }
        n->a = expression();
        end_of_line();
        return n;
    case K_TRY:
        return try_statement();
    case K_FAIL:
    case K_ASSERT: {
        char *from;
        n = node(kind == K_FAIL ? N_FAIL : N_ASSERT);
        next();
        from = tk.text;
        n->a = expression();
        n->text = copy_text(from, tk.text - from);
        n->value = tk.text - from;
        while (n->value && n->text[n->value - 1] <= ' ') {
            n->text[--n->value] = 0;
        }
        end_of_line();
        return n;
    }
    case K_FUN:
        if (blocks) {
            const char *kind = blocks->kind;
            int at = blocks->at;
            if (!line_has(K_SET, 1)) {
                begins_block("fun");
            }
            fail("a function stands outside of all blocks, and the '%s' of line %d is still open; inside of it write let f = fn(x) do",
                 kind, LINE_OF(at));
        }
        n = function(0);
        if (n) {
            declare(S_FUN, n->name, n->at)->tree = n;
        }
        return NULL;
    case K_CLASS:
        begins_block("class");
        only_outside("a class");
        return class_statement(C_CLASS);
    case K_ROLE:
        begins_block("role");
        only_outside("a role");
        return class_statement(C_ROLE);
    case K_USE:
        only_outside("'use'");
        return use_statement();
    case K_NEW:
    case K_PROP:
        fail("'%s' belongs into a class", token_name(kind));
    case K_HIDDEN: {
        struct sym *s;
        struct name *name;
        only_outside("'hidden'");
        next();
        if (tk.kind != K_FUN && tk.kind != K_CLASS) {
            fail("'hidden' stands in front of a member of a class, or of a function or class of a module; found %s", found());
        }
        if (tk.kind == K_CLASS) {
            class_statement(C_CLASS);
            classes->sym->hidden = 1;
            return NULL;
        }
        n = function(0);
        name = n->name;
        s = declare(S_FUN, name, n->at);
        s->tree = n;
        s->hidden = 1;
        return NULL;
    }
    case K_NAME:
        if (word("pass")) {
            n = node(N_NONE);
            next();
            end_of_line();
            return n;
        }
        if (word("choice")) {
            begins_block("choice");
            only_outside("'choice'");
            return choice_statement();
        }
        if (starts_watch()) {
            return watch_statement(own_line);
        }
        if (word("stop")) {
            n = node(N_STOP);
            next();
            end_of_line();
            return n;
        }
        if (word("retry")) {
            n = node(N_RETRY);
            if (handlers == 0) {
                fail("'retry' stands in the reaction of an 'on error' and runs its block again");
            }
            next();
            end_of_line();
            return n;
        }
        if (word("erase")) {
            return erase_statement();
        }
        if (word("together")) {
            n = node(N_TOGETHER);
            begins_block("together");
            next();
            n->next = node(N_TRY);
            n->next->a = whole_block("together", n->at);
            n->next->c = node(N_APART);
            n->next->c->at = n->at;
            return n;
        }
        if (word("graphics")) {
            static const char *const kinds[] = { "fine", "double" };
            n = node(N_GRAPHICS);
            begins_block("graphics");
            next();
            for (int i = 0; i < 2; i++) {
                if (tk.kind == K_NAME && is(tk.name->text, kinds[i])) {
                    n->op = i + 1;
                }
            }
            if (n->op) {
                next();
            } else if (tk.kind != K_NEWLINE) {
                fail("behind 'graphics' stands nothing, 'fine' or 'double'; found %s", found());
            }
            n->next = node(N_TRY);
            n->next->a = whole_block("graphics", n->at);
            n->next->c = node_at(N_GRAPHICS, n->at);
            n->next->c->op = -1;           /* text again, on every way out */
            return n;
        }
        if (word("test") && following() == '"') {
            begins_block("test");
            only_outside("'test'");
            return test_statement();
        }
        if (word("defer")) {
            n = node(N_TRY);
            n->op = 1;
            next();
            if (took(K_DO)) {
                n->c = whole_block("defer", n->at);
            } else {
                n->c = statement();
            }
            return n;                      /* statements() puts all that follows into n->a */
        }
        if (word("window")) {
            begins_block("window");
            only_outside("'window'");
            return class_statement(C_WINDOW);
        }
        if (word("show")) {
            n = node(N_DO);
            next();
            n->a = call_of(member_of(expression(), name_of("open"), n->at), NULL);
            end_of_line();
            return n;
        }
        if (word("packed")) {
            begins_block("packed");
            only_outside("'packed'");
            return class_statement(C_PACKED);
        }
        if (word("table")) {
            begins_block("table");
            only_outside("'table'");
            return table_statement();
        }
        if (word("trusted")) {
            if (LINE_OF(tk.at) > 1 && !trusted) {
                fail("'trusted' stands on the first line of the program");
            }
            trusted = 1;
            next();
            end_of_line();
            return NULL;
        }
        break;
    case K_INT: case K_REAL: case K_DECIMAL: case K_TEXT: case K_PATTERN: case K_MINUS: case K_PLUS: case K_IS: case K_WHERE:
    case K_YES: case K_NO: case K_MAYBE: case K_NOTHING:
        for (struct open *o = blocks; o; o = o->around) {
            if (is(o->kind, "match")) {
                fail("an arm of the 'match' of line %d cannot begin here: the '%s' of line %d is still open", LINE_OF(o->at), blocks->kind,
                     LINE_OF(blocks->at));
            }
        }
        fail("a statement cannot begin with %s", found());
    case K_MASK:
        fail("a statement does not begin with '@'; what a pointer shows to is set with p.value = 5");
    }
    return assignment_or_call();
}

/* --- functions and classes --- */

/* A name, or an operator that gets a meaning. Returns its K_, 0 for a name. */
static int function_name(struct node *n)
{
    int kind = tk.kind;
    if (kind == K_NAME) {
        n->name = tk.name;
        next();
        return 0;
    }
    if (kind == K_SET || kind >= K_COMPARE && kind <= K_POWER && kind != K_RANGE) {
        kind = kind == K_SET ? K_EQ : kind;
        n->name = name_of(kind == K_EQ ? "=" : token_name(kind));
        next();
        return kind;
    }
    if (kind == K_OPEN) {
        next();
        need(K_CLOSE, "behind '['");
        n->name = name_of("[]");
        return K_OPEN;
    }
    if (kind >= K_LET && kind <= K_WHERE) {
        fail("'%s' is a word of the language and cannot be a name", token_name(kind));
    }
    fail("a name is needed behind 'fun', found %s", found());
    return 0;
}

/* op: the operator. where: 0 outside of classes, or 1 + kind of the class. In a role a function has a body only behind `do`;
   value is 1 for one without. */
static struct node *function(int where)
{
    struct node *n = node(N_FUN);
    struct name *around = function_now;
    int in_role = where == 1 + C_ROLE;
    if (!line_has(K_SET, 1) && !(in_role && !line_has(K_DO, 0))) {
        begins_block("fun");
    }
    next();
    n->op = function_name(n);
    function_now = n->name;
    inner++;
    if (n->op && !where) {
        fail("an operator gets its meaning in a class");
    }
    if (tk.kind != K_LEFT) {
        fail("'(' is needed behind the name of the function, found %s", found());
    }
    deeper(1);
    next();
    n->a = parameters(K_RIGHT);
    deeper(-1);
    next();
    if (took(K_ARROW)) {
        n->c = type_expression();
    }
    if (took(K_SET)) {
        n->b = node(N_RETURN);
        n->b->op = 1;
        n->b->a = expression();
        end_of_line();
    } else if (in_role && tk.kind != K_DO) {
        n->value = 1;
        end_of_line();
    } else {
        took(K_DO);
        n->b = whole_block("fun", n->at);
    }
    function_now = around;
    inner--;
    return n;
}

/* --- windows --- */

static struct node *shown;                 /* statements that run when the window is shown, */
static struct node **last_shown;
static struct node **last_member;          /* where members of the window go, */
static struct node ***last_on;             /* and its watches */
static int hidden_names;

static void add_member(struct node *n)
{
    *last_member = n;
    last_member = &n->next;
}

static struct node *name_at(const char *text, int at)
{
    struct node *n = node_at(N_NAME, at);
    n->name = name_of(text);
    return n;
}

static void add_shown(struct node *n)
{
    *last_shown = n;
    last_shown = &n->next;
}

/* target = value when the window is shown, and again whenever the value has changed. */
static void live_property(struct node *target, struct node *value)
{
    struct node *set = node_at(N_ASSIGN, value->at);
    set->op = 0;
    set->a = target;
    set->b = value;
    if (value->kind != N_STRING && value->kind != N_INT && value->kind != N_TRUTH) {
        struct node *prop = node_at(N_PROP, value->at);
        struct node *on = node_at(N_ON, value->at);
        char name[40];
        sprintf(name, "live%d__", ++hidden_names);
        prop->name = name_of(name);
        prop->b = node_at(N_RETURN, value->at);
        prop->b->op = 1;
        prop->b->a = value;
        add_member(prop);
        set->b = name_at(name, value->at);
        on->op = W_CHANGE;
        on->text = "a live value of a window";
        on->a = later(name_at(name, value->at), NULL, FN_TEST);
        on->b = reaction(copy_of(set), NULL);
        on->b->b->a = copy_of(target);
        on->b->b->b = name_at(name, value->at);
        **last_on = on;
        *last_on = &on->next;
    }
    add_shown(set);
}

static const struct { char *name; char *class; char *properties; } controls[] = {
    { "label", "Label", " text " }, { "button", "Button", " text enabled " }, { "check", "Check", " text enabled checked " },
    { "choice", "Choice", " text enabled checked " }, { "field", "Field", " text enabled " },
    { "list", "List", " items row enabled " }, { "bar", "Bar", " value " }, { "canvas", "Canvas", " " },
};

static int which_control(void)
{
    if (tk.kind == K_NAME) {
        for (int i = 0; i < 8; i++) {
            if (is(tk.name->text, controls[i].name)) {
                return i;
            }
        }
    }
    return -1;
}

/* button more at 12, 3 size 10 by 1 "More" enabled n < 9 */
static struct node *control(int which)
{
    struct node *field = node(N_FIELD);
    struct node *class = node_at(N_NAME, tk.at);
    struct node *place[4];
    struct node *add;
    next();
    if (tk.kind == K_NAME && !is(tk.name->text, "at")) {
        field->name = tk.name;
        next();
    } else {
        char name[40];
        sprintf(name, "control%d__", ++hidden_names);
        field->name = name_of(name);
    }
    if (tk.kind != K_NAME || !is(tk.name->text, "at")) {
        fail("'at' and the place are needed here: %s name at 2, 1; found %s", controls[which].name, found());
    }
    next();
    place[0] = expression();
    need(K_COMMA, "between column and row");
    place[1] = expression();
    place[2] = node_at(N_INT, field->at);
    place[3] = node_at(N_INT, field->at);
    place[3]->value = 1;
    if (tk.kind == K_NAME && is(tk.name->text, "size")) {
        next();
        place[2] = expression();
        if (tk.kind != K_NAME || !is(tk.name->text, "by")) {
            fail("'by' is needed between the columns and rows: size 20 by 5; found %s", found());
        }
        next();
        place[3] = expression();
    }
    for (int i = 0; i < 3; i++) {
        place[i]->next = place[i + 1];
    }
    class->name = name_of(controls[which].class);
    field->op = K_LET;
    field->a = call_of(class, place[0]);
    while (tk.kind != K_NEWLINE && tk.kind != K_END) {
        char wanted[40];
        struct name *property = name_of("text");
        took(K_COMMA);
        if (tk.kind == K_NAME && tk.name->length < 20) {
            sprintf(wanted, " %s ", tk.name->text);
            if (strstr(controls[which].properties, wanted)) {
                property = tk.name;
                next();
            } else if (strstr(" text enabled checked items row value ", wanted)) {
                fail("a %s has no '%s'", controls[which].name, tk.name->text);
            }
        }
        if (is(property->text, "text") && !strstr(controls[which].properties, " text ")) {
            fail("behind the place of a %s stands%s; found %s", controls[which].name, controls[which].properties, found());
        }
        live_property(member_of(name_at(field->name->text, tk.at), property, tk.at), expression());
    }
    end_of_line();
    add = node_at(N_DO, field->at);
    add->a = call_of(name_at("add__", field->at), name_at(field->name->text, field->at));
    add_shown(add);
    return field;
}

static struct node *method(const char *name, struct node *body, int at)
{
    struct node *n = node_at(N_FUN, at);
    n->name = name_of(name);
    n->b = body;
    return n;
}

static void window_head(struct node *n)
{
    struct node *title = NULL;
    shown = NULL;
    last_shown = &shown;
    want_module("windows", n->at);
    n->b = node_at(N_T_NAME, n->at);
    n->b->name = name_of("Window");
    if (tk.kind != K_NEWLINE && !word("size")) {
        title = expression();
    }
    if (title == NULL) {
        title = node_at(N_STRING, n->at);
        title->text = n->name->text;
        title->value = n->name->length;
    }
    n->d = title;
    if (tk.kind == K_NAME && is(tk.name->text, "size")) {
        const char *names[] = { "cols", "rows" };
        next();
        for (int i = 0; i < 2; i++) {
            struct node *set = node(N_ASSIGN);
            set->op = 0;
            set->a = name_at(names[i], tk.at);
            set->b = expression();
            add_shown(set);
            if (i == 0) {
                if (tk.kind != K_NAME || !is(tk.name->text, "by")) {
                    fail("'by' is needed between the columns and rows: size 30 by 8; found %s", found());
                }
                next();
            }
        }
        if (tk.kind == K_NAME && is(tk.name->text, "grows")) {
            struct node *set = node(N_ASSIGN);
            next();
            set->op = 0;
            set->a = name_at("grows", n->at);
            set->b = node_at(N_INT, n->at);
            set->b->value = 243;
            add_shown(set);
        }
    }
}

static struct node *member_statement(int kind)
{
    struct node *n;
    if (kind == C_WINDOW) {
        int which = which_control();
        if (which >= 0) {
            return control(which);
        }
        if (word("menu")) {
            struct node *at = node(N_NONE);
            next();
            live_property(name_at("entries", at->at), expression());
            end_of_line();
            return at;
        }
    }
    int hidden = took(K_HIDDEN);
    switch (tk.kind) {
    case K_LET:
    case K_VAR:
    case K_LIVE:
        n = variable(1);
        n->kind = n->kind == N_PROP ? N_PROP : N_FIELD;
        break;
    case K_FUN:
        n = function(1 + kind);
        break;
    case K_NEW:
        n = node(N_NEW);
        if (line_has(K_DO, 0)) {
            begins_block("new");
        }
        n->name = name_of("new");
        next();
        need(K_LEFT, "behind 'new'");
        deeper(1);
        n->a = parameters(K_RIGHT);
        deeper(-1);
        next();
        if (took(K_DO)) {
            n->b = whole_block("new", n->at);
        } else {
            end_of_line();
        }
        break;
    case K_PROP:
        n = node(N_PROP);
        if (!line_has(K_SET, 1)) {
            begins_block("prop");
        }
        next();
        if (tk.kind != K_NAME) {
            fail("a name is needed behind 'prop', found %s", found());
        }
        n->name = tk.name;
        next();
        if (took(K_COLON)) {
            n->c = type_expression();
        }
        if (took(K_SET)) {
            n->b = node(N_RETURN);
            n->b->op = 1;
            n->b->a = expression();
            end_of_line();
        } else {
            n->b = whole_block("prop", n->at);
        }
        break;
    case K_NAME:
        if ((kind == C_CLASS || kind == C_WINDOW) && starts_watch()) {
            return watch_statement(1);
        }
    default:
        fail(kind == C_ROLE ? "a role has functions: fun name(...); found %s"
             : kind == C_WINDOW ? "a window has label, button, check, choice, field, list, bar, canvas, menu, and what a class has; found %s"
             : "a class has let, var, live, fun, prop, new and event; found %s; a body of new begins with 'do'", found());
        return NULL;
    }
    if (kind == C_ROLE && n->kind != N_FUN) {
        tk.at = n->at;
        fail("a role has only functions, no fields");
    }
    n->high = hidden;
    return n;
}

/* red: 3 */
static struct node *packed_member(void)
{
    struct node *n = node(N_FIELD);
    if (tk.kind != K_NAME) {
        fail("a packed record has lines with a name and a number of trits: red: 3; found %s", found());
    }
    n->name = tk.name;
    next();
    need(K_COLON, "behind the name");
    if (tk.kind != K_INT || tk.value < 1 || tk.value > 18) {
        fail("the number of trits is needed here, 1 to 18; found %s", found());
    }
    n->value = tk.value;
    next();
    end_of_line();
    return n;
}

/* The watches of a class are the body of a function that every new object runs, and a field holds them. */
static void add_watches(struct node *class, struct node *watches)
{
    struct node **last = &class->a;
    struct node *run = get(sizeof(struct node));
    struct node *field = get(sizeof(struct node));
    char name[162];
    if (watches == NULL) {
        return;
    }
    while (*last) {
        last = &(*last)->next;
    }
    run->kind = N_FUN;
    run->at = watches->at;
    run->b = watches;
    sprintf(name, "on__%s", class->name->text);
    run->name = name_of(name);
    field->kind = N_FIELD;
    field->at = watches->at;
    field->op = K_VAR;
    field->a = node(N_INT);
    sprintf(name, "watches__%s", class->name->text);
    field->name = name_of(name);
    *last = run;
    run->next = field;
    last = &field->next;
    for (struct node *w = watches; w; w = w->next) {
        if (w->name) {                     /* the name of a watch is a field, too */
            struct node *f = get(sizeof(struct node));
            f->kind = N_FIELD;
            f->at = w->at;
            f->op = K_LET;
            f->name = w->name;
            f->b = get(sizeof(struct node));
            f->b->kind = N_T_NAME;
            f->b->at = w->at;
            f->b->name = name_of("watch");
            *last = f;
            last = &f->next;
        }
    }
}

static struct node *class_statement(int kind)
{
    struct node *n = node(N_CLASS);
    struct node *watches = NULL;
    struct node **last_watch = &watches;
    struct node **last;
    struct open *mine;
    jmp_buf here;
    jmp_buf *outer = recover;
    n->op = kind;
    next();
    if (tk.kind != K_NAME) {
        fail("a name is needed for the class, found %s", found());
    }
    n->name = tk.name;
    next();
    if (kind == C_CLASS && tk.kind == K_NAME && strcmp(tk.name->text, "of") == 0) {
        int several;
        int count = 0;
        next();
        several = took(K_LEFT);
        last = &n->e;
        do {
            if (tk.kind != K_NAME) {
                fail("a name for the type is needed behind 'of', as in class Stack of T; found %s", found());
            }
            *last = node(N_T_NAME);
            (*last)->name = tk.name;
            last = &(*last)->next;
            next();
        } while (several && ++count < 9 && took(K_COMMA));
        if (several) {
            need(K_RIGHT, "behind the names of the types");
        }
        kind = C_GENERIC;
    }
    n->op = kind;
    if ((kind == C_CLASS || kind == C_GENERIC) && took(K_IS)) {
        n->b = type_expression();
    }
    if ((kind == C_CLASS || kind == C_GENERIC) && took(K_WITH)) {
        last = &n->c;
        do {
            *last = type_expression();
            last = &(*last)->next;
        } while (took(K_COMMA));
    }
    if (kind == C_WINDOW) {
        window_head(n);
        n->op = C_CLASS;
    }
    class_new(n->op, n->name, n);
    kind = kind == C_GENERIC ? C_CLASS : kind;
    if (tk.kind != K_NEWLINE) {
        fail("the members of the class begin on the next line; found %s", found());
    }
    open_block(kind == C_WINDOW ? "window" : kind == C_PACKED ? "packed" : kind == C_ROLE ? "role" : "class", n->at);
    mine = blocks;
    next();
    last = &n->a;
    recover = &here;
    for (;;) {
        if (setjmp(here)) {
            const char *of = header;
            blocks = mine;
            header = NULL;
            skip_line();
            if (of) {
                open_block(of, header_at);
                statements();
                close_block();
            }
        }
        if (blocks->closed) {
            break;
        }
        while (tk.kind == K_NEWLINE) {
            next();
        }
        if (tk.kind == K_ENDING || tk.kind == K_END) {
            break;
        }
        {
            struct node *one;
            struct node ***end;
            last_member = last;
            last_on = &last_watch;
            in_window = kind == C_WINDOW;
            one = kind == C_PACKED ? packed_member() : member_statement(kind);
            in_window = 0;
            last = last_member;
            if (one->kind == N_NONE) {
                continue;
            }
            end = one->kind == N_ON ? &last_watch : &last;
            **end = one;
            *end = &one->next;
        }
    }
    recover = outer;
    if (kind == C_WINDOW) {
        last_member = last;
        last_on = &last_watch;
        live_property(name_at("title", n->at), n->d);
        add_member(method("ready__", shown, n->at));
        if (watches) {
            struct node *over = node_at(N_ERASE, n->at);
            over->op = 3;
            over->name = n->name;
            add_member(method("over__", over, n->at));
        }
        n->d = NULL;
    }
    add_watches(n, watches);
    if (kind == C_PACKED && n->a == NULL) {
        error(n->at, "a packed record needs fields, as in red: 3");
    }
    close_block();
    end_of_line();
    return NULL;
}

/* choice Shape, lines like Circle(radius: real), and functions that all of them have. Each case is a class. */
static struct node *choice_statement(void)
{
    struct node *n = node(N_CLASS);
    struct node **last = &n->a;
    struct class *choice;
    struct open *mine;
    jmp_buf here;
    jmp_buf *outer = recover;
    n->op = C_CHOICE;
    next();
    if (tk.kind != K_NAME) {
        fail("a name is needed for the choice, found %s", found());
    }
    n->name = tk.name;
    next();
    choice = class_new(C_CHOICE, n->name, n);
    if (tk.kind != K_NEWLINE) {
        fail("the cases begin on the next line; found %s", found());
    }
    open_block("choice", n->at);
    mine = blocks;
    next();
    recover = &here;
    for (;;) {
        struct node *one;
        if (setjmp(here)) {
            blocks = mine;
            header = NULL;
            skip_line();
        }
        while (tk.kind == K_NEWLINE) {
            next();
        }
        if (blocks->closed || tk.kind == K_ENDING || tk.kind == K_END) {
            break;
        }
        if (tk.kind == K_FUN || tk.kind == K_PROP) {
            *last = member_statement(C_CHOICE);
            last = &(*last)->next;
            continue;
        }
        if (tk.kind != K_NAME) {
            fail("a choice has lines like Circle(radius: real), and fun and prop; found %s", found());
        }
        one = node(N_CLASS);
        one->op = C_CASE;
        one->name = tk.name;
        next();
        if (tk.kind == K_LEFT) {
            deeper(1);
            next();
            one->a = parameters(K_RIGHT);
            deeper(-1);
            next();
            for (struct node *p = one->a; p; p = p->next) {
                if (p->a == NULL || p->b) {
                    error(p->at, "the field %n needs a type, and no value: %n: int", p->name, p->name);
                }
                p->kind = N_FIELD;
                p->op = K_LET;
                p->b = p->a;
                p->a = NULL;
            }
        }
        end_of_line();
        add_case(choice, class_new(C_CASE, one->name, one));
    }
    recover = outer;
    if (choice->children == NULL) {
        error(n->at, "a choice needs cases, as in Circle(radius: real)");
    }
    close_block();
    end_of_line();
    return NULL;
}

/* Behind a mistake in the first line of a class or a table: on to the `end` that closes it. */
static void skip_members(void)
{
    while (tk.kind != K_ENDING && tk.kind != K_END && !blocks->closed) {
        int opens = (tk.kind == K_FUN || tk.kind == K_PROP) && !line_has(K_SET, 1) || tk.kind == K_NEW && line_has(K_DO, 0);
        const char *of = tk.kind == K_FUN ? "fun" : tk.kind == K_PROP ? "prop" : "new";
        int at = tk.at;
        skip_line();
        if (opens) {
            open_block(of, at);
            statements();
            close_block();
        }
        while (tk.kind == K_NEWLINE) {
            next();
        }
    }
}

/* table planets, a line with the names, and lines with values. The names of the columns are the fields of a class. */
static struct node *table_statement(void)
{
    struct node *n = node(N_VAR);
    struct node *class = node(N_CLASS);
    struct node *list = node(N_LIST);
    struct node **last = &class->a;
    int columns = 0;
    next();
    if (tk.kind != K_NAME) {
        fail("a name is needed for the table, found %s", found());
    }
    n->name = tk.name;
    n->op = K_LET;
    n->a = list;
    class->op = C_ROW;
    class->name = tk.name;
    class->d = list;
    next();
    if (tk.kind != K_NEWLINE) {
        fail("the names of the columns are on the next line; found %s", found());
    }
    next();
    if (tk.kind != K_NAME) {
        fail("a table needs a line with the names of its columns, found %s", found());
    }
    while (tk.kind == K_NAME) {
        struct node *field = node(N_FIELD);
        field->name = tk.name;
        field->op = K_VAR;
        *last = field;
        last = &field->next;
        columns++;
        next();
        took(K_COMMA);
    }
    end_of_line();
    next();
    last = &list->a;
    while (tk.kind != K_ENDING && tk.kind != K_END) {
        struct node *row = node(N_ROW);
        struct node **end = &row->a;
        int count = 0;
        row->name = n->name;
        while (tk.kind != K_NEWLINE && tk.kind != K_END) {
            if (tk.kind == K_MINUS) {
                struct node *value;
                next();
                value = operand();
                if (value->kind != N_INT && value->kind != N_REAL && value->kind != N_DECIMAL) {
                    fail("a number is needed behind '-' in a table");
                }
                negate(value);
                *end = value;
            } else {
                *end = operand();
            }
            end = &(*end)->next;
            count++;
            took(K_COMMA);
        }
        if (count != columns) {
            tk.at = row->at;
            fail("this line has %d values, and the table has %d columns", count, columns);
        }
        next();
        *last = row;
        last = &row->next;
    }
    open_block("table", n->at);
    close_block();
    end_of_line();
    n->sym = class_new(C_ROW, class->name, class)->sym;
    return n;
}

/* --- files --- */

struct wanted {
    struct wanted *next;
    struct name *name;
    struct node *place;                /* where its statements go */
    int at;
};
static struct wanted *wanted;
static struct wanted **last_wanted = &wanted;

static struct wanted *want_module(const char *name, int at)
{
    struct wanted *w = get(sizeof(struct wanted));
    w->name = name_of(name);
    w->at = at;
    w->place = node_at(N_BLOCK, at);
    w->place->op = 1;                  /* its variables belong to the program */
    *last_wanted = w;
    last_wanted = &w->next;
    return w;
}

static struct node *use_statement(void)
{
    struct wanted *w;
    next();
    if (tk.kind == K_TEXT) {
        int at = tk.at;
        struct node *name = operand();
        if (name->kind != N_STRING) {
            fail("the name of a file is a text without braces");
        }
        end_of_line();
        use_foreign(name->text, at);
        return NULL;
    }
    if (tk.kind != K_NAME) {
        fail("the name of a module is needed behind 'use', found %s", found());
    }
    w = want_module(tk.name->text, tk.at);
    next();
    end_of_line();
    return w->place;
}

static struct node *one_file(int file)
{
    jmp_buf here;
    recover = &here;
    if (setjmp(here)) {
        skip_line();                   /* a mistake in the first token */
        return statements();
    }
    open_file(file);
    next();
    return statements();
}

/* The program and the modules that it uses, each once. */
struct node *parse_file(int file)
{
    struct node *program = one_file(file);
    char folder[PATH_MAX];
    path_folder(file_name[file], folder);
    for (struct wanted *w = wanted; w; w = w->next) {
        char shown[80];
        char path[PATH_MAX + 90];
        struct wanted *before = wanted;
        int number;
        while (before != w && before->name != w->name) {
            before = before->next;
        }
        if (before != w) {
            continue;
        }
        strlcpy(shown, w->name->text, 70);
        strupr(shown);
        strcat(shown, ".TCT");
        sprintf(path, "%s%s", folder, shown);
        number = read_source(path, path);
        if (number < 0) {
            sprintf(path, "C:\\LIB\\%s", shown);
            number = read_source(path, path);
        }
        if (number < 0) {
            error(w->at, "there is no %s beside the program or in C:\\LIB", shown);
            continue;
        }
        w->place->a = one_file(number);
    }
    return program;
}
