/* token.c - cuts a line of BASIC into tokens: words, names, numbers, texts and signs. */
#include "basic.h"

struct token token;
char *source;
char *source_line;

static int beginning;                  /* the next word may be the first one of a statement */
static int sub_name;                   /* the last word was, and is no word of BASIC: perhaps the name of a SUB */

/* In the order of the K_ numbers. */
static const char *const keys[] = {
    "", "AND", "APPEND", "AS", "BEEP", "BRANCH", "CALL", "CASE", "CHAIN", "CHDIR", "CIRCLE", "CLEAR", "CLOSE", "CLS", "COLOR", "COMMON", "CONST",
    "CONT", "DATA", "DECLARE", "DEFDBL", "DEFINT", "DEFLNG", "DEFSNG", "DEFSTR", "DELETE", "DIM", "DO", "DRAW", "EDIT", "ELSE", "ELSEIF", "END", "ENDIF", "ENVIRON", "ERROR", "EXIT", "FILES", "FLIP", "FOR",
    "FUNCTION", "GET", "GOSUB", "GOTO", "IF", "INPUT", "IS", "KILL", "LET", "LINE", "LIST", "LOAD", "LOCATE", "LOOP", "LSET",
    "MKDIR", "MOD", "NAME", "NEGATIVE", "NEW", "NEXT", "NOT", "ON", "OPEN", "OPTION", "OR", "OUT", "OUTPUT", "PAINT", "PALETTE", "PLAY", "POKE", "POSITIVE",
    "PRINT", "PSET", "PUT", "RANDOMIZE", "READ", "REDIM", "REM", "RENUM", "RESET", "RESTORE", "RESUME", "RETURN", "RMDIR", "RSET", "RUN", "SAVE", "SCREEN",
    "SELECT", "SHARED", "SHELL", "SLEEP", "SOUND", "STATIC", "STEP", "STOP", "SUB", "SWAP", "SYSTEM", "THEN", "TO", "TROFF", "TRON", "TYPE",
    "UNTIL", "USING", "VIEW", "WEND", "WHILE", "WIDTH", "WINDOW", "WRITE", "XOR", "ZERO", NULL
};

/* The number of a word of BASIC, or 0. They are in the order of the alphabet, so we remember where each first letter
   begins and compare only a few of them. */
static int find_key(const char *word)
{
    static char first[27];
    int letter = word[0] - 'A';
    if (letter < 0 || letter > 25) {
        return 0;
    }
    if (first[0] == 0) {
        for (int i = K_ZERO; i > 0; i--) {
            first[keys[i][0] - 'A'] = i;
        }
    }
    for (int i = first[letter]; i > 0 && i <= K_ZERO && keys[i][0] == word[0]; i++) {
        if (strcmp(keys[i], word) == 0) {
            return i;
        }
    }
    return 0;
}

void token_begin(char *line)
{
    source = line;
    source_line = line;
    beginning = 1;
    next();
}

/* 0t+0- 0z1M 0x1F, and &T+0- &H1F &O17 &B101. As in Tern C, + and - are digits only when the first digit is one of them. */
static char *based_number(char *p, int *value)
{
    int kind = toupper(p[1]);
    char *end;
    if (kind == 'T') {
        int signs = p[2] == '+' || p[2] == '-';
        int n = 0;
        int trits = 0;
        p += 2;
        for (;; p++) {
            int c = *p;
            if (c == '0') {
                n = 3 * n;
            } else if (signs ? c == '+' : c == '1') {
                n = 3 * n + 1;
            } else if (signs ? c == '-' : c == 'T' || c == 't') {
                n = 3 * n - 1;
            } else {
                break;
            }
            trits++;
        }
        if (trits == 0 || trits > 18) {
            fail("A number in trits has 1 to 18 digits: 0t1T0 or 0t+-0");
        }
        *value = n;
        return p;
    }
    errno = 0;
    *value = *p == '&' ? strtol(p + 2, &end, kind == 'H' ? 16 : kind == 'B' ? 2 : 8) : strtol(p, &end, 0);
    if (errno) {
        fail("The number is too large");
    }
    return end;
}

/* 0t1T but not the 0TO of FOR I=0TO9, 0x1F but not the 0XOR of 0XOR 1 */
static int is_based(const char *p)
{
    int kind = toupper(p[1]);
    if (*p == '&') {
        return kind == 'B' && (p[2] == '0' || p[2] == '1') || kind == 'H' && isxdigit(p[2]) || kind == 'O' && p[2] >= '0' && p[2] <= '7'
            || kind == 'T' && p[2] && strchr("01Tt+-", p[2]);
    }
    int digit = p[0] == '0' ? p[2] : 0;
    return kind == 'T' && digit && strchr("01Tt+-", digit) || kind == 'X' && isxdigit(digit)
        || kind == 'Z' && isalnum(digit);
}

static void number_token(void)
{
    char *p = source;
    int point = 0;
    int digits = 0;
    int n = 0;
    token.kind = T_WHOLE;
    if (is_based(p)) {
        source = based_number(p, &token.whole);
        source += *source == '&';      /* &HFF& is fine, too */
        return;
    }
    while (isdigit(*p) || *p == '.' && !point) {
        if (*p == '.') {
            point = 1;
        } else {
            digits += digits || *p != '0';
            n = digits <= 8 ? n * 10 + *p - '0' : n;
        }
        p++;
    }
    if ((*p == 'E' || *p == 'e') && (isdigit(p[1]) || (p[1] == '-' || p[1] == '+') && isdigit(p[2]))) {
        point = 1;
    }
    if (point || digits > 8) {
        token.kind = T_REAL;
        source += real_parse(&token.real, source);
    } else {
        token.whole = n;
        source = p;
    }
    if (*source == '%' || *source == '&' || *source == '#' || *source == '!') {    /* 5% and 5# are fine, too */
        source++;
    }
}

/* These words came later than the first programs. They are words of BASIC only at the beginning of a statement, and not in
   "type = 5" or when a SUB has this name, so that old programs still run. */
static int is_young(void)
{
    switch (token.key) {
    case K_CHAIN:
    case K_CHDIR:
    case K_COMMON:
    case K_DRAW:
    case K_ENVIRON:
    case K_GET:
    case K_LSET:
    case K_MKDIR:
    case K_NAME:
    case K_OPTION:
    case K_PALETTE:
    case K_PLAY:
    case K_PUT:
    case K_RESET:
    case K_RMDIR:
    case K_RSET:
    case K_SHELL:
    case K_TYPE:
    case K_VIEW:
    case K_WINDOW:
    case K_WRITE:
        return 1;
    }
    return 0;
}

/* Old listings save every space they can: FOR I=1TO10STEP2, GOTO100, PRINT5. TO10 could be a name as well. It is one
   unless a TO makes sense in this place. Returns the length of the word of BASIC, or 0 when it is a name. */
static int glued(char *name, int after_value, int first)
{
    int length = 0;
    int digit;
    int key;
    int behind;
    while (name[length] && !isdigit(name[length])) {
        length++;
    }
    digit = name[length];
    if (digit == 0 || length < 2) {
        return 0;
    }
    behind = source[strspn(source, " ")];
    name[length] = 0;
    key = find_key(name);
    name[length] = digit;
    switch (key) {
    case K_GOTO: case K_GOSUB: case K_THEN:
        return length;
    case K_TO: case K_STEP: case K_ELSE: case K_AND: case K_OR: case K_XOR: case K_MOD:
        return after_value ? length : 0;
    case K_PRINT: case K_DATA: case K_RESTORE: case K_IF: case K_ON:       /* but DATA1: is a label */
        return first && behind != '=' && behind != '(' && (behind != ':' || key == K_PRINT) ? length : 0;
    }
    return 0;
}

static void word_token(void)
{
    int length = 0;
    int after_value = !beginning && !sub_name && (token.kind == T_WHOLE || token.kind == T_REAL || token.kind == T_STRING
                                                  || token.kind == T_NAME || token.kind == T_SIGN && token.key == ')');
    int first = beginning;
    int digits = 0;
    int dotted = token.kind == T_SIGN && token.key == '.';                /* the field behind PEOPLE(3) */
    for (;;) {
        int c = *source;
        if (c >= 'a' && c <= 'z') {
            c -= 'a' - 'A';
        } else if (c >= '0' && c <= '9') {
            digits = 1;
        } else if (c > 127 && isalpha(c)) {
            c = toupper(c);
        } else if (c == '.' && (isalpha(source[1]) || source[1] == '_') && length) {
            dotted = 1;                /* a field of a record */
        } else if (!(c >= 'A' && c <= 'Z') && c != '_') {
            break;
        }
        if (length < NAME_MAX - 2) {
            token.name[length++] = c;
        }
        source++;
    }
    token.type = REAL;
    token.bare = 0;
    if (*source == '$' || *source == '%' || *source == '&') {
        token.type = *source == '$' ? TEXT : WHOLE;
        token.name[length++] = *source++;
    } else if (*source == '!' || *source == '#') {
        source++;
    } else {
        token.bare = 1;
    }
    token.name[length] = 0;
    token.kind = T_NAME;
    sub_name = first;
    if (token.type != REAL || dotted) {
        return;
    }
    length = digits ? glued(token.name, after_value, first) : 0;
    if (length) {
        token.name[length] = 0;
        source = token.start + length;
    }
    token.key = find_key(token.name);
    if (token.key && is_young() && (!first || *behind_brackets(source) == '=' || find_routine(token.name))) {
        token.key = 0;
    }
    if (token.key) {
        token.kind = T_KEY;
        sub_name = 0;
        beginning = token.key == K_THEN || token.key == K_ELSE;
    }
}

void next(void)
{
    int c;
    while (*source == ' ' || *source == '\t') {
        source++;
    }
    token.start = source;
    c = *source;
    if (c == 0 || c == '\'') {
        token.kind = T_END;
        return;
    }
    if (isalpha(c) || c == '_') {
        word_token();
        if (token.kind == T_NAME) {
            beginning = 0;
        }
        if (token.kind == T_KEY && token.key == K_REM) {
            token.kind = T_END;
        }
        return;
    }
    beginning = c == ':';
    sub_name = 0;
    if (isdigit(c) || c == '.' && isdigit(source[1]) || c == '&' && is_based(source)) {
        number_token();
        return;
    }
    if (c == '"') {
        token.start = ++source;
        while (*source && *source != '"') {
            source++;
        }
        token.length = source - token.start;
        token.kind = T_STRING;
        if (*source) {
            source++;
        }
        return;
    }
    token.kind = T_SIGN;
    token.key = c;
    source++;
    if (c == '<' && *source == '=' || c == '=' && *source == '<') {
        token.key = S_LE;
        source++;
    } else if (c == '>' && *source == '=' || c == '=' && *source == '>') {
        token.key = S_GE;
        source++;
    } else if (c == '<' && *source == '>') {
        token.key = S_NE;
        source++;
    } else if (c == '?') {
        token.kind = T_KEY;
        token.key = K_PRINT;
    }
}

int is_key(int key)
{
    return token.kind == T_KEY && token.key == key;
}

int is_sign(int sign)
{
    return token.kind == T_SIGN && token.key == sign;
}

int take_key(int key)
{
    if (!is_key(key)) {
        return 0;
    }
    next();
    return 1;
}

int take_sign(int sign)
{
    if (!is_sign(sign)) {
        return 0;
    }
    next();
    return 1;
}

void need_key(int key, const char *name)
{
    if (!take_key(key)) {
        failf("I expected the word %s here", name);
    }
}

void need_sign(int sign)
{
    if (!take_sign(sign)) {
        failf("I expected %c here", sign);
    }
}

int at_end(void)
{
    return token.kind == T_END || is_sign(':') || is_key(K_ELSE);
}

/* A number that a user, a file or a DATA line has given. Returns how many characters belong to it. */
int read_number(const char *text, union cell *value, int type)
{
    const char *p = text;
    int negative = 0;
    int whole;
    int used;
    while (*p == ' ' || *p == '\t') {
        p++;
    }
    if (is_based(p + (*p == '-' || *p == '+'))) {
        negative = *p == '-';
        p += *p == '-' || *p == '+';
        p = based_number((char *)p, &whole);
        whole = negative ? -whole : whole;
        if (type == REAL) {
            real_from(&value->real, whole);
        } else {
            value->whole = whole;
        }
        return p - text;
    }
    used = real_parse(&value->real, p);
    if (used == 0) {
        return 0;
    }
    if (type == WHOLE) {
        value->whole = real_whole(&value->real);
    }
    return p + used - text;
}

/* The number in CONST name = 20, for STRING * name. That is wanted before the constants are translated, so we look for the
   line. A constant that is worked out is not found. When there are several, the last one above this line counts. 0: none */
int constant_number(const char *name)
{
    struct token kept = token;
    char *kept_source = source;
    char *kept_line = source_line;
    int length = strlen(name);
    int found = 0;
    if (strchr("%&!#", name[length - 1])) {
        length--;
    }
    for (int i = 0; i < line_count && (i <= compile_line || !found); i++) {
        int inside = 0;
        if (stristr(lines[i].text, "CONST") == NULL) {
            continue;
        }
        for (token_begin(lines[i].text); token.kind != T_END; next()) {
            inside = token.kind == T_KEY ? token.key == K_CONST : inside && !is_sign(':');
            if (inside && token.kind == T_NAME && token.type != TEXT && strncmp(token.name, name, length) == 0
                && (token.name[length] == 0 || token.name[length] == '%' || token.name[length] == '&')) {
                next();
                if (take_sign('=') && token.kind == T_WHOLE) {
                    found = token.whole;
                }
            }
        }
    }
    token = kept;
    source = kept_source;
    source_line = kept_line;
    beginning = 0;
    return found;
}
