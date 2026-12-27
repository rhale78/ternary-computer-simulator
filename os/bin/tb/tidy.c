/* tidy.c - writes a line the way it is usually written: words of BASIC in capitals, a space around = and + and behind a
   comma. Names stay as they were typed, and so do spaces that are there already, because they may line things up. */
#include "../basic/basic.h"
#include "engine.h"

static char *to;                       /* where the next character goes */
static char *limit;

static void put(const char *text, int count)
{
    if (to + count > limit) {
        fail("This line would become too long");
    }
    memcpy(to, text, count);
    to += count;
}

static int is_comparison(void)
{
    return token.kind == T_SIGN && (token.key == '=' || token.key == '<' || token.key == '>' || token.key >= S_LE);
}

/* What a token means for the spaces next to it */
enum { P_START, P_WORD, P_NAME, P_VALUE, P_OPEN, P_CLOSE, P_COMMA, P_COLON, P_BINARY, P_UNARY, P_OTHER };

static int before;                     /* what the last token was */
static int corners;                    /* LINE (1, 1)-(2, 2) and DEFINT A-Z: the - is no arithmetic */

static int kind_of_token(void)
{
    switch (token.kind) {
    case T_KEY:
        return P_WORD;
    case T_NAME:
        return P_NAME;
    case T_SIGN:
        break;
    default:
        return P_VALUE;
    }
    switch (token.key) {
    case '(':
        return P_OPEN;
    case ')':
        return P_CLOSE;
    case ',':
    case ';':
        return P_COMMA;
    case ':':
        return P_COLON;
    case '+':
    case '-':
        if (before != P_NAME && before != P_VALUE && before != P_CLOSE) {
            return P_UNARY;
        }
        return corners ? P_OTHER : P_BINARY;
    case '*':
        return before == P_WORD || before == P_COMMA ? P_OTHER : P_BINARY;
    case '/':
    case '\\':
        return P_BINARY;
    }
    return is_comparison() ? P_BINARY : P_OTHER;
}

static int needs_space(int now)
{
    if (before == P_START || before == P_OPEN || before == P_UNARY || now == P_CLOSE || now == P_COLON || now == P_COMMA) {
        return 0;
    }
    if (before == P_COMMA || before == P_COLON || before == P_BINARY || now == P_BINARY || before == P_WORD || now == P_WORD) {
        return 1;
    }
    return 0;
}

static int is_type_word(void)
{
    static const char *const words[] = { "SINGLE", "DOUBLE", "INTEGER", "LONG", "STRING", "TRIT" };
    for (int i = 0; i < 6; i++) {
        if (is_word(words[i])) {
            return 1;
        }
    }
    return 0;
}

/* END TYPE, FOR RANDOM, FOR BINARY and OPTION BASE: words that mean something only here */
static int is_second_word(int after)
{
    return after == K_END && is_word("TYPE") || after == K_FOR && (is_word("RANDOM") || is_word("BINARY"))
        || after == K_OPTION && is_word("BASE");
}

static char *tidy_line;

/* A word of BASIC as the name of a field: "name AS STRING * 20" in a TYPE, p(3).name */
static int is_field(int first)
{
    return first && strnicmp(source + strspn(source, " \t"), "AS ", 3) == 0;
}

static void tidy(void)
{
    char *end = tidy_line;             /* of the last token */
    int after_as = 0;
    int after = 0;                     /* the word before */
    int first = 1;
    before = P_START;
    corners = 0;
    for (token_begin(tidy_line); token.kind != T_END; next()) {
        char *start = token.start - (token.kind == T_STRING);
        int count = source - start;
        int kind = kind_of_token();
        put(end, start - end);         /* the spaces that are there */
        if (start == end && needs_space(kind)) {
            put(" ", 1);
        }
        if (token.kind == T_KEY && *start == '?') {
            put("PRINT", 5);
        } else {
            char *text = to;
            put(start, count);
            if (token.kind == T_KEY && !is_field(first) || token.kind == T_NAME && (is_function(token.name)
                || after_as && is_type_word() || is_second_word(after))) {
                while (text < to) {
                    *text = toupper(*text);
                    text++;
                }
            }
        }
        if (first) {
            corners = token.kind == T_KEY && (token.key == K_LINE || is_default_types());
        }
        first = kind == P_COLON || is_key(K_THEN) || is_key(K_ELSE);
        after_as = is_key(K_AS);
        after = token.kind == T_KEY ? token.key : 0;
        before = kind;
        end = source;
        if (is_key(K_DATA)) {
            break;
        }
    }
    if (token.kind == T_END && *token.start && *token.start != '\'') {     /* REM */
        put(end, token.start - end);
        put("REM", 3);
        end = token.start + 3;
    }
    put(end, strlen(end));
    *to = 0;
}

int engine_tidy(const char *line, char *result)
{
    static char copy[LINE_MOST + 1];
    strlcpy(copy, line, sizeof(copy));
    tidy_line = copy;
    to = result;
    limit = result + LINE_MOST;
    return attempt(tidy) == 0 && strcmp(copy, result) != 0;
}

int engine_header(const char *line, char *name)
{
    int kind = 0;
    int ending = 0;
    int length;
    line += strspn(line, " \t0123456789");
    if (strnicmp(line, "END ", 4) == 0) {
        ending = 1;
        line += 4 + strspn(line + 4, " ");
    }
    if (strnicmp(line, "SUB", 3) == 0) {
        kind = 1;
        line += 3;
    } else if (strnicmp(line, "FUNCTION", 8) == 0) {
        kind = 2;
        line += 8;
    }
    if (kind == 0 || isalnum(*line) || *line == '_' || *line == '$' || *line == '%') {
        return 0;
    }
    if (ending) {
        return -1;
    }
    line += strspn(line, " \t");
    length = 0;
    while (isalnum(line[length]) || line[length] == '_' || line[length] == '$' || line[length] == '%' || line[length] == '&') {
        if (length < NAME_ROOM - 1) {
            name[length] = line[length];
        }
        length++;
    }
    if (length == 0 || line[length + strspn(line + length, " ")] == '=') {
        return 0;
    }
    name[length < NAME_ROOM ? length : NAME_ROOM - 1] = 0;
    return kind;
}
