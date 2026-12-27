/* token.c - cuts lines into tokens. */
#include "cc.h"

int in_directive;

/* What a character is. Names hold the kinds up to C_DIGIT. */
enum { C_LETTER = 1, C_DIGIT, C_BLANK, C_LINE, C_MARK, C_DOUBLE, C_QUOTE, C_SPLICE, C_OTHER };
static char kinds[128];

/* Marks of two characters, and what a third one makes of them. */
static const struct { char first; char second; char mark; char set; } doubles[] = {
    { '-', '>', P_ARROW, 0 },   { '+', '+', P_MORE, 0 },    { '-', '-', P_LESS, 0 },     { '=', '=', P_EQ, 0 },
    { '!', '=', P_NE, 0 },      { '<', '=', P_LE, 0 },      { '>', '=', P_GE, 0 },       { '&', '&', P_ANDAND, 0 },
    { '|', '|', P_OROR, 0 },    { '+', '=', P_ADD_SET, 0 }, { '-', '=', P_SUB_SET, 0 },  { '<', '<', P_SHL, P_SHL_SET },
    { '>', '>', P_SHR, P_SHR_SET }, { '*', '=', P_MUL_SET, 0 }, { '/', '=', P_DIV_SET, 0 }, { '%', '=', P_MOD_SET, 0 },
    { '&', '=', P_AND_SET, 0 }, { '|', '=', P_OR_SET, 0 },  { '^', '=', P_XOR_SET, 0 },  { '@', '=', P_MASK_SET, 0 },
    { '?', '?', P_SELECT, 0 },  { '#', '#', P_PASTE, 0 },   { 0, 0, 0, 0 }
};

static char *letters;                  /* the string being read */
static int most_letters;

void tokens_start(void)
{
    const char *p;
    memset(kinds, C_OTHER, sizeof(kinds));
    for (int c = 'a'; c <= 'z'; c++) {
        kinds[c] = C_LETTER;
        kinds[c - 32] = C_LETTER;
    }
    for (int c = '0'; c <= '9'; c++) {
        kinds[c] = C_DIGIT;
    }
    kinds['_'] = C_LETTER;
    for (p = "~;,.()[]{}:"; *p; p++) {
        kinds[*p] = C_MARK;
    }
    for (p = "+-*/%&|^!<>=?#@"; *p; p++) {
        kinds[*p] = C_DOUBLE;
    }
    for (p = " \t\r\f\v"; *p; p++) {
        kinds[*p] = C_BLANK;
    }
    kinds['\n'] = C_LINE;
    kinds['"'] = C_QUOTE;
    kinds['\''] = C_QUOTE;
    kinds['\\'] = C_SPLICE;
}

/* A backslash at the end of a line joins it with the next one. */
static int splice(char *p)
{
    p += p[1] == '\r' ? 2 : 1;
    if (*p != '\n') {
        return 0;
    }
    cursor = p;
    if (!next_line()) {
        cursor--;                      /* nothing follows: stay at the end */
    }
    return 1;
}

static void skip_comment(void)
{
    int start = line;
    char *p = cursor + 2;
    while (1) {
        if (*p == '*' && p[1] == '/') {
            cursor = p + 2;
            return;
        }
        if (*p == '\n') {
            cursor = p;
            if (!next_line()) {
                error(start, "this /* comment never ends; add */");
                return;
            }
            p = cursor;
            continue;
        }
        p++;
    }
}

/* Where the float ends that starts at p, or NULL when it is a whole number: a float has a point or an exponent. */
static char *float_end(char *p)
{
    char *q = NULL;
    if (*p == '0' && p[1] > 0 && p[1] < 128 && kinds[p[1]] == C_LETTER && p[1] != 'e' && p[1] != 'E') {
        return NULL;                   /* 0t, 0z or 0x */
    }
    while (isdigit(*p)) {
        p++;
    }
    if (*p == '.') {
        do {
            p++;
        } while (isdigit(*p));
        q = p;
    }
    if (*p == 'e' || *p == 'E') {
        char *digit = p[1] == '+' || p[1] == '-' ? p + 2 : p + 1;
        if (isdigit(*digit)) {
            q = p = digit;
        }
    }
    while (*p > 0 && *p < 128 && kinds[*p] <= C_DIGIT) {
        p++;
    }
    return q ? p : NULL;
}

static void read_float(struct token *t, char *stop)
{
    int length = stop - cursor;
    char *text = keep(length + 1);
    char *end;
    int last;
    strlcpy(text, cursor, length + 1);
    cursor = stop;
    t->kind = T_REAL;
    t->text = text;
    errno = 0;
    t->value = __fread(text, &end);
    last = tolower(*end);
    if (last == 'f' || last == 'l') {
        end++;
    }
    if (*end) {
        error(line, "'%s' is not a number", text);
        t->value = 0;
    } else if (errno) {
        error(line, "'%s' is too large for a float (at most 1.8e19)", text);
    }
}

static void read_number(struct token *t)
{
    char *start = cursor;
    char *p = start;
    char *end;
    int c = *p;
    int value = 0;
    int plain = 1;
    char *digits;
    int length;
    char *stop = float_end(p);
    if (stop) {
        read_float(t, stop);
        return;
    }
    if (c == '0' && (p[1] == 't' || p[1] == 'T') && (p[2] == '+' || p[2] == '-')) {
        /* 0t+-0 spells the digits as signs. Only a number that starts that way does, so 0t11-1 is a subtraction. */
        plain = 0;
        p += 2;
        while (*p == '+' || *p == '-' || *p == '0' || *p == '1' || *p == 't' || *p == 'T') {
            p++;
        }
    } else {
        while (c < 128 && kinds[c] <= C_DIGIT) {
            if (kinds[c] == C_DIGIT) {
                if (value > WORD_MAX / 10) {
                    plain = 0;
                }
                value = value * 10 + c - '0';
                if (value < 0) {
                    plain = 0;
                }
            } else {
                plain = 0;
            }
            c = *++p;
        }
    }
    cursor = p;
    t->kind = T_NUMBER;
    t->value = value;
    t->text = NULL;
    if (plain) {
        return;
    }
    length = p - start;
    digits = take(length + 1);
    strlcpy(digits, start, length + 1);
    t->text = strcpy(keep(length + 1), digits);
    if (!(digits[0] == '0' && kinds[digits[1]] == C_LETTER)) {
        while (length > 1 && (digits[length - 1] == 'l' || digits[length - 1] == 'L')) {
            length--;
        }
        if (digits[length - 1] == 'u' || digits[length - 1] == 'U') {
            error(line, "the suffix U is not available: balanced ternary has no unsigned numbers, every number already has its sign inside");
            while (length > 1 && kinds[digits[length - 1]] == C_LETTER) {
                length--;
            }
        }
        digits[length] = 0;
    }
    errno = 0;
    t->value = strtol(digits, &end, 0);
    if (*end || errno || length == 2 && kinds[digits[1]] == C_LETTER) {
        c = digits[1];
        t->value = 0;
        if (kinds[*end] == C_LETTER && !(digits[0] == '0' && kinds[c] == C_LETTER)) {
            error(line, "'%s' is not a number", (char *)t->text);
        } else {
            error(line, "'%s' is not a number that fits a word (at most 193710244), or it has a wrong digit", (char *)t->text);
        }
    }
}

/* The cursor is at the backslash. */
static int read_escape(void)
{
    int c = cursor[1];
    cursor += 2;
    switch (c) {
    case 'n':
        return 10;
    case 'r':
        return 13;
    case 't':
        return 9;
    case 'b':
        return 8;
    case 'a':
        return 7;
    case 'e':
        return 27;
    case 'f':
        return 12;
    case 'v':
        return 11;
    case '0':
        return 0;
    case '\\':
    case '"':
    case '\'':
    case '?':
        return c;
    case 'u':
        if (*cursor == '{') {
            char *p = cursor + 1;
            int value = 0;
            while (isxdigit(*p)) {
                value = value * 16 + (*p <= '9' ? *p - '0' : (toupper(*p) - 'A' + 10));
                p++;
            }
            if (*p == '}' && p > cursor + 1) {
                cursor = p + 1;
                return value;
            }
        }
        break;
    }
    if (c == '\n') {
        cursor--;
    }
    error(line, "unknown escape \\%c; use \\n \\r \\t \\b \\a \\e \\0 \\\\ \\\" \\' or \\u{2550}", c);
    return 0;
}

static void read_quoted(struct token *t)
{
    int quote = *cursor++;
    char *to = letters;
    int length;
    while (*cursor != quote) {
        int c = *cursor;
        if (c == '\n') {
            /* An apostrophe in text that #if removes must not stop the compilation, so this is no error yet. */
            t->kind = T_BAD;
            t->value = quote;
            return;
        }
        if (c == '\\') {
            if (splice(cursor)) {
                continue;
            }
            c = read_escape();
            if (c > TRYTE_MAX) {
                warn(line, "character U+%X does not fit a tryte (at most 9841)", c);
            }
        } else {
            cursor++;
        }
        if (to == letters + most_letters) {
            char *larger = get_memory(3 * most_letters + 243);
            length = to - letters;
            memcpy(larger, letters, length);
            free(letters);
            letters = larger;
            most_letters = 3 * most_letters + 243;
            to = letters + length;
        }
        *to++ = c;
    }
    cursor++;
    length = to - letters;
    if (quote == '"') {
        struct text *text = keep(sizeof(struct text) + length);
        text->length = length;
        memcpy(text->s, letters, length);
        text->s[length] = 0;
        t->kind = T_STRING;
        t->text = text;
        return;
    }
    if (length != 1) {
        error(line, "a character constant holds exactly one character; use \"...\" for text");
    }
    t->kind = T_CHARACTER;
    t->value = length ? letters[0] : 0;
}

/* The next token of the file. At the end of the file, or of the line in a directive, it is T_END. */
void read_token(struct token *t)
{
    char *p = cursor;
    int c;
    t->flags = 0;
    while (1) {
        c = *p;
        switch (c > 0 && c < 128 ? kinds[c] : C_OTHER) {
        case C_LETTER: {
            char *start = p;
            int hash = 0;
            do {
                hash += (hash << 3) + c;
                c = *++p;
            } while (c < 128 && c > 0 && kinds[c] <= C_DIGIT);
            cursor = p;
            t->kind = T_NAME;
            t->at = line;
            t->value = (int)find_name(start, p - start, hash);
            return;
        }
        case C_BLANK:
            p++;
            if (t->flags == 0) {
                t->flags = F_SPACE;
            }
            continue;
        case C_LINE:
            cursor = p;
            t->flags = F_LINE;
            if (in_directive || !next_line()) {
                t->kind = T_END;
                t->at = line;
                return;
            }
            p = cursor;
            continue;
        case C_MARK:
            t->kind = c;
            t->at = line;
            if (c == '.' && isdigit(p[1])) {
                cursor = p;
                read_number(t);
                return;
            }
            if (c == '.' && p[1] == '.' && p[2] == '.') {
                t->kind = P_ELLIPSIS;
                p += 2;
            }
            cursor = p + 1;
            return;
        case C_DIGIT:
            t->at = line;
            cursor = p;
            read_number(t);
            return;
        case C_QUOTE:
            t->at = line;
            cursor = p;
            read_quoted(t);
            return;
        case C_DOUBLE: {
            int second = p[1];
            if (c == '/' && second == '/') {
                while (*p != '\n') {
                    p++;
                }
                continue;
            }
            if (c == '/' && second == '*') {
                cursor = p;
                skip_comment();
                p = cursor;
                if (t->flags == 0) {
                    t->flags = F_SPACE;
                }
                continue;
            }
            t->kind = c;
            t->at = line;
            if (second < 128 && second > 0 && kinds[second] == C_DOUBLE) {
                for (int i = 0; doubles[i].first; i++) {
                    if (doubles[i].first == c && doubles[i].second == second) {
                        p++;
                        t->kind = doubles[i].mark;
                        if (p[1] == '=' && doubles[i].set) {
                            p++;
                            t->kind = doubles[i].set;
                        } else if (p[1] == '>' && t->kind == P_LE) {
                            p++;
                            t->kind = P_COMPARE;
                        }
                        break;
                    }
                }
            }
            cursor = p + 1;
            return;
        }
        case C_SPLICE:
            if (splice(p)) {
                p = cursor;
                if (t->flags == 0) {
                    t->flags = F_SPACE;
                }
                continue;
            }
            /* no break: a backslash means nothing here */
        case C_OTHER:
            t->kind = T_BAD;
            t->at = line;
            t->value = c;
            cursor = p + 1;
            return;
        }
    }
}

/* --- writing tokens --- */

char *mark_text(int mark)
{
    static char text[4];
    static const char *others[] = {
        "<=>", "...", "??", "->", "++", "--", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "##", "<<=", ">>=", "+=",
        "-=", "*=", "/=", "%=", "&=", "|=", "^=", "@="
    };
    if (mark >= P_COMPARE && mark < P_LAST) {
        return others[mark - P_COMPARE];
    }
    text[0] = mark;
    text[1] = 0;
    return text;
}

/* Copies text with backslashes where C needs them. */
static char *add_escaped(char *to, const char *from, int length, int quote)
{
    static const char escapes[] = "\nn\rr\tt\bb\aa\ee\\\\";
    for (int i = 0; i < length; i++) {
        int c = from[i];
        const char *e = c == quote ? "\"\"" : c ? strchr(escapes, c) : "00";
        if (c == quote) {
            *to++ = '\\';
            *to++ = c;
        } else if (e && c < 32 || c == '\\') {
            *to++ = '\\';
            *to++ = e[1];
        } else {
            *to++ = c;
        }
    }
    return to;
}

char *spelling(struct token *t)
{
    static char small[20];
    char *text;
    char *end;
    switch (t->kind) {
    case T_END:
        return "";
    case T_NAME:
        return ((struct name *)t->value)->text;
    case T_NUMBER:
        if (t->text) {
            return (char *)t->text;
        }
        sprintf(small, "%d", t->value);
        return small;
    case T_REAL:
        return (char *)t->text;
    case T_CHARACTER: {
        char c = t->value;
        small[0] = '\'';
        end = add_escaped(small + 1, &c, 1, '\'');
        *end++ = '\'';
        *end = 0;
        return small;
    }
    case T_STRING: {
        struct text *s = (struct text *)t->text;
        text = take(2 * s->length + 3);
        text[0] = '"';
        end = add_escaped(text + 1, s->s, s->length, '"');
        *end++ = '"';
        *end = 0;
        return text;
    }
    case T_BAD:
        small[0] = t->value;
        small[1] = 0;
        return small;
    }
    return mark_text(t->kind);
}
