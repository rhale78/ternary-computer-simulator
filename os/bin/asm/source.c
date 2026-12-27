/* source.c - reading and tokens.
   A file is read in pieces of nine sectors. Only whole lines are looked at; the start of a line that is cut off at the
   end of a piece moves to the front before the next piece is read. So the token reader never has to ask whether there
   is more: every line in the buffer ends with a newline. */
#include "asm.h"

#define PIECE 6561

struct reader {
    char *buffer;                      /* NULL for text in memory */
    char *data_end;                    /* what was read, including a cut-off line; the start for text in memory */
    char *lines_end;                   /* behind the last whole line */
    int  room;                         /* trytes in the buffer */
    int  handle;                       /* -1 when all is read */
    int  started;                      /* the cursor stands in a line */
};

int token;
char *token_start;
struct name *token_name;
int token_number;
int token_real;
struct list *wide_text;
int string_length;
char *string_text;
char *cursor;
int line;
int file;
int at_line;
int at_file;
int overridden;
struct macro *in_macro;
struct list files;

static struct reader now;
static int most_letters;               /* room in string_text */

/* What a character is. Names hold the kinds up to C_DIGIT. */
#define C_NAME  1
#define C_DIGIT 2
#define C_BLANK 3
#define C_MARK  4
#define C_END   5
#define C_OTHER 6
static char kinds[128];
#define KIND(c) ((c) > 0 && (c) < 128 ? kinds[c] : C_OTHER)

/* --- memory --- */

void *get_memory(int size)
{
    void *p = malloc(size);
    if (p == NULL) {
        /* Without memory printf has no buffer to print into. */
        static const char message[] = "ASM: There is not enough memory. Close other programs or make the program smaller.\n";
        fflush(stdout);
        dos_write(1, message, sizeof(message) - 1);
        drop_output();
        exit(EXIT_FAILURE);
    }
    return p;
}

/* Many small things without the cost of malloc. */
void *keep(int size)
{
    static char *next;
    static int left;
    char *p;
    if (left < size) {
        left = size > 4374 ? size : 4374;
        next = get_memory(left);
    }
    p = next;
    next += size;
    left -= size;
    return p;
}

void list_start(struct list *list, int size, int room)
{
    list->items = get_memory(size * room);
    list->count = 0;
    list->room = room;
    list->size = size;
}

void *add_item(struct list *list)
{
    if (list->count == list->room) {
        int room = list->room + list->room / 2 + 9;
        char *items = get_memory(room * list->size);
        memcpy(items, list->items, list->count * list->size);
        free(list->items);
        list->items = items;
        list->room = room;
    }
    return list->items + list->count++ * list->size;
}

/* --- files --- */

int file_number(const char *path)
{
    char **known = (char **)files.items;
    for (int i = files.count - 1; i >= 0; i--) {
        if (strcmp(known[i], path) == 0) {
            return i;
        }
    }
    *(char **)add_item(&files) = strcpy(keep(strlen(path) + 1), path);
    return files.count - 1;
}

const char *file_name(int number)
{
    return ((char **)files.items)[number];
}

/* Reads the next piece. Returns 0 at the end of the text. */
static int refill(void)
{
    int rest;
    int count = 0;
    char *p;
    if (now.buffer == NULL) {
        return 0;
    }
    rest = now.data_end - now.lines_end;
    if (rest + PIECE >= now.room) {    /* a very long line */
        char *larger = get_memory(now.room = 2 * rest + PIECE + 1);
        memcpy(larger, now.lines_end, rest);
        free(now.buffer);
        now.buffer = larger;
    } else if (rest) {
        memcpy(now.buffer, now.lines_end, rest);
    }
    /* The end is looked for at once: a small file is closed again before it includes others, so that deep nesting
       does not run out of handles. */
    while (now.handle >= 0 && count < PIECE) {
        int more = dos_read(now.handle, now.buffer + rest + count, PIECE - count);
        if (more <= 0) {
            dos_close(now.handle);
            now.handle = -1;
        } else {
            count += more;
        }
    }
    if (count == 0) {
        if (rest == 0) {
            now.data_end = now.buffer;
            now.lines_end = now.buffer;
            return 0;
        }
        now.buffer[rest++] = '\n';     /* the last line of a file may lack it */
    }
    p = now.buffer + rest + count;
    now.data_end = p;
    while (p > now.buffer && p[-1] != '\n') {
        p--;
    }
    now.lines_end = p;
    cursor = now.buffer;
    return p > now.buffer || refill();
}

/* Goes to the next line. The rest of the current one is ignored. */
int next_line(void)
{
    char *p = cursor;
    if (now.started) {
        while (*p != '\n') {
            p++;
        }
        p++;
    }
    cursor = p;
    if (p >= now.lines_end && !refill()) {
        return 0;
    }
    now.started = 1;
    line++;
    if (!overridden) {
        at_line = line;
    }
    return 1;
}

static int depth;

/* Parses the lines of the current reader and puts the one before back. */
static void read_all(struct reader *next, int number, int first)
{
    struct reader outer = now;
    char *outer_cursor = cursor;
    jmp_buf *outer_recover = recover;
    jmp_buf here_again;
    int outer_line = line;
    now = *next;
    cursor = now.data_end;
    line = first;
    file = number;
    depth++;
    recover = &here_again;
    setjmp(here_again);                /* after an error the next line follows */
    parse_lines();
    recover = outer_recover;
    depth--;
    free(now.buffer);
    now = outer;
    cursor = outer_cursor;
    line = outer_line;
}

int read_file(const char *path)
{
    struct reader next;
    int outer_file = file;
    int outer_at_line = at_line;
    int outer_at_file = at_file;
    int outer_overridden = overridden;
    struct macro *outer_macro = in_macro;
    int handle = dos_open(path, O_READ);
    if (handle < 0) {
        return 0;
    }
    if (depth >= NESTING) {
        dos_close(handle);
        fail("Includes are nested more than %d deep. Does %s include itself?", NESTING, path);
    }
    next.handle = handle;
    next.started = 0;
    next.room = 2 * PIECE + 1;
    next.buffer = get_memory(next.room);
    next.data_end = next.buffer;
    next.lines_end = next.buffer;
    overridden = 0;
    in_macro = NULL;
    at_file = file_number(path);
    read_all(&next, at_file, 0);       /* closes it */
    file = outer_file;
    at_line = outer_at_line;
    at_file = outer_at_file;
    overridden = outer_overridden;
    in_macro = outer_macro;
    return 1;
}

/* Parses text in memory. It has to end with a newline. */
void read_text(char *text, int length, int number, int first_line)
{
    struct reader next;
    int outer_file = file;
    if (depth >= NESTING) {
        fail("Macros or includes are nested more than %d deep. Does %s use itself?", NESTING, in_macro ? in_macro->name->text : file_name(number));
    }
    next.handle = -1;
    next.started = 0;
    next.buffer = NULL;
    next.data_end = text;
    next.lines_end = text + length;
    read_all(&next, number, first_line);
    file = outer_file;
}

/* The untouched text after the current token. */
char *rest_of_line(int *length)
{
    char *start = cursor;
    char *p = start;
    while (*p != '\n') {
        p++;
    }
    cursor = p;
    token = T_END;
    while (p > start && p[-1] == '\r') {
        p--;
    }
    *length = p - start;
    return start;
}

/* --- tokens --- */

void start_reading(void)
{
    const char *marks = "+-*/%()[],:$@";
    list_start(&files, sizeof(char *), 27);
    string_text = get_memory(244);
    most_letters = 243;
    memset(kinds, C_OTHER, sizeof(kinds));
    for (int c = 'A'; c <= 'Z'; c++) {
        kinds[c] = C_NAME;
        kinds[c + 32] = C_NAME;
    }
    kinds['_'] = C_NAME;
    kinds['.'] = C_NAME;
    for (int c = '0'; c <= '9'; c++) {
        kinds[c] = C_DIGIT;
    }
    kinds[' '] = C_BLANK;
    kinds['\t'] = C_BLANK;
    kinds['\r'] = C_BLANK;
    kinds['\n'] = C_END;
    kinds[';'] = C_END;
    while (*marks) {
        kinds[*marks++] = C_MARK;
    }
}

/* Digits with a point, an exponent or both: 2.5, 1e-3, 6.02E23. */
static int read_real(void)
{
    char *p = cursor;
    char *start = p;
    int real = 0;
    float value;
    while (isdigit(*p)) {
        p++;
    }
    if (*p == '.' && isdigit(p[1])) {
        real = 1;
        do {
            p++;
        } while (isdigit(*p));
    }
    if (*p == 'e' || *p == 'E') {
        char *digits = p[1] == '+' || p[1] == '-' ? p + 2 : p + 1;
        if (isdigit(*digits)) {
            real = 1;
            p = digits;
            while (isdigit(*p)) {
                p++;
            }
        }
    }
    if (!real || KIND(*p) <= C_DIGIT) {
        return 0;
    }
    errno = 0;
    value = strtod(start, NULL);
    cursor = p;
    if (errno) {
        char text[41];
        strlcpy(text, start, p - start < 40 ? p - start + 1 : 41);
        fail("%s is too large for a number with a point; the largest is about 1.8e19.", text);
    }
    token = T_NUMBER;
    token_real = 1;
    token_number = *(int *)&value;
    return 1;
}

static void read_number(void)
{
    char *p = cursor;
    int c = *p;
    int value = 0;
    int plain = 1;
    /* 0t+-0 spells the digits as signs. Only a number that starts that way does, so 0t1-1 is a subtraction. */
    int signs = c == '0' && (p[1] == 't' || p[1] == 'T') && (p[2] == '+' || p[2] == '-');
    char text[40];
    char *end;
    int length;
    token_real = 0;
    while (1) {
        int kind;
        c = *p;
        kind = KIND(c);
        if (kind == C_DIGIT) {
            if (value > WORD_MAX / 10) {
                plain = 0;             /* strtol below finds out whether it fits */
            }
            value = value * 10 + c - '0';
            if (value < 0) {
                plain = 0;
            }
        } else if (kind == C_NAME || signs && (c == '+' || c == '-')) {
            plain = 0;
        } else {
            break;
        }
        p++;
    }
    if (!plain && read_real()) {
        return;
    }
    length = p - cursor;
    cursor = p;
    token = T_NUMBER;
    if (plain) {
        token_number = value;
        return;
    }
    strlcpy(text, token_start, length < 39 ? length + 1 : 40);
    c = text[1];
    errno = 0;
    token_number = strtol(text, &end, 0);
    if (length > 39 || *end || errno) {
        const char *rule = "a name cannot start with a digit";
        if (KIND(c) != C_NAME && *end == 0) {
            fail("%s does not fit in a word; the largest number is %d.", text, WORD_MAX);
        }
        if (text[0] == '0') {
            if (c == 't' || c == 'T') {
                rule = "0t is followed by the digits T, 0 and 1 (or -, 0 and +). Put a space before an operator";
            } else if (c == 'z' || c == 'Z') {
                rule = "0z is followed by base-27 digits: M to Z for -13 to -1 (without O), 0 to 9, A to D";
            } else if (c == 'x' || c == 'X') {
                rule = "0x is followed by the digits 0 to 9 and A to F";
            }
        }
        fail("%s is not a number that fits in a word: %s.", token_text(), rule);
    }
}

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
    case '0':
        return 0;
    case '\\':
    case '"':
    case '\'':
        return c;
    case 'u': {
        char *end = cursor;
        int code = 0;
        if (*end == '{') {
            code = strtol(cursor + 1, &end, 16);
        }
        if (*end != '}' || end == cursor + 1 || code < 0) {
            fail("Write a code point as \\u{2550}, in hexadecimal.");
        }
        cursor = end + 1;
        if (code > TRYTE_MAX && !(wide_text && code <= 0x10FFFF)) {
            fail("Character U+%04X does not fit in a tryte; the highest is U+%04X.", code, TRYTE_MAX);
        }
        return code;
    }
    }
    if (c == '\n' || c == '\r') {
        cursor--;                      /* stay on this line */
        c = ' ';
    }
    fail("Unknown escape \\%c. Known are \\n \\r \\t \\b \\a \\e \\0 \\\\ \\\" \\' and \\u{2550}.", c);
    return 0;
}

static void read_string(void)
{
    char *to = string_text;
    int c;
    cursor++;
    while ((c = *cursor) != '"') {
        if (c == '\n' || c == '\r') {
            fail("The text is not closed. Add a double quote at its end.");
        }
        if (to == string_text + most_letters) {
            int length = to - string_text;
            char *larger = get_memory(3 * length + 244);
            memcpy(larger, string_text, length);
            free(string_text);
            string_text = larger;
            most_letters = 3 * length + 243;
            to = larger + length;
        }
        if (c == '\\') {
            c = read_escape();
        } else {
            cursor++;
        }
        if (wide_text) {
            *(int *)add_item(wide_text) = c;
        } else {
            *to++ = c;
        }
    }
    cursor++;
    *to = 0;
    string_length = to - string_text;
    token = T_STRING;
}

static void read_character(void)
{
    int c = *++cursor;
    if (c == '\n' || c == '\r' || c == '\'') {
        fail("An empty character constant. Write a character between single quotes, such as 'A', or '\\'' for the quote itself.");
    }
    if (c == '\\') {
        c = read_escape();
    } else {
        cursor++;
    }
    if (*cursor != '\'') {
        fail("A character constant holds one character and ends with a single quote. Use double quotes for text.");
    }
    cursor++;
    token = T_NUMBER;
    token_real = 0;
    token_number = c;
}

/* Reads the next token of the line. This is where most of the time goes. */
void advance(void)
{
    char *p = cursor;
    int c = *p;
    while (c <= ' ' && (c == ' ' || c == '\t')) {
        c = *++p;
    }
    token_start = p;
    switch (KIND(c)) {
    case C_NAME: {
        int hash = 0;
        do {
            hash += (hash << 3) + c;
            c = *++p;
        } while (c < 128 && kinds[c] <= C_DIGIT);
        cursor = p;
        token = T_NAME;
        token_name = find_name(token_start, p - token_start, hash);
        return;
    }
    case C_DIGIT:
        cursor = p;
        read_number();
        return;
    case C_MARK:
        cursor = p + 1;
        token = c;
        return;
    case C_END:
        cursor = p;
        token = T_END;
        return;
    case C_BLANK:
        cursor = p + 1;
        advance();
        return;
    }
    cursor = p;
    if (c == '"') {
        read_string();
    } else if (c == '\'') {
        read_character();
    } else {
        const char *hint = "";
        if (c == '\u{201C}' || c == '\u{201D}' || c == '\u{2018}' || c == '\u{2019}') {
            hint = " Use straight quotes.";
        } else if (c == '#') {
            hint = " Constants need no # here.";
        } else if (c == '\\') {
            hint = " A macro argument only works inside the macro.";
        } else if (c == '=') {
            hint = " Define a constant with .equ name, value.";
        }
        fail("Unexpected character '%c'.%s", c, hint);
    }
}

int accept(int mark)
{
    if (token != mark) {
        return 0;
    }
    advance();
    return 1;
}

/* Is this the next character, after blanks? */
int followed_by(int c)
{
    char *p = cursor;
    while (*p == ' ' || *p == '\t') {
        p++;
    }
    return *p == c;
}

/* The current token as it was written, in quotes, for messages. */
char *token_text(void)
{
    static char text[45];
    int length = cursor - token_start;
    if (token == T_END) {
        return "the end of the line";
    }
    if (length > 40) {
        length = 40;
    }
    text[0] = '\'';
    memcpy(text + 1, token_start, length);
    strcpy(text + 1 + length, "'");
    return text;
}
