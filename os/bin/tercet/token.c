/* token.c - cuts the text into words, numbers and signs. The end of a line ends a statement; its left edge means nothing. */
#include "tct.h"

struct token tk;

static char *p;                        /* the next character */
static int file;
static int line;
static int depth;                      /* open brackets: lines do not end inside */
static char *line_start;
static int sign_ends;                  /* see next_or_line() */

/* What a character is. */
enum { C_OTHER, C_LETTER, C_DIGIT, C_BLANK };
static char kinds[128];

#define SLOTS 243
static struct name *names[SLOTS];

static const char *const words[] = {
    "let", "var", "live", "fun", "class", "role", "new", "prop", "hidden", "self", "super", "if", "elif", "maybe", "else",
    "match", "while", "for", "in", "is", "with", "break", "continue", "return", "yield", "try", "catch", "always", "fail", "assert",
    "say", "write", "ask", "and", "or", "not", "yes", "no", "nothing", "use", "fn", "then", "end", "do", "where"
};

/* The signs, longest first where one begins like another. In the order of nothing: each has its K_. */
static const struct { char text[4]; char kind; } signs[] = {
    { "<=>", K_COMPARE }, { "<<<", K_ROL }, { "//=", K_IDIV_SET }, { "->", K_ARROW }, { "+=", K_ADD_SET }, { "-=", K_SUB_SET },
    { "*=", K_MUL_SET }, { "/=", K_DIV_SET }, { "%=", K_MOD_SET }, { "**", K_POWER }, { "//", K_IDIV }, { "<>", K_NE },
    { "<=", K_LE }, { ">=", K_GE }, { "<<", K_SHL }, { ">>", K_SHR }, { "..", K_RANGE }, { "??", K_ELSEWISE }, { "?.", K_SAFE }, { "|>", K_PIPE }, { "(", K_LEFT },
    { ")", K_RIGHT }, { "[", K_OPEN }, { "]", K_CLOSE }, { "{", K_BRACE }, { "}", K_UNBRACE }, { ",", K_COMMA }, { ".", K_DOT },
    { ":", K_COLON }, { "?", K_QUESTION }, { "=", K_SET }, { "<", K_LT }, { ">", K_GT }, { "&", K_MIN }, { "|", K_MAX },
    { "^", K_SUM }, { "@", K_MASK }, { "+", K_PLUS }, { "-", K_MINUS }, { "*", K_STAR }, { "/", K_SLASH }, { "%", K_MOD },
    { "~", K_INVERT }, { "", 0 }
};
static char first_sign[128];           /* where the signs that begin with this character start, plus 1 */

struct name *name_from(const char *text, int length)
{
    int sum = length;
    struct name *n;
    struct name **slot;
    for (int i = 0; i < length; i++) {
        sum = 3 * sum + text[i];
    }
    slot = &names[(sum @ 0t11111) + 121];
    for (n = *slot; n; n = n->next) {
        if (n->length == length && memcmp(n->text, text, length) == 0) {
            return n;
        }
    }
    n = get(sizeof(struct name) + length);
    n->length = length;
    memcpy(n->text, text, length);
    n->next = *slot;
    *slot = n;
    return n;
}

struct name *name_of(const char *text)
{
    return name_from(text, strlen(text));
}

struct name *near_known(struct name *name, int (*nearly)(struct name *a, struct name *b))
{
    for (int i = 0; i < SLOTS; i++) {
        for (struct name *n = names[i]; n; n = n->next) {
            if (n != name && (n->sym || builtin(n)) && (*nearly)(name, n)) {
                return n;
            }
        }
    }
    return NULL;
}

void tokens_start(void)
{
    for (int c = 'a'; c <= 'z'; c++) {
        kinds[c] = C_LETTER;
        kinds[c - 32] = C_LETTER;
    }
    for (int c = '0'; c <= '9'; c++) {
        kinds[c] = C_DIGIT;
    }
    kinds['_'] = C_LETTER;
    kinds[' '] = C_BLANK;
    kinds['\r'] = C_BLANK;
    kinds['\t'] = C_BLANK;
    for (int i = 0; i < sizeof(words) / sizeof(words[0]); i++) {
        name_of(words[i])->key = K_LET + i;
    }
    for (int i = sizeof(signs) / sizeof(signs[0]) - 2; i >= 0; i--) {
        first_sign[signs[i].text[0]] = i + 1;
    }
}

const char *token_name(int kind)
{
    switch (kind) {
    case K_END: return "the end of the file";
    case K_NEWLINE: return "the end of the line";
    case K_NAME: return "a name";
    case K_INT: case K_REAL: case K_DECIMAL: return "a number";
    case K_TEXT: return "a text";
    case K_PATTERN: return "a trit pattern";
    }
    if (kind >= K_LET && kind <= K_WHERE) {
        return words[kind - K_LET];
    }
    for (int i = 0; signs[i].kind; i++) {
        if (signs[i].kind == kind) {
            return signs[i].text;
        }
    }
    return "?";
}

const char *found(void)
{
    static char text[60];
    if (tk.kind == K_NAME || tk.kind == K_INT || tk.kind == K_REAL || tk.kind == K_DECIMAL) {
        int length = tk.length < 40 ? tk.length : 40;
        text[0] = '\'';
        memcpy(text + 1, tk.text, length);
        strcpy(text + 1 + length, "'");
        return text;
    }
    if (tk.kind <= K_PATTERN) {
        return token_name(tk.kind);
    }
    sprintf(text, "'%s'", token_name(tk.kind));
    return text;
}

/* --- numbers --- */

static void number_error(const char *text)
{
    tk.at = AT(file, line);
    fail("%s", text);
}

static int digit_of(int c, int base)
{
    if (base == 27) {
        if (c >= 'a' && c <= 'z') {
            c -= 32;
        }
        if (c == 'M' || c == 'N') {
            return c - 'Z';            /* -13 and -12; there is no O, which looks like a 0 */
        }
        return c >= 'P' && c <= 'Z' ? c - 'Z' - 1 : c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'D' ? c - 'A' + 10 : 99;
    }
    return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : 99;
}

/* 0t: trits, or a pattern of them. */
static void trits(void)
{
    char *start = p;
    int value = 0;
    int count = 0;
    int signs_too = *p == '+' || *p == '-';
    for (char *q = p; ; q++) {
        if (*q == '?' || *q == '*' && q == p || *q == '{') {
            /* A pattern reaches to the last sign that can belong to one. */
            while (*p == '*' && p == start || *p == '?' || *p == '+' || *p == '-' || *p == '0' || *p == '1' || *p == 'T' || *p == '{') {
                if (*p == '{') {
                    while (*p != '}' && *p != '\n') {
                        p++;
                    }
                    if (*p == '\n') {
                        number_error("a { in this pattern has no }");
                    }
                }
                p++;
            }
            tk.kind = K_PATTERN;
            tk.text = start;
            tk.length = p - start;
            return;
        }
        if (*q != '0' && *q != '1' && *q != 'T' && *q != '+' && *q != '-') {
            break;
        }
    }
    /* 0t0+- is one number, but 0t0+x and 0t0+(x) are sums, and so is 0t01+1. */
    if (*p == '0') {
        char *q = p;
        while (*q == '0' || *q == '+' || *q == '-') {
            q++;
        }
        signs_too = !isalnum(*q) && *q != '_' && *q != '(' && *q != '"';
    }
    for (;; p++) {
        int c = *p;
        int one;
        if (c == '1' || c == '+' && signs_too) {
            one = 1;
        } else if (c == 'T' || c == '-' && signs_too) {
            one = -1;
        } else if (c == '0') {
            one = 0;
        } else if (c == '_' && count) {
            continue;
        } else {
            break;
        }
        if (value || one) {
            count++;
        } else if (count == 0) {
            count = 1;
            continue;
        }
        value = 3 * value + one;
    }
    if (count == 0) {
        number_error("0t needs trits behind it: 0t+0- or 0t10T");
    }
    if (count > 19) {
        number_error("a number has 18 trits, and this one has more");
    }
    tk.kind = K_INT;
    tk.value = value;
}

static void other_base(int base)
{
    int value = 0;
    int count = 0;
    int digits = 0;
    for (;; p++) {
        int digit = *p == '_' ? 98 : digit_of(*p, base);
        if (digit == 98) {
            continue;
        }
        if (digit == 99) {
            break;
        }
        count++;
        digits += value || digit;
        if (base == 16 && value > (193710244 - digit) / 16 || base == 27 && digits > 6) {
            number_error("this number is too large: an int goes to 193710244, and a big has no end: big(\"...\")");
        }
        value = value * base + digit;
    }
    if (count == 0) {
        number_error(base == 16 ? "0x needs digits behind it: 0x2A" : "0z needs digits behind it: 0z1A");
    }
    tk.kind = K_INT;
    tk.value = value;
}

/* The digits of a decimal, three trits each: eight in front of the point and four behind it. */
static void decimal(char *from, char *end)
{
    int digits[12];
    int count = 0;
    int behind = -1;
    memset(digits, 0, sizeof(digits));
    for (char *q = from; q < end; q++) {
        if (*q == '.') {
            behind = 0;
        } else if (*q != '_') {
            if (behind >= 0) {
                if (behind == 4) {
                    number_error("a decimal has four digits behind the point");
                }
                digits[8 + behind++] = *q - '0';
            } else if (count || *q != '0') {
                if (count == 8) {
                    number_error("a decimal has eight digits in front of the point");
                }
                count++;
                memmove(digits, digits + 1, 14);
                digits[7] = *q - '0';
            }
        }
    }
    tk.value = 0;
    tk.high = 0;
    for (int i = 0; i < 6; i++) {
        tk.high = tk.high * 27 + digits[i];
        tk.value = tk.value * 27 + digits[6 + i];
    }
    tk.kind = K_DECIMAL;
}

static void number(void)
{
    char *start = p;
    int value = 0;
    int large = 0;
    int is_real = 0;
    if (*p == '0') {
        if (p[1] == 't') {
            p += 2;
            trits();
            return;
        }
        if (p[1] == 'z' || p[1] == 'x') {
            p += 2;
            other_base(p[-1] == 'z' ? 27 : 16);
            return;
        }
    }
    while (kinds[*p] == C_DIGIT || *p == '_') {
        if (*p != '_') {
            int digit = *p - '0';
            if (value > (193710244 - digit) / 10) {
                large = 1;
            } else {
                value = 10 * value + digit;
            }
        }
        p++;
    }
    if (*p == '.' && p[1] >= '0' && p[1] <= '9') {
        is_real = 1;
        p++;
        while (*p >= '0' && *p <= '9') {
            p++;
        }
    }
    if (*p == 'd' && !(p[1] < 128 && (kinds[p[1]] == C_LETTER || kinds[p[1]] == C_DIGIT))) {
        decimal(start, p);
        p++;
        return;
    }
    if (*p == 'e' || *p == 'E') {
        char *q = p + 1;
        if (*q == '+' || *q == '-') {
            q++;
        }
        if (*q >= '0' && *q <= '9') {
            is_real = 1;
            while (*q >= '0' && *q <= '9') {
                q++;
            }
            p = q;
        }
    }
    if (*p < 128 && kinds[*p] == C_LETTER) {
        number_error("a name cannot begin with a digit");
    }
    if (is_real) {
        char text[60];
        char *to = text;
        float f;
        for (char *q = start; q < p && to < text + 58; q++) {
            if (*q != '_') {
                *to++ = *q;
            }
        }
        *to = 0;
        errno = 0;
        f = strtod(text, NULL);
        if (errno) {
            number_error("this number is too large: a real goes to 1.8e19");
        }
        tk.kind = K_REAL;
        tk.value = *(int *)&f;
        return;
    }
    if (large) {
        number_error("this number is too large: an int goes to 193710244, and a big has no end: big(\"...\")");
    }
    tk.kind = K_INT;
    tk.value = value;
}

/* --- lines --- */

/* Operators, commas and = at the end of a line: the next one belongs to it. */
static int goes_on(void)
{
    if (sign_ends) {
        return 0;                      /* - and + are arms of match */
    }
    return tk.kind >= K_SET && tk.kind <= K_INVERT || tk.kind == K_COMMA || tk.kind == K_PIPE || tk.kind == K_AND || tk.kind == K_OR
        || tk.kind == K_NOT;
}

static void blanks(void)
{
    while (*p == ' ' || *p == '\t' || *p == '\r') {
        p++;
    }
}

void next(void)
{
    int c;
    int glued = tk.tight;
    int before = tk.kind;
    tk.name = NULL;
    tk.tight = 0;
again:
    blanks();
    c = *p;
    tk.at = AT(file, line);
    tk.text = p;
    if (c == '#') {
        while (*p != '\n') {
            p++;
        }
        c = '\n';
    }
    if (c == '\n') {
        int ends = !depth && before != K_NEWLINE && !goes_on();
        p++;
        glued = 0;
        line += *p != 0;
        line_start = p;
        if (!ends) {
            goto again;
        }
        tk.kind = K_NEWLINE;
        tk.length = 0;
        return;
    }
    tk.glued = glued;
    if (c == 0) {
        tk.kind = K_END;
        return;
    }
    tk.kind = K_BROKEN;                /* until it is known */
    if (c >= 128 || c < 0) {
        char text[2];
        text[0] = c;
        text[1] = 0;
        p++;
        fail("the character %s has no meaning here; names have the letters a to z, digits and _", text);
    }
    if (kinds[c] == C_LETTER) {
        do {
            p++;
        } while (*p > 0 && *p < 128 && (kinds[*p] == C_LETTER || kinds[*p] == C_DIGIT));
        tk.length = p - tk.text;
        tk.name = name_from(tk.text, tk.length);
        tk.kind = tk.name->key ? tk.name->key : K_NAME;
        if (tk.length > 60) {
            fail("a name can have 60 characters, and this one has %d", tk.length);
        }
    } else if (kinds[c] == C_DIGIT) {
        char *start = p;
        number();
        if (tk.kind != K_PATTERN) {
            tk.text = start;
            tk.length = p - start;
        }
    } else if (c == '"') {
        p++;
        tk.text = p;
        tk.kind = K_TEXT;
    } else {
        int i = first_sign[c];
        if (i == 0) {
            char text[2];
            text[0] = c;
            text[1] = 0;
            p++;
            fail(c == '\'' ? "a text stands in double quotes: \"like this\"" : c == ';' ? "no ; is needed: each statement has its own line"
                 : c == '!' ? "! has no meaning here; different is <>, and the opposite of yes is not" : "the character %s has no meaning here", text);
        }
        for (i--; ; i++) {
            const char *s = signs[i].text;
            if (s[0] == c && (s[1] == 0 || s[1] == p[1] && (s[2] == 0 || s[2] == p[2]))) {
                break;
            }
        }
        tk.kind = signs[i].kind;
        p += strlen(signs[i].text);
        tk.length = p - tk.text;
        if (c == '=' && *p == '=') {
            fail("to compare, write one =");
        }
    }
    tk.tight = *p != ' ' && *p != '\n' && *p != '\r' && *p != '\t';
}

void next_or_line(void)
{
    sign_ends = 1;
    next();
    sign_ends = 0;
}

int took(int kind)
{
    if (tk.kind != kind) {
        return 0;
    }
    next();
    return 1;
}

void need(int kind, const char *where)
{
    if (tk.kind != kind) {
        fail(kind <= K_PATTERN ? "%s is needed %s, found %s" : "'%s' is needed %s, found %s", token_name(kind), where, found());
    }
    next();
}

int following(void)
{
    char *q = p;
    while (*q == ' ' || *q == '\t') {
        q++;
    }
    return *q;
}

/* Words such as `table` and `every` are only special where a name or a number follows; everywhere else they are names. */
int word(const char *text)
{
    int c;
    if (tk.kind != K_NAME || strcmp(tk.name->text, text) != 0) {
        return 0;
    }
    c = following();
    return c == 0 || c > 0 && c < 128 && (kinds[c] == C_LETTER || kinds[c] == C_DIGIT || c == '"' || c == '\n' || c == '#' || c == '\r');
}

void deeper(int by)
{
    depth += by;
}

/* Looks for a word or for = in the rest of this line, outside of texts and brackets. K_DO counts only as the last word, and
   something_behind asks for more behind it than a comment. */
int line_has(int kind, int something_behind)
{
    const char *what = token_name(kind);
    int length = strlen(what);
    int inside = 0;
    char *q;
    for (q = kind == K_DO ? p : line_start; *q != '\n' && *q != '#'; q++) {
        if (*q == '"') {
            for (q++; *q != '"' && *q != '\n'; q++) {
                if (*q == '\\') {
                    q++;
                }
            }
            if (*q == '\n') {
                return 0;
            }
        } else if (*q == '(' || *q == '[') {
            inside++;
        } else if (*q == ')' || *q == ']') {
            inside--;
        } else if ((inside <= 0 || kind == K_DO) && memcmp(q, what, length) == 0
                   && (kind == K_SET || q == line_start || !isalnum(q[-1]) && q[-1] != '_') && !isalnum(q[length]) && q[length] != '_') {
            char *behind = q + length;
            while (*behind == ' ' || *behind == '\t' || *behind == '\r') {
                behind++;
            }
            if (kind == K_SET && (q[1] == '(' || q[1] == '>' || q > line_start && strchr("<>", q[-1]))) {
                continue;                  /* fun =(other), and other signs with = in them */
            }
            if ((*behind != '\n' && *behind != '#') == something_behind) {
                return 1;
            }
        }
    }
    return 0;
}

/* On to the next line, unless this one is over already. */
void skip_line(void)
{
    depth = 0;
    sign_ends = 0;
    if (tk.kind != K_NEWLINE && tk.kind != K_END) {
        while (*p != '\n') {
            p++;
        }
        tk.kind = K_BROKEN;
        next();
    }
    if (tk.kind == K_NEWLINE) {
        next();
    }
}

int no_brackets(void)
{
    int kept = depth;
    depth = 0;
    return kept;
}

void brackets(int kept)
{
    depth = kept;
}

char *text_place(void)
{
    return p;
}

void continue_at(char *place)
{
    p = place;
}

void open_file(int number)
{
    file = number;
    p = file_text[number];
    line_start = p;
    line = 1;
    depth = 0;
    tk.kind = K_NEWLINE;               /* so empty lines at the beginning are skipped */
}
