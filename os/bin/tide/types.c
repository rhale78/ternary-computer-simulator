/* types.c - what stands in front of a point? The type of an expression as the program writes it: "list of text", "Order", or
   "" when it is not clear. This looks at what is written and does not calculate types as the compiler does. */
#include "tide.h"

#define MOST_DEEP 6                    /* let a = b, let b = c ... */
#define SOME 60                        /* pieces of an expression that we look at */

static struct doc *text_of;            /* the program */
static int here;                       /* the line in which the question is asked */
static const char *here_text;          /* and the text of it in front of the cursor: the scanner may not know it yet */

static void expression(const char *s, int line, char *type, int deep);

/* Copies a type as it is written, up to a = , or ) that does not belong to it. */
static void piece_text(char *type, const char *s, struct piece *p)
{
    strlcpy(type, s + p->at, p->length < TYPE_SIZE ? p->length + 1 : TYPE_SIZE);
}

static void written(const char *s, char *type)
{
    int depth = 0;
    int count = 0;
    while (*s == ' ') {
        s++;
    }
    while (*s && *s != '=' && *s != '#' && count < TYPE_SIZE - 1 && !(depth == 0 && (*s == ',' || *s == ')'))) {
        depth += (*s == '(') - (*s == ')');
        type[count++] = *s++;
    }
    while (count && (type[count - 1] == ' ' || type[count - 1] == '?')) {
        count--;
    }
    type[count] = 0;
}

/* The type of what is in a list, or of the values of a map. "" for others. */
static void item_of(char *type)
{
    char *part = NULL;
    if (strncmp(type, "list of ", 8) == 0) {
        part = type + 8;
    } else if (strncmp(type, "set of ", 7) == 0) {
        part = type + 7;
    } else if (strncmp(type, "map of ", 7) == 0 && strstr(type, " to ")) {
        part = strstr(type, " to ") + 4;
    } else if (strncmp(type, "pointer to ", 11) == 0) {
        part = type + 11;
    } else if (strcmp(type, "text") == 0) {
        return;
    }
    if (part) {
        memmove(type, part, strlen(part) + 1);
    } else {
        type[0] = 0;
    }
}

static void key_of(char *type)
{
    char *to = strstr(type, " to ");
    if (strncmp(type, "map of ", 7) == 0 && to) {
        *to = 0;
        memmove(type, type + 7, strlen(type + 7) + 1);
    } else {
        item_of(type);
    }
}

/* The class, choice or window with this name, or -1. "Stack of int" is a Stack. */
int class_named(const char *name)
{
    const char *of = strstr(name, " of ");
    int number = name_find(name, of ? of - name : strlen(name));
    for (int b = 0; b < block_count && number >= 0; b++) {
        if ((is_class(blocks[b].kind) || blocks[b].kind == B_TABLE) && blocks[b].owner >= 0 && symbols[blocks[b].owner].name == number) {
            return b;
        }
    }
    return -1;
}

/* What stands behind `is` and `with` in the first line of a class: their blocks, at most so many. */
int parents_of(int b, int *to, int most)
{
    char name[62];
    char text[TEXT_SIZE];
    int count = 0;
    int behind = 0;
    copy_line(text_of, blocks[b].line, text);
    cut(text);
    for (int i = 2; i < piece_count && count < most; i++) {
        if (pieces[i].kind == 'a' && pieces[i].length < 60) {
            memcpy(name, text + pieces[i].at, pieces[i].length);
            name[pieces[i].length] = 0;
            if (strcmp(name, "is") == 0 || strcmp(name, "with") == 0) {
                behind = 1;
            } else if (behind && (to[count] = class_named(name)) >= 0 && to[count] != b) {
                count++;
            }
        }
    }
    return count;
}

struct symbol *member_named(int b, int name, int deep)
{
    int parents[4];
    int count;
    for (int i = 0; i < symbol_count; i++) {
        if (symbols[i].block == b && symbols[i].name == name) {
            return &symbols[i];
        }
    }
    if (deep > 3) {
        return NULL;
    }
    count = parents_of(b, parents, 4);
    for (int i = 0; i < count; i++) {
        struct symbol *s = member_named(parents[i], name, deep + 1);
        if (s) {
            return s;
        }
    }
    return NULL;
}

static void class_of(int b, char *type)
{
    while (b >= 0 && !is_class(blocks[b].kind)) {
        b = blocks[b].parent;
    }
    if (b >= 0 && blocks[b].owner >= 0) {
        strlcpy(type, name_text(symbols[blocks[b].owner].name), TYPE_SIZE);
    }
}

static int same(const char *s, struct piece *p, const char *word)
{
    return p->kind == 'a' && strlen(word) == p->length && memcmp(s + p->at, word, p->length) == 0;
}

/* From an opening bracket to the one that closes it, or to the end. */
static int partner(struct piece *own, int count, int i)
{
    int depth = 0;
    for (; i < count; i++) {
        int c = own[i].kind;
        depth += (c == '(' || c == '[' || c == '{') - (c == ')' || c == ']' || c == '}');
        if (depth == 0) {
            break;
        }
    }
    return i;
}

/* The type of a name that is declared at this piece of this text. `kind` is S_ or -1 when only the text is known. */
static void declared(const char *s, int column, int line, int kind, char *type, int deep)
{
    struct piece own[SOME];
    int count = cut(s) < SOME ? piece_count : SOME;
    int i = 0;
    memcpy(own, pieces, count * sizeof(struct piece));
    while (i < count && own[i].at < column) {
        i++;
    }
    if (i >= count) {
        return;
    }
    if (i + 1 < count && own[i + 1].kind == ':') {
        written(s + own[i + 1].at + 1, type);
        return;
    }
    if (kind == S_FUN || kind == S_METHOD) {
        int k = i + 1 < count && own[i + 1].kind == '(' ? partner(own, count, i + 1) + 1 : count;
        if (k < count && own[k].kind == '>') {
            written(s + own[k].at + 2, type);
        } else if (k < count && own[k].kind == '=') {
            expression(s + own[k].at + 1, line, type, deep + 1);
        }
        return;
    }
    if (kind == S_CONTROL) {
        strcpy(type, "control");
        return;
    }
    if (kind == S_WATCH) {
        strcpy(type, "watch");
        return;
    }
    /* for x in ..., for (k, v) in ... */
    for (int k = i + 1; k < count; k++) {
        if (same(s, &own[k], "in")) {
            int pair = own[i - 1 < 0 ? 0 : i - 1].kind == '(';
            for (int f = i - 1; f >= 0; f--) {
                if (same(s, &own[f], "for")) {
                    expression(s + own[k].at + 2, line, type, deep + 1);
                    if (pair) {
                        key_of(type);
                    } else {
                        item_of(type);
                    }
                    return;
                }
            }
        }
    }
    if (kind == S_EVENT) {
        for (int k = 0; k < count; k++) {
            if (same(s, &own[k], "as") && k + 1 < count && s[own[k + 1].at] >= 'A' && s[own[k + 1].at] <= 'Z') {
                piece_text(type, s, &own[k + 1]);
                return;
            }
        }
        if (same(s, &own[0], "catch")) {
            strcpy(type, "text");
        } else if (count > 1 && (same(s, &own[1], "error") || same(s, &own[1], "input") || same(s, &own[1], "mouse"))) {
            piece_text(type, s, &own[1]);
        } else if (count > 1 && (same(s, &own[1], "key") || same(s, &own[1], "output") || same(s, &own[1], "menu"))) {
            strcpy(type, "text");
        } else if (count > 2 && own[2].kind == '(') {      /* on change(x) from old */
            expression(s + own[2].at + 1, line, type, deep + 1);
        }
        return;
    }
    if (kind == S_ITEM && i > 1 && same(s, &own[i - 2 < 0 ? 0 : i - 2], "is")) {
        piece_text(type, s, &own[i - 1]);  /* is Circle c */
        return;
    }
    if (kind == S_PARAM && same(s, &own[0], "new")) {      /* new(name): the field with this name */
        int b = block_at(line);
        for (int k = 0; b >= 0 && k < symbol_count; k++) {
            if (symbols[k].kind == S_FIELD && symbols[k].name == own[i].name && deep < MOST_DEEP) {
                symbol_type(&symbols[k], type, deep + 1);
                return;
            }
        }
    }
    if (i + 1 < count && own[i + 1].kind == '=') {
        expression(s + own[i + 1].at + 1, line, type, deep + 1);
    }
}

void symbol_type(struct symbol *s, char *type, int deep)
{
    char text[TEXT_SIZE];
    type[0] = 0;
    if (deep > MOST_DEEP) {
        return;
    }
    if (s->kind == S_TABLE) {
        snprintf(type, TYPE_SIZE, "list of %s", name_text(s->name));
        return;
    }
    copy_line(text_of, s->line, text);
    declared(text, s->column, s->line, s->kind, type, deep);
}

/* What functions of the language give back. l: the same as the thing itself, i: an item of it, k: a list of its keys, v: of its
   values, s: a set of its items. Others give numbers, and those have nothing behind a point. */
static const struct { const char *name; const char *type; } gives[] = {
    { "text", "text" }, { "char", "text" }, { "upper", "text" }, { "lower", "text" }, { "trim", "text" }, { "replace", "text" },
    { "repeat", "text" }, { "join", "text" }, { "split", "list of text" }, { "args", "list of text" }, { "files", "list of text" },
    { "trits", "list of trit" }, { "bytes", "list of int" }, { "copy", "l" }, { "sort", "l" }, { "reverse", "l" }, { "first", "i" },
    { "last", "i" }, { "pop", "i" }, { "least", "i" }, { "most", "i" }, { "sum", "i" }, { "get", "i" }, { "keys", "k" }, { "values", "v" },
    { "chosen", "text" }, { "items", "list of text" }, { "how", "text" }, { "kind", "text" }, { "device", "text" },
    { "pad", "text" }, { "pad_left", "text" }, { "to_csv", "text" }, { "check", "text" }, { "from_csv", "list of list of text" },
    { "shuffle", "l" }, { "sort_by", "l" }, { "to_list", "k" }, { "to_set", "s" },
    { "buffer", "pointer to tryte" }, { "pointer", "pointer to tryte" }, { "to_text", "text" }
};

/* A function of the language, called with this in front of it. */
static void given(const char *name, char *type)
{
    char before[TYPE_SIZE];
    strcpy(before, type);
    type[0] = 0;
    for (int i = 0; i < sizeof(gives) / sizeof(gives[0]); i++) {
        if (strcmp(gives[i].name, name) == 0) {
            int c = gives[i].type[0];
            if (gives[i].type[1]) {
                strcpy(type, gives[i].type);
                return;
            }
            strcpy(type, before);
            if (c == 'i' || c == 'v') {
                item_of(type);
            } else if (c == 'k') {
                key_of(type);
            }
            if (c == 's' && strncmp(type, "list of ", 8) == 0) {
                memcpy(type, " set", 4);
                memmove(type, type + 1, strlen(type));
            }
            if ((c == 'k' || c == 'v') && type[0] && strlen(type) < TYPE_SIZE - 9) {
                memmove(type + 8, type, strlen(type) + 1);
                memcpy(type, "list of ", 8);
            }
            return;
        }
    }
    if (word_for(name_find(name, strlen(name)))) {
        strcpy(type, "int");
    }
}

/* A name that stands in this line in front of the cursor and may be too new for the scanner. */
static int in_this_line(int name, char *type, int deep)
{
    int column = -1;
    if (here_text == NULL || name < 0) {
        return 0;
    }
    cut(here_text);
    for (int i = 0; i + 1 < piece_count; i++) {
        if (pieces[i].name == name && (pieces[i + 1].kind == ':' || i && (same(here_text, &pieces[i - 1], "for") || same(here_text, &pieces[i - 1], "let")
            || same(here_text, &pieces[i - 1], "var")))) {
            column = pieces[i].at;
        }
    }
    if (column < 0) {
        return 0;
    }
    declared(here_text, column, here, -1, type, deep + 1);
    return 1;
}

static void name_type(const char *name, int called, int line, char *type, int deep)
{
    int number = name_find(name, strlen(name));
    struct symbol *s = meaning(number, line);
    int b;
    if (strcmp(name, "self") == 0 || strcmp(name, "super") == 0) {
        int parents[1];
        b = block_at(line);
        class_of(b, type);
        b = class_named(type);
        if (name[1] == 'u' && b >= 0) {
            type[0] = 0;
            if (parents_of(b, parents, 1)) {
                class_of(parents[0], type);
            }
        }
        return;
    }
    if (line == here && in_this_line(number, type, deep)) {
        return;
    }
    if (s == NULL) {
        for (int i = 0; i < word_count; i++) {
            if (words[i].of == number && number >= 0) {    /* clock, screen, file(...) */
                strcpy(type, name);
                return;
            }
        }
        given(name, type);
        return;
    }
    if (s->kind == S_CASE) {
        class_of(block_at(s->line), type);
    } else if (s->kind == S_CLASS) {
        strcpy(type, called ? name : "");
        b = class_named(name);
        if (!called && b >= 0 && blocks[b].kind == B_CHOICE) {
            strcpy(type, name);
        }
    } else {
        symbol_type(s, type, deep + 1);
        if (called && s->kind != S_FUN && s->kind != S_METHOD) {
            type[0] = 0;
        }
    }
}

/* The first value of an expression with everything that hangs on it: a.b(c)[d].e */
static void expression(const char *s, int line, char *type, int deep)
{
    struct piece own[SOME];
    char name[62];
    int count;
    int i = 0;
    type[0] = 0;
    if (deep > MOST_DEEP) {
        return;
    }
    count = cut(s) < SOME ? piece_count : SOME;
    memcpy(own, pieces, count * sizeof(struct piece));
    while (i < count && (same(s, &own[i], "not") || same(s, &own[i], "if") || own[i].kind == '-')) {
        if (same(s, &own[i], "if")) {                      /* if ... then this else that */
            while (i < count && !same(s, &own[i], "then")) {
                i++;
            }
        }
        i++;
    }
    if (i >= count) {
        return;
    }
    if (own[i].kind == '@') {
        char shown[TYPE_SIZE];
        expression(s + own[i].at + 1, line, shown, deep + 1);
        if (shown[0]) {
            snprintf(type, TYPE_SIZE, "pointer to %s", shown);
        }
        return;
    }
    if (own[i].kind == '"') {
        strcpy(type, "text");
        i++;
    } else if (own[i].kind == '0') {
        strcpy(type, "int");
        i++;
        if (i < count && own[i].kind == 'R') {
            strcpy(type, "list of int");
            return;
        }
    } else if (own[i].kind == '[') {
        int end = partner(own, count, i);
        strcpy(type, "list");
        if (i + 1 < end) {
            char item[TYPE_SIZE];
            int loop = 0;
            for (int k = i + 1; k < end; k++) {
                loop += same(s, &own[k], "for");
            }
            expression(s + own[i + 1].at, line, item, loop ? MOST_DEEP + 1 : deep + 1);
            if (strncmp(item, "list of ", 8) == 0 && own[i + 2].kind == 'R') {
                strcpy(item, "int");
            }
            if (item[0]) {
                snprintf(type, TYPE_SIZE, "list of %s", item);
            }
        }
        i = end + 1;
    } else if (own[i].kind == '{') {
        int end = partner(own, count, i);
        char from[TYPE_SIZE];
        char to[TYPE_SIZE];
        int is_map = 0;
        strcpy(type, "map");
        for (int k = i + 1; k < end; k++) {
            is_map += own[k].kind == ':';
        }
        if (!is_map && i + 1 < end) {
            expression(s + own[i + 1].at, line, from, deep + 1);
            snprintf(type, TYPE_SIZE, "set of %s", from);
        }
        for (int k = i + 1; k < end; k++) {
            if (own[k].kind == ':') {
                expression(s + own[i + 1].at, line, from, deep + 1);
                expression(s + own[k].at + 1, line, to, deep + 1);
                if (from[0] && to[0]) {
                    snprintf(type, TYPE_SIZE, "map of %s to %s", from, to);
                }
                break;
            }
        }
        i = end + 1;
    } else if (own[i].kind == '(') {
        expression(s + own[i].at + 1, line, type, deep + 1);
        i = partner(own, count, i) + 1;
    } else if (same(s, &own[i], "ask")) {
        strcpy(type, "text");
        return;
    } else if (own[i].kind == 'a' && own[i].length < 60) {
        int called = i + 1 < count && own[i + 1].kind == '(';
        strlcpy(name, s + own[i].at, own[i].length + 1);
        if (called) {                                      /* first(l) is l.first() */
            char first[TYPE_SIZE];
            int number = name_find(name, own[i].length);
            if (meaning(number, line) == NULL && i + 2 < count) {
                expression(s + own[i + 2].at, line, first, deep + 1);
                strcpy(type, first);
            }
        }
        name_type(name, called, line, type, deep);
        i++;
        if (i < count && same(s, &own[i], "of") && class_named(name) >= 0) {       /* Stack of int(...) */
            strcpy(type, name);
            while (i < count && own[i].kind != '(' || i && i < count && same(s, &own[i - 1], "of")) {
                i++;
            }
            called = i < count;
        }
        if (called) {
            i = partner(own, count, i) + 1;
        }
    }
    while (i < count) {
        if (own[i].kind == '?') {
            i++;
        } else if (own[i].kind == '[') {
            int end = partner(own, count, i);
            int range = 0;
            for (int k = i + 1; k < end; k++) {
                range += own[k].kind == 'R';
            }
            if (!range) {
                item_of(type);
            }
            i = end + 1;
        } else if (own[i].kind == '.' && i + 1 < count && own[i + 1].kind == 'a' && own[i + 1].length < 60) {
            int b = class_named(type);
            struct symbol *member = b >= 0 ? member_named(b, own[i + 1].name, 0) : NULL;
            strlcpy(name, s + own[i + 1].at, own[i + 1].length + 1);
            if (member) {
                symbol_type(member, type, deep + 1);
            } else if (strcmp(name, "text") == 0) {
                strcpy(type, "text");
            } else if (strcmp(name, "value") == 0 && strncmp(type, "pointer to ", 11) == 0) {
                item_of(type);
            } else {
                given(name, type);
            }
            i += 2;
            if (i < count && own[i].kind == '(') {
                i = partner(own, count, i) + 1;
            }
        } else {
            break;
        }
    }
}

/* `text` is the line up to the point, `from` where the expression in front of the point begins. */
void type_before(struct doc *d, int line, const char *text, int from, char *type)
{
    text_of = d;
    here = line;
    here_text = text;
    expression(text + from, line, type, 0);
    here_text = NULL;
}

/* The type of a symbol, asked from outside. */
void type_of_symbol(struct doc *d, struct symbol *s, char *type)
{
    text_of = d;
    here = -1;
    here_text = NULL;
    symbol_type(s, type, 0);
}
