/* message.c - errors and warnings, always as  file(line): error: message  because EDIT reads them. */
#include "asm.h"

#define MOST_ERRORS   20
#define MOST_WARNINGS 20

int errors;
jmp_buf *recover;

static int warnings;

static void print(int number, int at, const char *kind, const char *format, va_list args)
{
    if (at > 0) {
        printf("%s(%d): %s: ", file_name(number), at, kind);
    } else {
        printf("%s: %s: ", file_name(number), kind);
    }
    vprintf(format, args);
}

static void count_error(void)
{
    if (++errors >= MOST_ERRORS) {
        printf("ASM stops here: %d errors are enough to work on.\n", errors);
        drop_output();
        exit(EXIT_FAILURE);
    }
}

void fail(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    if (fixing >= 0) {
        find_spot();
    }
    print(at_file, at_line, "error", format, args);
    if (in_macro) {
        printf(" (line %d of macro %s)", line, in_macro->name->text);
    } else if (overridden) {
        printf(" (line %d of the generated assembly %s)", line, file_name(file));
    }
    putchar('\n');
    count_error();
    longjmp(*recover, 1);
}

void error_at(int number, int at, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    print(number, at, "error", format, args);
    putchar('\n');
    count_error();
}

void warn_at(int number, int at, const char *format, ...)
{
    va_list args;
    if (warnings++ < MOST_WARNINGS) {
        va_start(args, format);
        print(number, at, "warning", format, args);
        putchar('\n');
    }
}

void fatal(const char *format, ...)
{
    va_list args;
    va_start(args, format);
    printf("ASM: ");
    vprintf(format, args);
    putchar('\n');
    drop_output();
    exit(EXIT_FAILURE);
}

/* --- what somebody probably meant --- */

static int same(int a, int b)
{
    if (a >= 'a' && a <= 'z') {
        a -= 32;
    }
    if (b >= 'a' && b <= 'z') {
        b -= 32;
    }
    return a == b;
}

/* Words further apart than this have nothing to do with each other. */
int nearest_limit(const char *word)
{
    int length = strlen(word);
    return length <= 2 ? 1 : length <= 4 ? 2 : 3;
}

/* Edit distance where swapping two neighbours counts as one mistake. Long words get 99. */
int distance(const char *a, const char *b)
{
    static char table[3][36];
    int m = strlen(a);
    int n = strlen(b);
    if (m - n > 2 || n - m > 2 || n > 34) {
        return 99;
    }
    for (int j = 0; j <= n; j++) {
        table[0][j] = j;
    }
    for (int i = 1; i <= m; i++) {
        char *row = table[i % 3];
        char *above = table[(i + 2) % 3];
        char *twice = table[(i + 1) % 3];
        row[0] = i;
        for (int j = 1; j <= n; j++) {
            int d = above[j - 1] + !same(a[i - 1], b[j - 1]);
            if (above[j] + 1 < d) {
                d = above[j] + 1;
            }
            if (row[j - 1] + 1 < d) {
                d = row[j - 1] + 1;
            }
            if (i > 1 && j > 1 && same(a[i - 1], b[j - 2]) && same(a[i - 2], b[j - 1]) && twice[j - 2] + 1 < d) {
                d = twice[j - 2] + 1;
            }
            row[j] = d;
        }
    }
    return table[m % 3][n];
}
