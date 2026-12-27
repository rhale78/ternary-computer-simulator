/* message.c - errors, always as  FILE.TCT(line): error: text  because EDIT reads them. */
#include "tct.h"

#define MOST_ERRORS 20

int errors;
jmp_buf *recover;
char *stack_limit;
static const char *call_note;          /* which call of a function without types is checked just now */

void note_call(const char *text)
{
    call_note = text;
}

void message_text(char *to, int size, const char *format, va_list args)
{
    char *end = to + size - 1;
    while (*format && to < end) {
        if (*format != '%') {
            *to++ = *format++;
            continue;
        }
        format++;
        switch (*format++) {
        case 's':
            strlcpy(to, va_arg(args, char *), end - to + 1);
            to += strlen(to);
            break;
        case 'n': {
            struct name *n = va_arg(args, struct name *);
            strlcpy(to, n ? n->text : "?", end - to + 1);
            to += strlen(to);
            break;
        }
        case 't':
            type_text(va_arg(args, struct type *), to, end - to + 1);
            to += strlen(to);
            break;
        case 'd': {
            char digits[12];
            itoa(va_arg(args, int), digits, 10);
            strlcpy(to, digits, end - to + 1);
            to += strlen(to);
            break;
        }
        default:
            *to++ = '%';
        }
    }
    *to = 0;
}

static void give_up(void)
{
    exit(EXIT_FAILURE);
}

static void print(int at, const char *text)
{
    static int seen[MOST_ERRORS];
    int mark = at;
    for (const char *s = text; *s; s++) {
        mark += (mark << 3) + *s;
    }
    for (int i = 0; i < errors; i++) {
        if (seen[i] == mark) {
            return;
        }
    }
    printf("%s(%d): error: %s%s\n", file_name[FILE_OF(at)], LINE_OF(at), text, call_note ? call_note : "");
    seen[errors++] = mark;
    if (errors == MOST_ERRORS) {
        printf("TCT stops here: %d errors are enough to work on.\n", errors);
        give_up();
    }
}

void error(int at, const char *format, ...)
{
    char text[400];
    va_list args;
    va_start(args, format);
    message_text(text, sizeof(text), format, args);
    print(at, text);
}

/* Told once for each line, and the program is made all the same. */
void warning(int at, const char *format, ...)
{
    static int last_at;
    char text[400];
    va_list args;
    va_start(args, format);
    message_text(text, sizeof(text), format, args);
    if (at != last_at) {
        printf("%s(%d): warning: %s\n", file_name[FILE_OF(at)], LINE_OF(at), text);
    }
    last_at = at;
}

void fail(const char *format, ...)
{
    char text[400];
    va_list args;
    va_start(args, format);
    message_text(text, sizeof(text), format, args);
    print(tk.at, text);
    longjmp(*recover, 1);
}

void fatal(const char *format, ...)
{
    char text[400];
    va_list args;
    va_start(args, format);
    message_text(text, sizeof(text), format, args);
    printf("TCT: %s.\n", text);
    give_up();
}

void look_at_stack(void)
{
    char here;
    if (&here < stack_limit) {
        stack_limit = NULL;
        printf("%s(%d): error: too much is nested here; use variables or functions for parts of it\n",
               file_name[FILE_OF(tk.at)], LINE_OF(tk.at));
        give_up();
    }
}

/* --- memory --- */

static char *chunk;
static int left;

void *get(int size)
{
    char *p;
    if (size > left) {
        int room = size > 6553 ? size : 6553;
        chunk = dos_alloc(room);
        if (chunk == NULL) {
            fatal("there is not enough memory for this program");
        }
        memset(chunk, 0, room);
        left = room;
    }
    p = chunk;
    chunk += size;
    left -= size;
    return p;
}

char *copy_text(const char *from, int length)
{
    char *text = get(length + 1);
    memcpy(text, from, length);
    return text;
}
