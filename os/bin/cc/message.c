/* message.c - errors and warnings, always as  file(line): error: message  because EDIT reads them. */
#include "cc.h"

#define MOST_ERRORS   20
#define MOST_WARNINGS 40

int errors;
char *stack_limit;
jmp_buf *recover;

static int warnings;

/* Prints a message unless the same one was given for this line already. */
static int print(int at, const char *kind, const char *format, va_list args)
{
    static int seen[MOST_ERRORS + MOST_WARNINGS];
    static int count;
    char text[486];
    int mark = at;
    vsnprintf(text, sizeof(text), format, args);
    for (const char *p = text; *p; p++) {
        mark += (mark << 3) + *p;
    }
    for (int i = 0; i < count; i++) {
        if (seen[i] == mark) {
            return 0;
        }
    }
    if (count < MOST_ERRORS + MOST_WARNINGS) {
        seen[count++] = mark;
    }
    printf("%s(%d): %s: %s\n", file_name(FILE_OF(at)), LINE_OF(at), kind, text);
    return 1;
}

static void count_error(void)
{
    if (++errors >= MOST_ERRORS) {
        printf("CC stops here: %d errors are enough to work on.\n", errors);
        give_up();
    }
}

void give_up(void)
{
    close_output(0);
    remove_parts();
    exit(EXIT_FAILURE);
}

void error(int at, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    if (print(at, "error", format, args)) {
        count_error();
    }
}

void warn(int at, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    if (warnings < MOST_WARNINGS) {
        warnings += print(at, "warning", format, args);
    }
}

void fail(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    if (print(tk.at, "error", format, args)) {
        count_error();
    }
    longjmp(*recover, 1);
}

void fatal(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    printf("CC: ");
    vprintf(format, args);
    putchar('\n');
    give_up();
}

/* A mistake in the source after which it makes no sense to go on. */
void fatal_at(int at, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    print(at, "error", format, args);
    give_up();
}

void too_deep(void)
{
    stack_limit = NULL;                /* room enough to say so is left */
    fatal_at(tk.at, "too much is nested here; split it into several functions or statements");
}
