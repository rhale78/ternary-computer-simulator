/* prep.c - the preprocessor. It hands the parser one token after the other: tokens of the file, or tokens of a macro
   that is being expanded. While a macro is expanded its own name is not a macro, so nothing expands forever. */
#include "cc.h"

struct token tk;
int previous;
char *include_folders[9];

/* Where tokens come from when not from the file: the body of a macro. */
struct source {
    struct source *outer;
    struct token *next;
    struct token *end;
    struct token *memory;              /* to be freed at the end */
    struct macro *macro;
    int  at;                           /* all tokens of a macro belong to the line that uses it */
    char wall;                         /* reading stops here: a macro argument is expanded by itself */
};

struct list {                          /* tokens, growing */
    struct token *items;
    int  count;
    int  room;
};

static struct source *source;
static struct token ahead;             /* the token after tk, when has_ahead */
static int has_ahead;
static struct token held;              /* a token that was read too early, when has_held */
static int has_held;
static char once[243];                 /* files with #pragma once, by number */

struct condition {
    int  at;
    char taken;                        /* one part was compiled already */
    char last;                         /* #else was seen */
};
static struct condition conditions[NESTING + 1];
static int open_conditions;

static void run_directive(void);

/* --- lists --- */

static void add(struct list *list, struct token *t)
{
    if (list->count == list->room) {
        struct token *items;
        list->room += list->room + 8;
        items = get_memory(list->room * sizeof(struct token));
        if (list->count) {
            memcpy(items, list->items, list->count * sizeof(struct token));
        }
        free(list->items);
        list->items = items;
    }
    list->items[list->count++] = *t;
}

static void start(struct list *list)
{
    list->items = NULL;
    list->count = 0;
    list->room = 0;
}

static struct source *push(struct token *from, int count, struct macro *macro, int at)
{
    struct source *s = get_memory(sizeof(struct source));
    s->outer = source;
    s->next = from;
    s->end = from + count;
    s->memory = NULL;
    s->macro = macro;
    s->at = at;
    s->wall = 0;
    source = s;
    if (macro) {
        macro->busy = 1;
    }
    return s;
}

static void pop(void)
{
    struct source *old = source;
    source = old->outer;
    if (old->macro) {
        old->macro->busy = 0;
    }
    free(old->memory);
    free(old);
}

/* --- tokens before macros are looked at --- */

static int bounds_off;                 /* #pragma bounds off, at the end of what has been read */
static int ahead_off;                  /* and at the token "ahead" */
int checks_off;
int function_off;
int places_off;

static void file_token(struct token *t)
{
    while (1) {
        read_token(t);
        if (t->kind == '#' && t->flags == F_LINE && !in_directive) {
            run_directive();
            continue;
        }
        if (t->kind != T_END || in_directive) {
            return;
        }
        if (open_conditions > input->conditions) {
            error(conditions[open_conditions].at, "this #if has no #endif");
            open_conditions = input->conditions;
        }
        if (input->outer == NULL) {
            return;
        }
        bounds_off = input->was_off;
        close_input();
    }
}

static void plain_token(struct token *t)
{
    if (has_held) {
        *t = held;
        has_held = 0;
        return;
    }
    while (source) {
        struct source *s = source;
        if (s->next < s->end) {
            *t = *s->next++;
            if (s->at) {
                t->at = s->at;
            }
            if (t->kind == T_NAME) {
                struct macro *m = ((struct name *)t->value)->macro;
                if (m && m->busy) {
                    t->flags = F_PLAIN;
                }
            }
            return;
        }
        if (s->wall) {
            t->kind = T_END;
            t->flags = 0;
            return;
        }
        pop();
    }
    file_token(t);
}

/* --- macros --- */

static int is_macro(struct token *t)
{
    return t->kind == T_NAME && t->flags != F_PLAIN && ((struct name *)t->value)->macro;
}

static int expand(struct token *t);

/* The next token after expansion. */
static void next_token(struct token *t)
{
    do {
        plain_token(t);
    } while (t->kind == T_NAME && ((struct name *)t->value)->macro && t->flags != F_PLAIN && !expand(t));
}

/* Expands a list by itself, as is done with macro arguments and #if. */
static void expand_list(struct token *from, int count, struct list *into)
{
    struct token t;
    struct token old_held = held;
    int had_held = has_held;
    has_held = 0;
    push(from, count, NULL, 0)->wall = 1;
    next_token(&t);
    while (t.kind != T_END) {
        add(into, &t);
        next_token(&t);
    }
    pop();
    held = old_held;
    has_held = had_held;
}

static int parameter_of(struct macro *m, struct token *t)
{
    if (t->kind == T_NAME) {
        for (int i = 0; i < m->count; i++) {
            if (m->parameters[i] == (struct name *)t->value) {
                return i;
            }
        }
    }
    return -1;
}

/* All tokens as text, with single spaces where there was space. */
static char *spell(struct token *from, int count)
{
    int size = 1;
    int length = 0;
    char *text;
    for (int i = 0; i < count; i++) {
        size += strlen(spelling(from + i)) + 1;
    }
    text = take(size);
    for (int i = 0; i < count; i++) {
        char *word = spelling(from + i);
        if (i > 0 && from[i].flags && from[i].flags != F_PLAIN) {
            text[length++] = ' ';
        }
        strcpy(text + length, word);
        length += strlen(word);
    }
    text[length] = 0;
    return text;
}

static void make_string(struct token *t, const char *s)
{
    int length = strlen(s);
    struct text *text = keep(sizeof(struct text) + length);
    text->length = length;
    strcpy(text->s, s);
    t->kind = T_STRING;
    t->text = text;
}

/* a ## b: writes both next to each other and reads the result as one token. Returns 0 when it stays two. */
static int paste(struct token *left, struct token *right, int at)
{
    char *old_cursor = cursor;
    int old_directive = in_directive;
    int flags = left->flags;
    struct token rest;
    char *b = spelling(left);          /* valid until the next call */
    int length = strlen(b);
    char *a = strcpy(take(length + 1), b);
    char *both;
    b = spelling(right);
    both = keep(length + strlen(b) + 2);
    strcpy(both, a);
    strcpy(both + length, b);
    if (*b == '\\' || *a == '/' && a[1] == 0 && (*b == '/' || *b == '*')) {
        /* A comment or a joined line would go on in the file. */
        error(at, "'%s' ## '%s' does not make one token", a, b);
        return 0;
    }
    length += strlen(b);
    both[length] = '\n';
    cursor = both;
    in_directive = 1;
    read_token(left);
    read_token(&rest);
    left->flags = flags;
    left->at = at;
    cursor = old_cursor;
    in_directive = old_directive;
    if (rest.kind != T_END) {
        error(at, "'%s' ## '%s' does not make one token", a, b);
        return 0;
    }
    return 1;
}

/* The body of a macro with the arguments filled in. */
static void substitute(struct macro *m, struct list *arguments, struct list *result, int at)
{
    struct list *expanded = NULL;
    struct token t;
    int before = 0;
    if (m->count > 0) {
        expanded = get_memory(m->count * sizeof(struct list));
        for (int i = 0; i < m->count; i++) {
            expanded[i].room = -1;     /* not done yet */
        }
    }
    for (int i = 0; i < m->length; i++) {
        struct token *b = m->body + i;
        struct list *from;
        int which;
        if (b->kind == '#' && m->count >= 0 && i + 1 < m->length && (which = parameter_of(m, b + 1)) >= 0) {
            t = *b;
            make_string(&t, spell(arguments[which].items, arguments[which].count));
            add(result, &t);
            i++;
            continue;
        }
        if (b->kind == P_PASTE && i > 0 && i + 1 < m->length) {
            struct token *right = b + 1;
            int count = 1;
            int k = 0;
            i++;
            which = parameter_of(m, right);
            if (which >= 0) {
                right = arguments[which].items;
                count = arguments[which].count;
            }
            if (count && result->count > before) {
                k = paste(result->items + result->count - 1, right, at);
            }
            while (k < count) {
                add(result, right + k++);
            }
            continue;
        }
        before = result->count;        /* an empty argument leaves nothing to join with */
        which = parameter_of(m, b);
        if (which < 0) {
            add(result, b);
            continue;
        }
        from = &arguments[which];
        if (!(i + 1 < m->length && b[1].kind == P_PASTE)) {
            if (expanded[which].room < 0) {
                start(&expanded[which]);
                expand_list(from->items, from->count, &expanded[which]);
            }
            from = &expanded[which];
        }
        for (int k = 0; k < from->count; k++) {
            add(result, from->items + k);
            if (k == 0 && result->items[result->count - 1].flags != F_PLAIN) {
                result->items[result->count - 1].flags = b->flags;
            }
        }
    }
    for (int i = 0; i < m->count; i++) {
        if (expanded[i].room > 0) {
            free(expanded[i].items);
        }
    }
    free(expanded);
}

/* Reads (a, b, c) behind the name of a macro. The opening parenthesis is already gone. */
static int read_arguments(struct macro *m, char *name, struct list *arguments, int at)
{
    int depth = 0;
    int count = 0;
    struct token t;
    struct list extra;
    start(&extra);
    while (1) {
        plain_token(&t);
        if (t.kind == T_END) {
            error(at, "the call of macro %s has no closing )", name);
            held = t;
            held.at = at;
            has_held = 1;
            return 0;
        }
        if (t.kind == '(') {
            depth++;
        } else if (t.kind == ')') {
            if (depth == 0) {
                break;
            }
            depth--;
        } else if (t.kind == ',' && depth == 0 && !(m->variadic && count == m->count - 1)) {
            count++;
            continue;
        }
        add(count < m->count ? &arguments[count] : &extra, &t);
    }
    if (m->count > 0 || extra.count || count) {
        count++;
    }
    free(extra.items);
    if (m->variadic && count == m->count - 1) {
        count++;
    }
    if (count != m->count) {
        error(at, "macro %s takes %d argument%s, not %d", name, m->count, m->count == 1 ? "" : "s", count);
        return 0;
    }
    return 1;
}

/* t is the name of a macro. Returns 1 when t is a finished token, 0 when tokens were put in front of the input. */
static int expand(struct token *t)
{
    struct name *name = (struct name *)t->value;
    struct macro *m = name->macro;
    struct list result;
    int at = t->at;
    if (m->special) {
        if (m->special == 1) {
            t->kind = T_NUMBER;
            t->value = LINE_OF(at);
            t->text = NULL;
        } else {
            make_string(t, file_name(FILE_OF(at)));
        }
        return 1;
    }
    start(&result);
    if (m->count < 0) {
        if (m->length == 1 && m->body->kind != T_NAME) {
            int flags = t->flags;
            *t = *m->body;             /* most macros are just a number */
            t->at = at;
            t->flags = flags;
            return 1;
        }
        for (int i = 0; i < m->length; i++) {
            if (m->body[i].kind == P_PASTE) {
                substitute(m, NULL, &result, at);
                push(result.items, result.count, m, at)->memory = result.items;
                return 0;
            }
        }
        push(m->body, m->length, m, at);
        return 0;
    }
    plain_token(&held);
    if (held.kind != '(') {
        has_held = 1;
        return 1;
    }
    {
        struct list *arguments = get_memory((m->count + 1) * sizeof(struct list));
        int good;
        for (int i = 0; i <= m->count; i++) {
            start(&arguments[i]);
        }
        good = read_arguments(m, name->text, arguments, at);
        if (good) {
            substitute(m, arguments, &result, at);
            push(result.items, result.count, m, at)->memory = result.items;
        }
        for (int i = 0; i < m->count; i++) {
            free(arguments[i].items);
        }
        free(arguments);
    }
    return 0;
}

/* --- #if --- */

static struct token *ip;               /* the expression being worked out */
static struct token *ip_end;
static int if_at;
static int if_bad;
static int if_ignored;                 /* inside of a part that does not count, such as 0 && ... */

static void if_error(const char *message)
{
    if (!if_bad) {
        error(if_at, message, ip >= ip_end ? "" : ip->kind == T_STRING ? ((struct text *)ip->text)->s : spelling(ip));
        if_bad = 1;
    }
}

static int if_choice(void);

static int if_prefix(void)
{
    CHECK_STACK();
    struct token *t = ip;
    int value;
    if (ip >= ip_end) {
        if_error("the #if expression ends too early");
        return 0;
    }
    ip++;
    switch (t->kind) {
    case '(':
        value = if_choice();
        if (ip < ip_end && ip->kind == ')') {
            ip++;
        } else {
            if_error("a ) is missing in the #if expression");
        }
        return value;
    case '!':
        return !if_prefix();
    case '-':
    case '~':
        return -if_prefix();
    case '+':
        return if_prefix();
    case T_REAL:
        ip--;
        if_error("#if needs whole numbers, not %s");
        ip++;
        return t->value;
    case T_NUMBER:
    case T_CHARACTER:
        return t->value;
    case T_NAME:
        return 0;
    }
    ip--;
    if_error("unexpected '%s' in the #if expression");
    ip++;
    return 0;
}

static int if_binary(int minimum)
{
    int left = if_prefix();
    while (ip < ip_end) {
        int mark = ip->kind;
        int precedence = precedences[mark];
        int right;
        int skips;
        if (precedence == 0 || precedence < minimum) {
            break;
        }
        ip++;
        skips = mark == P_OROR && left || mark == P_ANDAND && !left;
        if_ignored += skips;
        right = if_binary(precedence + 1);
        if_ignored -= skips;
        if (mark == P_OROR) {
            left = left || right;
        } else if (mark == P_ANDAND) {
            left = left && right;
        } else if ((mark == '/' || mark == '%') && right == 0) {
            if (!if_ignored) {
                if_error("division by zero in #if");
            }
            left = 0;
        } else {
            left = fold(operations[mark], left, right);
        }
    }
    return left;
}

static int if_choice(void)
{
    int value = if_binary(1);
    if (ip < ip_end && ip->kind == '?') {
        int yes;
        int no;
        ip++;
        if_ignored += !value;
        yes = if_choice();
        if_ignored -= !value;
        if (ip < ip_end && ip->kind == ':') {
            ip++;
        }
        if_ignored += value != 0;
        no = if_choice();
        if_ignored -= value != 0;
        return value ? yes : no;
    }
    return value;
}

static void rest_of_directive(struct list *list)
{
    struct token t;
    start(list);
    read_token(&t);
    while (t.kind != T_END) {
        add(list, &t);
        read_token(&t);
    }
}

static int is_word(struct token *t, const char *word)
{
    return t->kind == T_NAME && strcmp(((struct name *)t->value)->text, word) == 0;
}

static int evaluate_if(int at)
{
    struct list line_tokens;
    struct list all;
    int value;
    int count = 0;
    rest_of_directive(&line_tokens);
    /* defined X and defined(X) have to go before macros are expanded. */
    for (int i = 0; i < line_tokens.count; i++) {
        struct token *t = line_tokens.items + i;
        if (is_word(t, "defined")) {
            int in = i + 1 < line_tokens.count && t[1].kind == '(';
            struct token *what = t + 1 + in;
            int known = i + 1 + in < line_tokens.count && what->kind == T_NAME && ((struct name *)what->value)->macro;
            i += 1 + 2 * in;
            t->kind = T_NUMBER;
            t->value = known;
            t->text = NULL;
        }
        line_tokens.items[count++] = *t;
    }
    start(&all);
    expand_list(line_tokens.items, count, &all);
    if_at = at;
    if_bad = 0;
    if (all.count == 0) {
        error(at, "#if needs an expression");
        return 0;
    }
    ip = all.items;
    ip_end = ip + all.count;
    value = if_choice();
    if (ip < ip_end) {
        if_error("unexpected '%s' in the #if expression");
    }
    free(all.items);
    free(line_tokens.items);
    return value != 0;
}

static int test_name(int at)
{
    struct token t;
    read_token(&t);
    if (t.kind != T_NAME) {
        error(at, "a macro name is missing here");
        return 0;
    }
    return ((struct name *)t.value)->macro != NULL;
}

/* Reads lines until the #else, #elif or #endif that belongs to a part that is not compiled. */
static void skip_part(void)
{
    int depth = 0;
    struct condition *c = &conditions[open_conditions];
    while (1) {
        char *p = cursor;
        while (*p == ' ' || *p == '\t') {
            p++;
        }
        if (*p == '#') {
            struct token t;
            int at;
            cursor = p + 1;
            in_directive = 1;
            read_token(&t);
            at = t.at;
            if (is_word(&t, "if") || is_word(&t, "ifdef") || is_word(&t, "ifndef")) {
                depth++;
            } else if (is_word(&t, "endif")) {
                if (depth == 0) {
                    open_conditions--;
                    return;
                }
                depth--;
            } else if (depth == 0 && (is_word(&t, "else") || is_word(&t, "elif"))) {
                int is_else = is_word(&t, "else");
                if (c->last) {
                    error(at, "#%s after #else", spelling(&t));
                }
                c->last = is_else;
                if (!c->taken && (is_else || evaluate_if(at))) {
                    c->taken = 1;
                    return;
                }
            }
            p = cursor;
        }
        /* Only comments matter in the rest of the line, because they can hide the next ones. */
        while (*p != '\n') {
            if (*p == '/' && p[1] == '/') {
                break;
            }
            if (*p == '"' || *p == '\'') {
                int quote = *p++;
                while (*p != quote && *p != '\n') {
                    p += *p == '\\' && p[1] != '\n' ? 2 : 1;
                }
                if (*p == '\n') {
                    break;
                }
            } else if (*p == '/' && p[1] == '*') {
                p += 2;
                while (!(*p == '*' && p[1] == '/')) {
                    if (*p++ == '\n') {
                        cursor = p - 1;
                        if (!next_line()) {
                            return;
                        }
                        p = cursor;
                    }
                }
                p++;
            }
            p++;
        }
        cursor = p;
        if (!next_line()) {
            return;                    /* file_token() complains about the missing #endif */
        }
    }
}

/* --- directives --- */

static void open_condition(int at, int holds)
{
    struct condition *c;
    if (open_conditions == NESTING) {
        fatal_at(at, "more than %d #if inside each other", NESTING);
    }
    c = &conditions[++open_conditions];
    c->at = at;
    c->taken = holds;
    c->last = 0;
    if (!holds) {
        skip_part();
    }
}

static int same_body(struct macro *m, struct token *from, int count)
{
    if (m->length != count) {
        return 0;
    }
    for (int i = 0; i < count; i++) {
        struct token *a = m->body + i;
        struct token *b = from + i;
        if (a->kind != b->kind) {
            return 0;
        }
        if (a->kind == T_STRING ? strcmp(((struct text *)a->text)->s, ((struct text *)b->text)->s) != 0
            : a->kind <= T_CHARACTER && a->value != b->value) {
            return 0;
        }
    }
    return 1;
}

static void define(struct name *name, struct token *body, int count, int at)
{
    struct macro *m = name->macro;
    if (m && !m->special && !same_body(m, body, count)) {
        warn(at, "macro %s is defined again with a different meaning; #undef it first", name->text);
    }
    m = keep(sizeof(struct macro));
    memset(m, 0, sizeof(struct macro));
    m->count = -1;
    m->length = count;
    if (count) {
        m->body = keep(count * sizeof(struct token));
        memcpy(m->body, body, count * sizeof(struct token));
    }
    name->macro = m;
}

static void read_define(int at)
{
    struct list tokens;
    struct token *t;
    struct name *name;
    struct name *parameters[27];
    int count = -1;
    int variadic = 0;
    int next = 1;
    rest_of_directive(&tokens);
    t = tokens.items;
    if (tokens.count == 0 || t->kind != T_NAME) {
        error(at, "#define needs a name");
        return;
    }
    name = (struct name *)t->value;
    if (tokens.count > 1 && t[1].kind == '(' && t[1].flags == 0) {
        count = 0;
        next = 2;
        while (next < tokens.count && t[next].kind != ')') {
            struct token *p = &t[next++];
            if (p->kind == ',') {
                continue;
            }
            if (p->kind != T_NAME && p->kind != P_ELLIPSIS) {
                error(at, "unexpected '%s' in the parameter list of macro %s", spelling(p), name->text);
                return;
            }
            if (count == 27) {
                error(at, "macro %s has more than 27 parameters", name->text);
                return;
            }
            variadic = p->kind == P_ELLIPSIS;
            parameters[count++] = variadic ? name_of("__VA_ARGS__") : (struct name *)p->value;
        }
        if (next >= tokens.count) {
            error(at, "the parameter list of macro %s has no )", name->text);
            return;
        }
        next++;
    }
    define(name, t + next, tokens.count - next, at);
    name->macro->count = count;
    name->macro->variadic = variadic;
    if (count > 0) {
        name->macro->parameters = keep(count * sizeof(struct name *));
        memcpy(name->macro->parameters, parameters, count * sizeof(struct name *));
    }
    free(tokens.items);
}

/* Looks beside the including file (for "file"), in the folders of -I and in C:\LIB. */
static int include_path(char *path, char *name, int quoted)
{
    if (strchr(name, ':') || name[0] == '\\') {
        strcpy(path, name);
        return path_exists(path);
    }
    if (quoted) {
        path_folder(file_name(input->file), path);
        strlcat(path, name, PATH_MAX);
        if (path_exists(path)) {
            return 1;
        }
    }
    for (int i = 0; i < 9 && include_folders[i]; i++) {
        path_join(path, include_folders[i], name);
        if (path_exists(path)) {
            return 1;
        }
    }
    return 0;
}

static void read_include(int at)
{
    struct list tokens;
    char path[PATH_MAX];
    char *name;
    int quoted = 0;
    struct input *in;
    int count = 0;
    rest_of_directive(&tokens);
    if (tokens.count && is_macro(tokens.items)) {
        struct list all;
        start(&all);
        expand_list(tokens.items, tokens.count, &all);
        tokens = all;
    }
    if (tokens.count && tokens.items->kind == T_STRING) {
        name = ((struct text *)tokens.items->text)->s;
        quoted = 1;
    } else if (tokens.count > 1 && tokens.items->kind == '<') {
        while (count + 1 < tokens.count && tokens.items[count + 1].kind != '>') {
            count++;
        }
        name = spell(tokens.items + 1, count);
    } else {
        error(at, "#include needs \"file\" or <file>");
        return;
    }
    count = 0;
    for (in = input; in; in = in->outer) {
        count++;
    }
    if (count >= NESTING) {
        error(at, "files include each other in a circle at \"%s\"; guard the header with #ifndef", name);
        return;
    }
    if (strlen(name) > 80 || !include_path(path, name, quoted)) {
        /* Everything stdarg.h would declare is built into the compiler. */
        if (stricmp(name, "stdarg.h") != 0) {
            error(at, "cannot find the include file \"%s\"", name);
        }
        return;
    }
    if (once[file_number(path)]) {
        return;
    }
    if (!open_input(path)) {
        error(at, "cannot open the include file \"%s\"", path);
        return;
    }
    input->conditions = open_conditions;
    input->was_off = bounds_off;
}

/* #pragma bounds on, off or off function: index checks for some lines or for the next function. Without /B only the words
   are looked at. */
static void read_bounds(int at)
{
    struct token t;
    int off;
    read_token(&t);
    off = is_word(&t, "off");
    if (off || is_word(&t, "on")) {
        read_token(&t);
        if (t.kind == T_END) {
            places_off += off && !bounds_off;
            bounds_off = off;
            return;
        }
        if (off && is_word(&t, "function")) {
            read_token(&t);
            if (t.kind == T_END) {
                function_off = at;
                return;
            }
        }
    }
    error(at, "#pragma bounds takes on, off or off function");
    while (t.kind != T_END) {
        read_token(&t);
    }
}

static void run_directive(void)
{
    struct token t;
    char *word;
    int at;
    in_directive = 1;
    read_token(&t);
    at = t.at;
    word = spelling(&t);
    if (t.kind == T_END) {
        /* a single # does nothing */
    } else if (is_word(&t, "define")) {
        read_define(at);
    } else if (is_word(&t, "ifndef")) {
        open_condition(at, !test_name(at));
    } else if (is_word(&t, "ifdef")) {
        open_condition(at, test_name(at));
    } else if (is_word(&t, "if")) {
        open_condition(at, evaluate_if(at));
    } else if (is_word(&t, "include")) {
        read_include(at);
        in_directive = 0;
        return;                        /* the cursor is in the new file already */
    } else if (is_word(&t, "endif") || is_word(&t, "else") || is_word(&t, "elif")) {
        if (open_conditions <= input->conditions) {
            error(at, "#%s without a matching #if", word);
        } else if (is_word(&t, "endif")) {
            open_conditions--;
        } else {
            if (conditions[open_conditions].last) {
                error(at, "#%s after #else", word);
            }
            conditions[open_conditions].last = is_word(&t, "else");
            conditions[open_conditions].taken = 1;
            skip_part();               /* the part before this one was compiled */
        }
    } else if (is_word(&t, "undef")) {
        read_token(&t);
        if (t.kind == T_NAME) {
            ((struct name *)t.value)->macro = NULL;
        }
    } else if (is_word(&t, "error") || is_word(&t, "warning")) {
        struct list rest;
        int is_error = is_word(&t, "error");
        rest_of_directive(&rest);
        if (is_error) {
            error(at, "#error %s", spell(rest.items, rest.count));
        } else {
            warn(at, "#warning %s", spell(rest.items, rest.count));
        }
    } else if (is_word(&t, "pragma")) {
        read_token(&t);
        if (is_word(&t, "once")) {
            once[input->file] = 1;
        } else if (is_word(&t, "bounds")) {
            read_bounds(at);
            in_directive = 0;
            return;
        }
    } else if (!is_word(&t, "line")) {
        error(at, "unknown directive #%s", word);
    }
    while (t.kind != T_END) {
        read_token(&t);                /* skips a comment that goes on in the next line */
    }
    in_directive = 0;
}

/* --- for the parser --- */

void advance(void)
{
    previous = tk.at;
    if (has_ahead) {
        tk = ahead;
        has_ahead = 0;
        checks_off = ahead_off;
        return;
    }
    if (source || has_held) {
        next_token(&tk);
    } else {
        file_token(&tk);
        if (tk.kind == T_NAME && ((struct name *)tk.value)->macro && !expand(&tk)) {
            next_token(&tk);
        }
    }
    checks_off = bounds_off;
}

struct token *peek(void)
{
    if (!has_ahead) {
        next_token(&ahead);
        has_ahead = 1;
        ahead_off = bounds_off;
    }
    return &ahead;
}

/* -D name or -D name=value */
void define_option(char *text)
{
    struct list body;
    char *value = strchr(text, '=');
    char *copy = keep(strlen(text) + 4);
    char *old_cursor = cursor;
    struct token t;
    if (value) {
        *value++ = 0;
    }
    strcpy(copy, value ? value : "1");
    strcat(copy, "\n");
    cursor = copy;
    in_directive = 1;
    rest_of_directive(&body);
    in_directive = 0;
    cursor = old_cursor;
    t.at = 0;
    define(name_of(text), body.items, body.count, 0);
    if (value) {
        value[-1] = '=';               /* the next source file wants it too */
    }
}

void prep_start(void)
{
    static struct macro line_macro = { NULL, 0, NULL, -1, 0, 0, 1 };
    static struct macro file_macro = { NULL, 0, NULL, -1, 0, 0, 2 };
    bounds_off = 0;
    function_off = 0;
    name_of("__LINE__")->macro = &line_macro;
    name_of("__FILE__")->macro = &file_macro;
    define_option("__TERNDOS__");
}

void prep_file(const char *path)
{
    open_conditions = 0;
    has_ahead = 0;
    has_held = 0;
    memset(once, 0, sizeof(once));
    if (!open_input(path)) {
        fatal("Cannot open %s.", path);
    }
    input->conditions = 0;
    advance();
}
