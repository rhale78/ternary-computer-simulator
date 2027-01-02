/* cread.c - reads what a file in C says about functions, structs and names of types, for foreign.c. It is no compiler: what stands
   between the braces of a function is skipped, and of the preprocessor only #include and simple #define count. */
#include "tct.h"
#include "foreign.h"

struct cfile *cfiles;                  /* in the order in which they were asked for */
struct cfunction *cfunctions;

struct shape *shapes;

static struct cname {                  /* typedef */
    struct cname *next;
    struct ctype type;
} *cnames;

static struct cnumber {                /* #define SIZE 9, enum { A, B } */
    struct cnumber *next;
    int value;
    int known;
    char name[MOST_WORD];
} *cnumbers;

/* --- signs --- */

char *skip_blanks(char *p, char *end)
{
    while (p < end) {
        if (*p <= ' ') {
            p++;
        } else if (*p == '/' && p[1] == '*') {
            for (p += 2; p < end && !(*p == '*' && p[1] == '/'); p++) {
            }
            p += 2;
        } else if (*p == '/' && p[1] == '/') {
            while (p < end && *p != '\n') {
                p++;
            }
        } else {
            break;
        }
    }
    return p < end ? p : end;
}

/* Behind the quote that begins at p and ends in this line. */
static char *skip_quoted(char *p, char *end)
{
    int quote = *p++;
    while (p < end && *p != quote && *p != '\n') {
        p += *p == '\\' ? 2 : 1;
    }
    return p < end ? p + 1 : end;
}

/* Behind the bracket that belongs to the one at p. */
static char *skip_brackets(char *p, char *end)
{
    int open = 0;
    while ((p = skip_blanks(p, end)) < end) {
        int c = *p;
        if (c == '"' || c == '\'') {
            p = skip_quoted(p, end);
            continue;
        }
        p++;
        if (c == '(' || c == '{' || c == '[') {
            open++;
        } else if ((c == ')' || c == '}' || c == ']') && --open == 0) {
            break;
        }
    }
    return p;
}

static int is_letter(int c)
{
    return c > 0 && c < 128 && (isalnum(c) || c == '_');
}

/* The word at p, "" when there is none. Longer ones are cut, so they are not found later. */
static char *read_word(char *p, char *end, char *word)
{
    int length = 0;
    while (p < end && is_letter(*p)) {
        if (length < MOST_WORD - 1) {
            word[length++] = *p;
        }
        p++;
    }
    word[length] = 0;
    return p;
}

static char *piece(char *from, char *end)
{
    char *text;
    from = skip_blanks(from, end);
    while (end > from && end[-1] <= ' ') {
        end--;
    }
    text = copy_text(from, end - from < 60 ? end - from : 60);
    for (char *c = text; *c; c++) {
        *c = *c < ' ' ? ' ' : *c;
    }
    return text;
}

/* --- numbers --- */

static void add_number(const char *name, int value, int known)
{
    struct cnumber *n = get(sizeof(struct cnumber));
    strcpy(n->name, name);
    n->value = value;
    n->known = known;
    n->next = cnumbers;
    cnumbers = n;
}

/* Numbers and names with + - * between them, * first. 0 when it is something else. */
static int value_of(char *p, char *end, int *value)
{
    int sum = 0;
    int sign = 1;
    for (;;) {
        int product = 1;
        for (;;) {
            char word[MOST_WORD];
            int one = 0;
            p = skip_blanks(p, end);
            if (p < end && *p == '(') {
                char *behind = skip_brackets(p, end);
                if (!value_of(p + 1, behind - 1, &one)) {
                    return 0;
                }
                p = behind;
            } else {
                p = read_word(p, end, word);
                if (isdigit(word[0])) {
                    char *rest;
                    one = strtol(word, &rest, 0);
                    if (*rest) {
                        return 0;
                    }
                } else {
                    struct cnumber *n = cnumbers;
                    while (n && strcmp(n->name, word) != 0) {
                        n = n->next;
                    }
                    if (n == NULL || !n->known) {
                        return 0;
                    }
                    one = n->value;
                }
            }
            product *= one;
            p = skip_blanks(p, end);
            if (p == end || *p != '*') {
                break;
            }
            p++;
        }
        sum += sign * product;
        if (p == end) {
            *value = sum;
            return 1;
        }
        if (*p != '+' && *p != '-') {
            return 0;
        }
        sign = *p++ == '+' ? 1 : -1;
    }
}

static void read_define(char *p, char *end)
{
    char word[MOST_WORD];
    int value;
    p = read_word(skip_blanks(p, end), end, word);
    if (word[0] && p < end && *p != '(' && value_of(p, end, &value)) {
        add_number(word, value, 1);
    }
}

static void read_enum(char *p, char *end)
{
    int value = 0;
    int known = 1;
    while ((p = skip_blanks(p, end)) < end) {
        char word[MOST_WORD];
        char *comma = p;
        while (comma < end && *comma != ',') {
            comma = *comma == '(' ? skip_brackets(comma, end) : comma + 1;
        }
        p = skip_blanks(read_word(p, end, word), end);
        if (p < comma && *p == '=') {
            known = value_of(p + 1, comma, &value);
        }
        if (word[0]) {
            add_number(word, value++, known);
        }
        p = comma + 1;
    }
}

/* --- types --- */

static struct shape *shape_named(const char *name)
{
    struct shape *s;
    for (s = shapes; s; s = s->next) {
        if (name[0] && strcmp(s->name, name) == 0) {
            return s;
        }
    }
    s = get(sizeof(struct shape));
    strcpy(s->name, name);
    s->next = shapes;
    shapes = s;
    return s;
}

/* What stands in front of the names: const struct point. Returns where the first name, star or bracket begins. */
char *read_base(char *p, char *end, struct ctype *t, int file)
{
    memset(t, 0, sizeof(struct ctype));
    while ((p = skip_blanks(p, end)) < end && is_letter(*p)) {
        char word[MOST_WORD];
        char *behind = read_word(p, end, word);
        struct cname *n;
        if (strcmp(word, "const") == 0) {
            t->constant = 1;
        } else if (strcmp(word, "extern") == 0 || strcmp(word, "register") == 0 || strcmp(word, "volatile") == 0 || strcmp(word, "auto") == 0) {
        } else if (strcmp(word, "static") == 0) {
            t->is_static = 1;
        } else if (strcmp(word, "int") == 0 || strcmp(word, "long") == 0 || strcmp(word, "short") == 0 || strcmp(word, "signed") == 0) {
            t->base = C_INT;
        } else if (strcmp(word, "char") == 0) {
            t->base = C_CHAR;
        } else if (strcmp(word, "trit") == 0) {
            t->base = C_TRIT;
        } else if (strcmp(word, "float") == 0 || strcmp(word, "double") == 0) {
            t->base = C_FLOAT;
        } else if (strcmp(word, "void") == 0) {
            t->base = C_VOID;
        } else if (strcmp(word, "struct") == 0 || strcmp(word, "union") == 0) {
            int is_union = word[0] == 'u';
            behind = read_word(skip_blanks(behind, end), end, word);
            t->base = C_STRUCTURE;
            t->shape = shape_named(word);
            t->shape->is_union |= is_union;
            p = skip_blanks(behind, end);
            if (p < end && *p == '{') {
                behind = skip_brackets(p, end);
                t->shape->from = p + 1;
                t->shape->end = behind - 1;
                t->shape->file = file;
            }
        } else if (strcmp(word, "enum") == 0) {
            behind = read_word(skip_blanks(behind, end), end, word);
            t->base = C_INT;
            p = skip_blanks(behind, end);
            if (p < end && *p == '{') {
                behind = skip_brackets(p, end);
                read_enum(p + 1, behind - 1);
            }
        } else {
            if (t->base) {
                return p;                  /* a name */
            }
            for (n = cnames; n && strcmp(n->type.name, word) != 0; n = n->next) {
            }
            if (n) {
                int constant = t->constant;
                int is_static = t->is_static;
                *t = n->type;
                t->name[0] = 0;
                t->constant |= constant;
                t->is_static = is_static;
            } else {
                t->base = C_UNKNOWN;
            }
        }
        p = behind;
    }
    return p;
}

static void read_parameters(char *p, char *end, struct ctype *f, int file);

/* *name[3], or (*name)(int, int). t begins as what read_base() has found. Returns where it ends. */
char *read_name(char *p, char *end, struct ctype *t, int file)
{
    char word[MOST_WORD];
    p = skip_blanks(p, end);
    while (p < end && *p == '*') {
        t->stars++;
        p = skip_blanks(p + 1, end);
        if (strncmp(p, "const", 5) == 0 && !is_letter(p[5])) {
            p = skip_blanks(p + 5, end);
        }
    }
    if (p < end && *p == '(') {                /* a pointer to a function */
        char *inner = skip_blanks(p + 1, end);
        char *behind = skip_blanks(skip_brackets(p, end), end);
        struct ctype *result;
        if (inner < end && *inner == '*' && behind < end && *behind == '(') {
            read_word(skip_blanks(inner + 1, end), end, word);
            result = get(sizeof(struct ctype));
            *result = *t;
            memset(t, 0, sizeof(struct ctype));
            t->base = C_FUNCTION;
            t->result = result;
            strcpy(t->name, word);
            p = skip_brackets(behind, end);
            read_parameters(behind + 1, p - 1, t, file);
            return skip_blanks(p, end);
        }
        t->base = C_UNKNOWN;
        return behind;
    }
    p = skip_blanks(read_word(p, end, word), end);
    strcpy(t->name, word);
    while (p < end && *p == '[') {
        char *behind = skip_brackets(p, end);
        int count = 0;
        if (skip_blanks(p + 1, behind - 1) == behind - 1) {
            count = -1;                        /* int a[] */
        } else if (!value_of(p + 1, behind - 1, &count) || count < 1) {
            count = 0;
            t->base = C_UNKNOWN;
        }
        t->count = t->count ? t->count * count : count;
        p = skip_blanks(behind, end);
    }
    return p;
}

/* The arguments between two brackets, into f->params. */
static void read_parameters(char *p, char *end, struct ctype *f, int file)
{
    struct ctype **last = &f->params;
    while (skip_blanks(p, end) < end) {
        char *comma = skip_blanks(p, end);
        struct ctype *one = get(sizeof(struct ctype));
        char *q;
        while (comma < end && *comma != ',') {
            comma = *comma == '(' || *comma == '[' ? skip_brackets(comma, end) : comma + 1;
        }
        q = read_base(p, comma, one, file);
        q = read_name(q, comma, one, file);
        if (q < comma || one->base == 0) {
            one->base = C_UNKNOWN;             /* ... */
        }
        one->said = piece(p, comma);
        if (one->base == C_VOID && one->stars == 0 && f->params == NULL && comma == end) {
            return;                            /* (void) */
        }
        if (one->count) {
            one->stars++;                      /* int a[] is int *a */
            one->count = 0;
        }
        *last = one;
        last = &one->next;
        p = comma + 1;
    }
}

/* --- a whole file --- */

static int line_of(char *text, char *p, int file)
{
    int line = 1;
    for (; text < p; text++) {
        line += *text == '\n';
    }
    return AT(file, line);
}

/* int area(struct point *p): from is where it begins, open its bracket, end behind the closing one. */
static void take_function(char *from, char *open, char *end, int at, int file, int written_out)
{
    struct cfunction *f = get(sizeof(struct cfunction));
    char *p;
    f->type.base = C_FUNCTION;
    f->type.result = get(sizeof(struct ctype));
    p = read_base(from, open, f->type.result, file);
    p = skip_blanks(read_name(p, open, f->type.result, file), open);
    strcpy(f->type.name, f->type.result->name);
    if (p < open || f->type.result->base == 0 || f->type.name[0] == 0 || strcmp(f->type.name, "main") == 0) {
        return;                                /* a macro, or something else with brackets */
    }
    if (f->type.result->is_static) {
        return;
    }
    f->type.result->said = piece(from, open);
    read_parameters(open + 1, end - 1, &f->type, file);
    f->at = at;
    f->written_out = written_out;
    {
        struct cfunction **last = &cfunctions;
        while (*last) {
            last = &(*last)->next;
        }
        *last = f;
    }
}

static int begins(const char *p, const char *word)
{
    int length = strlen(word);
    return strncmp(p, word, length) == 0 && !is_letter(p[length]);
}

/* typedef, struct or enum, from its first word up to the ; */
static void take_type(char *p, char *end, int file)
{
    struct ctype base;
    int names = begins(p, "typedef");
    p = read_base(names ? p + 7 : p, end, &base, file);
    while (names && p < end) {
        struct cname *n = get(sizeof(struct cname));
        n->type = base;
        p = read_name(p, end, &n->type, file);
        if (n->type.name[0]) {
            n->next = cnames;
            cnames = n;
        }
        if (p == end || *p != ',') {
            return;
        }
        p++;
    }
}

static void take_line(char *p, char *end, struct cfile *f)
{
    p = skip_blanks(p + 1, end);
    if (begins(p, "define")) {
        read_define(p + 6, end);
    } else if (begins(p, "include")) {
        p = skip_blanks(p + 7, end);
        if (p < end && (*p == '"' || *p == '<')) {
            char name[PATH_MAX];
            int quote = *p++;
            int length = 0;
            while (p < end && *p != '"' && *p != '>' && length < PATH_MAX - 1) {
                name[length++] = *p++;
            }
            name[length] = 0;
            add_cfile(name, f, quote == '<');
        }
    }
}

void read_c(struct cfile *f)
{
    char *text = file_text[f->file];
    char *end = text + strlen(text);
    char *from = skip_blanks(text, end);       /* where the declaration begins */
    char *p = from;
    int is_function = 0;
    while (p < end) {
        if (*p == '#') {
            char *line = p;
            while (p < end && *p != '\n') {
                p += *p == '\\' && p[1] ? 2 : 1;
            }
            take_line(line, p, f);
            from = p = skip_blanks(p, end);
        } else if (*p == '"' || *p == '\'') {
            p = skip_quoted(p, end);
        } else if (*p == '{') {
            int is_body = is_function || !(begins(from, "typedef") || begins(from, "struct") || begins(from, "union") || begins(from, "enum") || begins(from, "static")
                || begins(from, "const"));
            p = skip_brackets(p, end);
            if (is_body) {
                from = p = skip_blanks(p, end);
                is_function = 0;
            }
        } else if (*p == ';') {
            if (begins(from, "typedef") || begins(from, "struct") || begins(from, "union") || begins(from, "enum")) {
                take_type(from, p, f->file);
            }
            from = p = skip_blanks(p + 1, end);
            is_function = 0;
        } else if (*p == '(') {
            char *open = p;
            char *behind;
            p = skip_brackets(p, end);
            behind = skip_blanks(p, end);
            if (behind < end && (*behind == '{' || *behind == ';') && !begins(from, "typedef") && !is_function) {
                take_function(from, open, p, line_of(text, open, f->file), f->file, *behind == '{');
                is_function = 1;
            }
        } else {
            p++;
        }
        p = skip_blanks(p, end);
    }
}

/* ; int add3(int a, int b, int c); */
void read_assembly(struct cfile *f)
{
    static const char *const types[] = { "int", "char", "float", "void", "const", "struct", "trit" };
    char *p = file_text[f->file];
    for (int line = 1; *p; line++) {
        char *end = p;
        char *q;
        while (*end && *end != '\n') {
            end++;
        }
        for (q = p; q < end && *q != ';'; q = *q == '"' || *q == '\'' ? skip_quoted(q, end) : q + 1) {
        }
        while (q < end && (*q == ';' || *q == ' ')) {
            q++;
        }
        for (int i = 0; i < sizeof(types) / sizeof(types[0]); i++) {
            if (begins(q, types[i])) {
                char *open = q;
                while (open < end && *open != '(') {
                    open++;
                }
                if (open < end) {
                    char *behind = skip_brackets(open, end);
                    if (behind[-1] == ')') {
                        take_function(q, open, behind, AT(f->file, line), f->file, 1);
                    }
                }
                break;
            }
        }
        p = *end ? end + 1 : end;
    }
}
